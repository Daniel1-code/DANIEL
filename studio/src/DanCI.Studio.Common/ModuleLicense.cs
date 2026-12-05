using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.Studio.Common
{
    /// <summary>Dossiers des licences du Studio (remplaces dans les tests).</summary>
    public sealed class LicenseFolders
    {
        /// <summary>%AppData%\DanCI\Studio : licences et marques de l'utilisateur.</summary>
        public string UserRoot { get; set; }
        /// <summary>%ProgramData%\DanCI\Studio : licence deposee pour tous les utilisateurs du poste.</summary>
        public string MachineRoot { get; set; }
        /// <summary>%LocalAppData%\DanCI\Studio : copie des marques d'essai.</summary>
        public string LocalRoot { get; set; }

        public static LicenseFolders Default => new LicenseFolders
        {
            UserRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "Studio"),
            MachineRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DanCI", "Studio"),
            LocalRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanCI", "Studio")
        };

        public static LicenseFolders Under(string root) => new LicenseFolders
        {
            UserRoot = Path.Combine(root, "user"), MachineRoot = Path.Combine(root, "machine"), LocalRoot = Path.Combine(root, "local")
        };
    }

    /// <summary>Emplacement supplementaire d'une marque d'essai (registre Windows, fourni par l'extension Revit).</summary>
    public interface IMarkerStore
    {
        string Read();
        void Write(string marker);
    }

    /// <summary>
    /// Licence d'UNE extension du Studio. Chaque extension a sa licence (cle « DanCI Studio — 06 Change Tracker »)
    /// ou le pack complet (cle « DanCI Studio — Pack complet », qui ouvre les 10). Meme mecanisme que DanCI BOQ :
    /// signature RSA de l'editeur, poste + nom + e-mail, essai de 15 jours PAR extension, delai de grace,
    /// controle du recul d'horloge. Tout fonctionne sans Internet.
    ///
    /// Emplacements (%AppData%\DanCI\Studio) :
    ///   &lt;Extension&gt;\licence.danci-licence et activation.json   licence de l'extension
    ///   Pack\licence.danci-licence et activation.json          pack complet (lu par toutes les extensions)
    ///   &lt;Extension&gt;\.danci-e                                   marque d'essai (aussi %LocalAppData%, %ProgramData%, registre)
    /// </summary>
    public sealed class ModuleLicense
    {
        public const string PackFolderName = "Pack";
        private const string MarkerName = ".danci-e";
        private readonly LicenseFolders folders;
        private readonly IMarkerStore extraMarker;
        private readonly string publicKey;

        public ModuleLicense(StudioModule module, string machineCode, LicenseFolders folders = null, IMarkerStore extraMarker = null, string publicKey = null)
        {
            Module = module ?? throw new ArgumentNullException(nameof(module));
            MachineCode = machineCode ?? string.Empty;
            this.folders = folders ?? LicenseFolders.Default;
            this.extraMarker = extraMarker;
            this.publicKey = publicKey;
        }

        public StudioModule Module { get; }
        public string MachineCode { get; }

        public string ModuleFolder => Path.Combine(folders.UserRoot, Module.Folder);
        public string PackFolder => Path.Combine(folders.UserRoot, PackFolderName);

        /// <summary>Dossiers ou chercher une licence, par ordre de preference.</summary>
        private IEnumerable<string> LicenseLocations => new[]
        {
            ModuleFolder, Path.Combine(folders.MachineRoot, Module.Folder), PackFolder, Path.Combine(folders.MachineRoot, PackFolderName)
        };

        private string[] MarkerFiles => new[]
        {
            Path.Combine(ModuleFolder, MarkerName),
            Path.Combine(folders.LocalRoot, Module.Folder + MarkerName),
            Path.Combine(folders.MachineRoot, Module.Folder, MarkerName)
        };

        /// <summary>
        /// Etat de la licence de cette extension aujourd'hui. La meilleure licence trouvee l'emporte
        /// (valide, puis en delai de grace) ; sans licence utilisable : essai de l'extension.
        /// La date du jour est enregistree comme derniere utilisation (jamais en arriere).
        /// </summary>
        public LicenseStatus Evaluate(DateTime today)
        {
            (DateTime start, DateTime? seen) = TrialDates(today);
            LicenseStatus best = null, firstProblem = null;
            foreach (string folder in LicenseLocations)
            {
                string file = Path.Combine(folder, "licence" + LicenseManager.FileExtension);
                string text;
                try { text = File.Exists(file) ? File.ReadAllText(file) : null; } catch (Exception) { text = null; }
                if (text == null) continue;
                LicenseIdentity identity = LicenseManager.ReadIdentity(Path.Combine(folder, "activation.json"));
                LicenseStatus s = LicenseManager.Evaluate(text, MachineCode, today, start, publicKey, identity, seen, Module.AcceptedProducts);
                if (s.State == LicenseState.ClockBack) return s;
                if (s.State == LicenseState.Licensed && (best == null || best.State != LicenseState.Licensed)) best = s;
                else if (s.State == LicenseState.Grace && best == null) best = s;
                else if (firstProblem == null && s.State != LicenseState.Licensed && s.State != LicenseState.Grace) firstProblem = s;
            }
            LicenseStatus result = best ?? firstProblem ?? LicenseManager.Evaluate(null, MachineCode, today, start, publicKey, null, seen);
            if (result.State != LicenseState.ClockBack)
                WriteMarkers(start, seen.HasValue && seen.Value.Date > today.Date ? seen.Value.Date : today.Date);
            return result;
        }

        /// <summary>
        /// Active l'extension avec la cle recue. Une cle « Pack complet » est enregistree dans le dossier Pack (elle
        /// ouvre alors toutes les extensions) ; une cle d'une autre extension est refusee avec un message clair.
        /// </summary>
        public LicenseStatus Activate(string keyText, string name, string email, DateTime today)
        {
            string text = LicenseManager.DecodeKey(keyText);
            LicenseInfo info = null;
            try { info = string.IsNullOrWhiteSpace(text) ? null : LicenseManager.Parse(text); } catch (Exception) { }
            string folder = info?.Product == LicenseProducts.StudioPack ? PackFolder : ModuleFolder;
            return LicenseManager.Activate(keyText, name, email, MachineCode, today, folder, publicKey, Module.AcceptedProducts);
        }

        /// <summary>Texte de la demande d'activation (nomme l'extension ; le pack se demande en le precisant au message).</summary>
        public string RequestText(string name, string email, string version) =>
            LicenseManager.RequestText(name, email, MachineCode, Module.Product, version);

        /// <summary>Mention des exports : null avec une licence valide, sinon « version d'evaluation ».</summary>
        public static string ExportNotice(LicenseStatus s, StudioModule module) =>
            s == null || !s.IsEvaluation ? null
            : s.State == LicenseState.Trial ? "Version d'évaluation de DanCI Studio — " + module.Name + " (essai, " + s.DaysLeft + " jour(s) restant(s))"
            : "Version d'évaluation de DanCI Studio — " + module.Name + " : sans licence valide";

        private (DateTime Start, DateTime? Seen) TrialDates(DateTime today)
        {
            var markers = new List<string>();
            foreach (string f in MarkerFiles)
            {
                try { if (File.Exists(f)) markers.Add(File.ReadAllText(f)); } catch (Exception) { }
            }
            try { if (extraMarker != null) markers.Add(extraMarker.Read()); } catch (Exception) { }
            TrialMarker.Merged m = TrialMarker.Merge(markers, MachineCode);
            DateTime start = m.Start ?? today.Date;
            // Marque modifiee a la main : l'essai de cette extension est considere comme termine.
            if (m.Tampered) start = today.Date.AddDays(-LicenseManager.TrialDays - 1);
            return (start, m.LastSeen);
        }

        private void WriteMarkers(DateTime start, DateTime seen)
        {
            string marker = TrialMarker.Encode(start, seen, MachineCode);
            foreach (string f in MarkerFiles)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    var fi = new FileInfo(f);
                    if (fi.Exists && (fi.Attributes & FileAttributes.Hidden) != 0) fi.Attributes &= ~FileAttributes.Hidden;
                    File.WriteAllText(f, marker);
                    File.SetAttributes(f, File.GetAttributes(f) | FileAttributes.Hidden);
                }
                catch (Exception) { }
            }
            try { extraMarker?.Write(marker); } catch (Exception) { }
        }
    }
}
