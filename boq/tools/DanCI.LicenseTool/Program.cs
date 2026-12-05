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
    ///   DanCI-Licences                        (double-clic : menu — nouvelle licence, renouvellement, transfert, verification)
    /// Format 2 (0.112.0) : licence nominative (nom + e-mail) liee aux codes PC, remise sous forme de CLE a coller.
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
                    case "creer": return Create(Options(args.Skip(1).ToArray()), out _);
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
            Console.WriteLine("DanCI-Licences creer [--produit boq|pack|01..10] --titulaire \"Entreprise X\" --type entreprise|poste|evaluation [--postes 5] [--fin AAAA-MM-JJ]");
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

        /// <summary>
        /// Produit de la licence : vide ou « boq » = DanCI — Metre &amp; BOQ ; « pack » = pack complet du Studio ;
        /// « 06 » ou « change tracker » = l'extension correspondante ; un nom complet est accepte tel quel s'il est connu.
        /// </summary>
        internal static string ProductName(string given)
        {
            string g = (given ?? string.Empty).Trim();
            if (g.Length == 0 || g.Equals("boq", StringComparison.OrdinalIgnoreCase)) return LicenseProducts.Boq;
            if (g.Equals("pack", StringComparison.OrdinalIgnoreCase)) return LicenseProducts.StudioPack;
            foreach (string p in StudioProducts)
            {
                string tail = p.Substring(LicenseProducts.StudioPrefix.Length); // « 06 Change Tracker »
                if (p == g || tail.Equals(g, StringComparison.OrdinalIgnoreCase) || tail.StartsWith(g + " ", StringComparison.Ordinal) ||
                    tail.Substring(3).Equals(g, StringComparison.OrdinalIgnoreCase)) return p;
            }
            if (g == LicenseProducts.Boq || g == LicenseProducts.StudioPack) return g;
            throw new ArgumentException("--produit inconnu : « " + g + " ». Valeurs : boq, pack, 01 à 10 ou le nom de l'extension.");
        }

        /// <summary>Les 10 extensions du Studio (meme liste que DanCI.Studio.Common.StudioCatalog).</summary>
        internal static readonly string[] StudioProducts =
        {
            LicenseProducts.Studio("01", "BIM Doctor"), LicenseProducts.Studio("02", "Auto Documentation"),
            LicenseProducts.Studio("03", "BIM Planning 4D & 5D"), LicenseProducts.Studio("04", "Smart Coordination"),
            LicenseProducts.Studio("05", "Structural Detailing"), LicenseProducts.Studio("06", "Change Tracker"),
            LicenseProducts.Studio("07", "Family Generator"), LicenseProducts.Studio("08", "Energy & Carbon"),
            LicenseProducts.Studio("09", "Facility Management"), LicenseProducts.Studio("10", "Regulatory Checker")
        };

        private static int Create(Dictionary<string, List<string>> o, out string key)
        {
            key = null;
            string licensee = One(o, "titulaire");
            if (string.IsNullOrWhiteSpace(licensee)) throw new ArgumentException("--titulaire est obligatoire.");
            string type = (One(o, "type", LicenseTypes.Company) ?? "").ToLowerInvariant();
            if (type != LicenseTypes.Company && type != LicenseTypes.Workstation && type != LicenseTypes.Evaluation)
                throw new ArgumentException("--type : entreprise, poste ou evaluation.");
            var l = new LicenseInfo
            {
                // Produit (0.132.0) : DanCI — Metre & BOQ par defaut ; « DanCI Studio — Pack complet » ou une extension du Studio.
                Product = ProductName(One(o, "produit")),
                Id = One(o, "numero", "DANCI-" + DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant()),
                Licensee = licensee.Trim(),
                Contact = One(o, "contact"),
                Email = One(o, "email"),
                Format = string.IsNullOrWhiteSpace(One(o, "email")) ? 0 : 2,
                Type = type,
                Seats = int.TryParse(One(o, "postes", "0"), out int s) ? s : 0,
                // Date sans fuseau : la signature reste identique quel que soit le fuseau horaire du client.
                IssuedAt = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Unspecified),
                Expires = string.IsNullOrWhiteSpace(One(o, "fin")) ? (DateTime?)null : DateTime.ParseExact(One(o, "fin"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                MachineCodes = o.TryGetValue("code-poste", out var codes) ? codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim().ToUpperInvariant()).ToList() : new List<string>()
            };
            if (type == LicenseTypes.Workstation && l.MachineCodes.Count == 0) throw new ArgumentException("licence « poste » : indiquez au moins un --code-poste (affiché dans DanCI > Paramètres > Licence).");
            if (type == LicenseTypes.Evaluation && !l.Expires.HasValue) throw new ArgumentException("licence d'évaluation : --fin est obligatoire.");
            if (l.Format >= 2 && type == LicenseTypes.Workstation) l.Seats = l.MachineCodes.Count;
            LicenseManager.Sign(l, File.ReadAllText(KeyPath(One(o, "cle"))));
            string folder = EditorFolder(One(o, "cle"));
            string keysDir = Path.Combine(folder, "Cles_emises");
            Directory.CreateDirectory(keysDir);
            string output = One(o, "sortie", Path.Combine(keysDir, Safe(licensee) + "_" + l.Id + LicenseManager.FileExtension));
            File.WriteAllText(output, LicenseManager.Serialize(l), new UTF8Encoding(false));
            key = LicenseManager.EncodeKey(l);
            File.WriteAllText(Path.ChangeExtension(output, ".cle.txt"), key, new UTF8Encoding(false));
            Register(folder, l, One(o, "operation", "nouvelle"), One(o, "remarque", ""));
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("Licence créée : " + Path.GetFullPath(output));
            Console.ResetColor();
            Console.WriteLine(Describe(l));
            Console.WriteLine();
            Console.WriteLine("CLÉ À ENVOYER AU CLIENT (copiez tout, de DANCI-CLE: à la dernière ligne) :");
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine(key);
            Console.ResetColor();
            if (ToClipboard(key)) Console.WriteLine("(La clé est aussi copiée dans le presse-papiers : collez-la dans l'e-mail ou WhatsApp.)");
            Console.WriteLine("Registre complété : " + Path.Combine(folder, RegisterFile));
            return 0;
        }

        private static int Check(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("fichier de licence introuvable : " + path);
            return CheckText(File.ReadAllText(path));
        }

        private static int CheckText(string text)
        {
            string json = LicenseManager.DecodeKey(text);
            if (json == null) throw new ArgumentException("clé illisible : collez-la en entier.");
            LicenseInfo l = LicenseManager.Parse(json);
            bool ok = LicenseManager.Verify(l);
            Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
            Console.WriteLine(ok ? "Signature VALIDE (licence émise par l'éditeur de DanCI)." : "Signature INVALIDE : fichier modifié ou non signé par l'éditeur.");
            Console.ResetColor();
            Console.WriteLine(Describe(l));
            return ok ? 0 : 3;
        }

        private static string Describe(LicenseInfo l) =>
            "  numéro : " + l.Id + "\n  titulaire : " + l.Licensee + "\n  type : " + l.Type + (l.Seats > 0 ? " (" + l.Seats + " postes)" : "") +
            (string.IsNullOrWhiteSpace(l.Email) ? "" : "\n  e-mail : " + l.Email) +
            "\n  fin : " + (l.Expires.HasValue ? l.Expires.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "à vie") +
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

        // ---------------------------------------------------------------- menu (double-clic)

        private static int Interactive()
        {
            while (true)
            {
                Console.WriteLine();
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.WriteLine("DanCI-Licences — Dan Consult Intelligence");
                Console.ResetColor();
                Console.WriteLine("  1 — Nouvelle licence (vente ; 1 PC ou plusieurs PC)");
                Console.WriteLine("  2 — Renouvellement (nouvelle date de fin, mêmes nom, e-mail et PC)");
                Console.WriteLine("  3 — Transfert vers un autre PC (même date de fin)");
                Console.WriteLine("  4 — Vérifier une clé ou une licence");
                Console.WriteLine("  5 — Quitter");
                string c = Ask("Votre choix", "1");
                try
                {
                    switch (c)
                    {
                        case "1": NewLicense("nouvelle", null); break;
                        case "2": Renew(); break;
                        case "3": Transfer(); break;
                        case "4": CheckText(ReadBlock("Collez la clé (ou le contenu du fichier .danci-licence), puis Entrée deux fois :")); break;
                        case "5": return 0;
                    }
                }
                catch (Exception ex)
                {
                    Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("Erreur : " + ex.Message);
                    Console.ResetColor();
                }
            }
        }

        /// <summary>Nouvelle licence a partir de la demande du client (collee) ; base = licence precedente (renouvellement / transfert).</summary>
        private static void NewLicense(string operation, LicenseInfo basis, bool keepEnd = false, string remark = null)
        {
            var req = basis == null
                ? ParseRequest(ReadBlock("Collez la DEMANDE du client (le texte « DEMANDE D'ACTIVATION … »), puis Entrée deux fois :"))
                : (basis.Licensee, basis.Email, basis.MachineCodes.ToList());
            string product = ProductName(Ask("Produit (boq, pack, 01 à 10 — repris de la demande)", basis?.Product ?? lastRequestProduct ?? "boq"));
            Console.WriteLine("Produit : " + product);
            string name = Ask("Nom exact du titulaire", req.Item1);
            string email = Ask("E-mail exact", req.Item2);
            var codes = req.Item3 ?? new List<string>();
            if (codes.Count == 0) codes = Split(Ask("Code(s) PC (séparés par des espaces)"));
            var more = Split(Ask("Autres codes PC à ajouter (licence plusieurs PC ; vide = aucun)", ""));
            codes = codes.Concat(more).Select(x => x.Trim().ToUpperInvariant()).Distinct().ToList();
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || codes.Count == 0)
                throw new ArgumentException("nom, e-mail et au moins un code PC sont obligatoires.");
            string end;
            if (keepEnd)
            {
                end = basis.Expires.HasValue ? basis.Expires.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
                Console.WriteLine("Date de fin conservée : " + (end == "" ? "à vie" : end));
            }
            else
            {
                DateTime from = basis?.Expires != null && basis.Expires.Value.Date >= DateTime.Today ? basis.Expires.Value.Date : DateTime.Today;
                string d = Ask("Durée : 1 = annuelle (jusqu'au " + from.AddYears(1).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + "), 2 = à vie, 3 = date précise", "1");
                end = d == "2" ? "" : d == "3" ? Ask("Date de fin AAAA-MM-JJ") : from.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            var o = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["produit"] = new List<string> { product },
                ["titulaire"] = new List<string> { name },
                ["email"] = new List<string> { email },
                ["contact"] = new List<string> { email },
                ["type"] = new List<string> { LicenseTypes.Workstation },
                ["code-poste"] = codes,
                ["operation"] = new List<string> { operation },
                ["remarque"] = new List<string> { remark ?? Ask("Remarque pour le registre (facture, prix…, facultatif)", "") }
            };
            if (end != "") o["fin"] = new List<string> { end };
            Console.WriteLine();
            Console.WriteLine("Récapitulatif : " + product + " / " + name + " / " + email + " / " + codes.Count + " PC (" + string.Join(", ", codes) + ") / fin : " + (end == "" ? "à vie" : end));
            if (!Ask("Créer la clé ? (o/n)", "o").StartsWith("o", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("Annulé."); return; }
            Create(o, out _);
        }

        private static void Renew()
        {
            LicenseInfo old = LicenseManager.Parse(LicenseManager.DecodeKey(ReadBlock("Collez l'ANCIENNE clé du client (ou son fichier .danci-licence), puis Entrée deux fois :")) ?? "{}");
            if (string.IsNullOrWhiteSpace(old?.Licensee)) throw new ArgumentException("ancienne clé illisible.");
            NewLicense("renouvellement", old, false, "renouvellement de " + old.Id);
        }

        private static void Transfer()
        {
            LicenseInfo old = LicenseManager.Parse(LicenseManager.DecodeKey(ReadBlock("Collez l'ANCIENNE clé du client, puis Entrée deux fois :")) ?? "{}");
            if (string.IsNullOrWhiteSpace(old?.Licensee)) throw new ArgumentException("ancienne clé illisible.");
            var req = ParseRequest(ReadBlock("Collez la NOUVELLE demande (nouveau PC), puis Entrée deux fois :"));
            string oldCode = Ask("Ancien code PC à retirer (vide = tous les anciens)", "");
            var codes = string.IsNullOrWhiteSpace(oldCode) ? new List<string>()
                : old.MachineCodes.Where(x => LicenseManager.NormalizeCode(x) != LicenseManager.NormalizeCode(oldCode)).ToList();
            codes.AddRange(req.Item3);
            var basis = new LicenseInfo { Product = old.Product, Licensee = old.Licensee, Email = old.Email, MachineCodes = codes, Expires = old.Expires };
            NewLicense("transfert", basis, true, "transfert de " + old.Id + (string.IsNullOrWhiteSpace(oldCode) ? "" : " (ancien PC " + oldCode + ")"));
        }

        /// <summary>Lit le nom, l'e-mail et le code du PC dans le texte de demande colle.</summary>
        private static string lastRequestProduct;

        private static (string, string, List<string>) ParseRequest(string text)
        {
            lastRequestProduct = null;
            string name = null, email = null;
            var codes = new List<string>();
            foreach (string raw in (text ?? string.Empty).Split('\n'))
            {
                string line = raw.Trim();
                int i = line.IndexOf(':');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim().ToLowerInvariant(), v = line.Substring(i + 1).Trim();
                if (k == "produit") lastRequestProduct = v;
                else if (k == "nom") name = v;
                else if (k.Replace("-", "") == "email") email = v;
                else if (k.StartsWith("code", StringComparison.Ordinal)) codes.AddRange(Split(v));
            }
            return (name, email, codes);
        }

        private static List<string> Split(string s) =>
            (s ?? string.Empty).Split(new[] { ' ', ';', ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

        /// <summary>Lit plusieurs lignes collees, jusqu'a une ligne vide.</summary>
        private static string ReadBlock(string prompt)
        {
            Console.WriteLine(prompt);
            var sb = new StringBuilder();
            string line;
            while ((line = Console.ReadLine()) != null && line.Trim().Length > 0) sb.AppendLine(line);
            return sb.ToString();
        }

        private const string RegisterFile = "Registre_licences_DanCI.csv";

        /// <summary>Dossier de l'editeur : celui de la cle privee.</summary>
        private static string EditorFolder(string given) => Path.GetDirectoryName(Path.GetFullPath(KeyPath(given)));

        /// <summary>Ajoute une ligne au registre CSV (point-virgule, lisible par Excel).</summary>
        private static void Register(string folder, LicenseInfo l, string operation, string remark)
        {
            string path = Path.Combine(folder, RegisterFile);
            string Q(string v) => "\"" + (v ?? string.Empty).Replace("\"", "\"\"") + "\"";
            bool header = !File.Exists(path);
            using (var w = new StreamWriter(path, true, new UTF8Encoding(true)))
            {
                if (header) w.WriteLine("Date;N° de licence;Titulaire;E-mail;Type;Nombre de PC;Codes PC;Fin;Opération;Remarque");
                w.WriteLine(string.Join(";", new[]
                {
                    Q(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Q(l.Id), Q(l.Licensee), Q(l.Email), Q(l.Type),
                    Q(l.MachineCodes.Count.ToString(CultureInfo.InvariantCulture)), Q(string.Join(" ", l.MachineCodes)),
                    Q(l.Expires.HasValue ? l.Expires.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "à vie"), Q(operation), Q(remark)
                }));
            }
        }

        /// <summary>Copie dans le presse-papiers de Windows (clip.exe) ; faux ailleurs.</summary>
        private static bool ToClipboard(string text)
        {
            if (!OperatingSystem.IsWindows()) return false;
            try
            {
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("clip.exe") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                p.StandardInput.Write(text);
                p.StandardInput.Close();
                p.WaitForExit(3000);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
