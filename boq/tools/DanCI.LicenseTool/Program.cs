using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DanCI.BOQ.Core.Licensing;

namespace DanCI.LicenseTool
{
    /// <summary>
    /// DanCI-Licences : outil de l'editeur pour creer et verifier les licences.
    ///   DanCI-Licences                        (double-clic : questions une a une)
    ///   DanCI-Licences creer --titulaire "Entreprise X" --type entreprise|poste|evaluation [--postes 5]
    ///                        [--fin 2027-12-31] [--code-poste XXXX-XXXX-XXXX-XXXX ...] [--contact ...] [--numero ...]
    ///                        [--cle DanCI_cle_privee_licences.pem] [--sortie fichier.danci-licence]
    ///   DanCI-Licences verifier fichier.danci-licence
    /// </summary>
    public static class Program
    {
        private const string DefaultKey = "DanCI_cle_privee_licences.pem";

        public static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                if (args.Length == 0) return Interactive();
                switch (args[0].ToLowerInvariant())
                {
                    case "creer": return Create(Options(args.Skip(1).ToArray()));
                    case "verifier": return Check(args.Length > 1 ? args[1] : null);
                    default: Help(); return 2;
                }
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("Erreur : " + ex.Message);
                Console.ResetColor();
                return 1;
            }
        }

        private static void Help()
        {
            Console.WriteLine("DanCI-Licences creer --titulaire \"Entreprise X\" --type entreprise|poste|evaluation [--postes 5] [--fin AAAA-MM-JJ]");
            Console.WriteLine("                     [--code-poste XXXX-XXXX-XXXX-XXXX ...] [--contact ...] [--cle " + DefaultKey + "] [--sortie fichier" + LicenseManager.FileExtension + "]");
            Console.WriteLine("DanCI-Licences verifier fichier" + LicenseManager.FileExtension);
        }

        private static Dictionary<string, List<string>> Options(string[] a)
        {
            var o = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < a.Length; i++)
            {
                if (!a[i].StartsWith("--", StringComparison.Ordinal)) continue;
                string k = a[i].Substring(2);
                string v = i + 1 < a.Length && !a[i + 1].StartsWith("--", StringComparison.Ordinal) ? a[++i] : "";
                if (!o.TryGetValue(k, out var list)) o[k] = list = new List<string>();
                list.Add(v);
            }
            return o;
        }

        private static string One(Dictionary<string, List<string>> o, string k, string def = null) => o.TryGetValue(k, out var l) && l.Count > 0 ? l[0] : def;

        private static string KeyPath(string given)
        {
            string p = given ?? DefaultKey;
            if (!File.Exists(p)) p = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(p));
            if (!File.Exists(p)) throw new FileNotFoundException("clé privée introuvable : " + (given ?? DefaultKey) + " (placez-la à côté de l'outil).");
            return p;
        }

        private static int Create(Dictionary<string, List<string>> o)
        {
            string licensee = One(o, "titulaire");
            if (string.IsNullOrWhiteSpace(licensee)) throw new ArgumentException("--titulaire est obligatoire.");
            string type = (One(o, "type", LicenseTypes.Company) ?? "").ToLowerInvariant();
            if (type != LicenseTypes.Company && type != LicenseTypes.Workstation && type != LicenseTypes.Evaluation)
                throw new ArgumentException("--type : entreprise, poste ou evaluation.");
            var l = new LicenseInfo
            {
                Id = One(o, "numero", "DANCI-" + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant()),
                Licensee = licensee.Trim(),
                Contact = One(o, "contact"),
                Type = type,
                Seats = int.TryParse(One(o, "postes", "0"), out int s) ? s : 0,
                IssuedAt = DateTime.Today,
                Expires = string.IsNullOrWhiteSpace(One(o, "fin")) ? (DateTime?)null : DateTime.ParseExact(One(o, "fin"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                MachineCodes = o.TryGetValue("code-poste", out var codes) ? codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).ToList() : new List<string>()
            };
            if (type == LicenseTypes.Workstation && l.MachineCodes.Count == 0) throw new ArgumentException("licence « poste » : indiquez au moins un --code-poste (affiché dans DanCI > Paramètres > Licence).");
            if (type == LicenseTypes.Evaluation && !l.Expires.HasValue) throw new ArgumentException("licence d'évaluation : --fin est obligatoire.");
            LicenseManager.Sign(l, File.ReadAllText(KeyPath(One(o, "cle"))));
            string output = One(o, "sortie", Safe(licensee) + LicenseManager.FileExtension);
            File.WriteAllText(output, LicenseManager.Serialize(l), new UTF8Encoding(false));
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("Licence créée : " + Path.GetFullPath(output));
            Console.ResetColor();
            Console.WriteLine(Describe(l));
            return 0;
        }

        private static int Check(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("fichier de licence introuvable : " + path);
            LicenseInfo l = LicenseManager.Parse(File.ReadAllText(path));
            bool ok = LicenseManager.Verify(l);
            Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
            Console.WriteLine(ok ? "Signature VALIDE (licence émise par l'éditeur de DanCI)." : "Signature INVALIDE : fichier modifié ou non signé par l'éditeur.");
            Console.ResetColor();
            Console.WriteLine(Describe(l));
            return ok ? 0 : 3;
        }

        private static string Describe(LicenseInfo l) =>
            "  numéro : " + l.Id + "\n  titulaire : " + l.Licensee + "\n  type : " + l.Type + (l.Seats > 0 ? " (" + l.Seats + " postes)" : "") +
            "\n  fin : " + (l.Expires.HasValue ? l.Expires.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "sans limite") +
            (l.MachineCodes.Count > 0 ? "\n  postes : " + string.Join(", ", l.MachineCodes) : "");

        private static string Safe(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return "Licence_DanCI_" + s.Replace(' ', '_');
        }

        private static string Ask(string q, string def = null)
        {
            Console.Write(q + (def != null ? " [" + def + "]" : "") + " : ");
            string a = Console.ReadLine();
            return string.IsNullOrWhiteSpace(a) ? def : a.Trim();
        }

        private static int Interactive()
        {
            Console.WriteLine("DanCI — création d'une licence (laisser vide = valeur entre crochets)");
            Console.WriteLine();
            var o = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            void Put(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) o[k] = new List<string> { v }; }
            Put("titulaire", Ask("Titulaire (nom de l'entreprise ou de la personne)"));
            Put("contact", Ask("Contact (courriel, facultatif)", ""));
            string type = Ask("Type : entreprise, poste ou evaluation", LicenseTypes.Company);
            Put("type", type);
            if (type == LicenseTypes.Company) Put("postes", Ask("Nombre de postes prévus au contrat", "0"));
            if (type == LicenseTypes.Workstation)
            {
                o["code-poste"] = (Ask("Code(s) du ou des postes, séparés par des espaces") ?? "").Split(new[] { ' ', ';', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            }
            Put("fin", Ask("Date de fin AAAA-MM-JJ (vide = sans limite)", ""));
            int r = Create(o);
            Console.WriteLine();
            Console.WriteLine("Envoyez ce fichier au client : DanCI > Paramètres du projet > Licence > « Installer une licence… ».");
            Console.WriteLine("Appuyez sur Entrée pour fermer.");
            Console.ReadLine();
            return r;
        }
    }
}
