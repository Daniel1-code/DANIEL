using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DanCI.BOQ.Core.Licensing
{
    /// <summary>Types de licence.</summary>
    public static class LicenseTypes
    {
        /// <summary>Tous les postes de l'entreprise titulaire.</summary>
        public const string Company = "entreprise";
        /// <summary>Postes nommes (codes de poste listes dans la licence).</summary>
        public const string Workstation = "poste";
        /// <summary>Essai prolonge, nominatif, a date de fin.</summary>
        public const string Evaluation = "evaluation";
    }

    /// <summary>
    /// Licence DanCI : fichier texte « .danci-licence » (JSON) signe par l'editeur (RSA 3072, SHA-256).
    /// La signature couvre tous les champs : modifier un caractere la rend invalide.
    /// </summary>
    public sealed class LicenseInfo
    {
        [JsonPropertyName("produit")] public string Product { get; set; } = "DanCI — Métré & BOQ";
        [JsonPropertyName("numero")] public string Id { get; set; }
        [JsonPropertyName("titulaire")] public string Licensee { get; set; }
        [JsonPropertyName("contact")] public string Contact { get; set; }
        [JsonPropertyName("type")] public string Type { get; set; } = LicenseTypes.Company;
        /// <summary>Nombre de postes prevus au contrat (indicatif pour « entreprise »).</summary>
        [JsonPropertyName("postes")] public int Seats { get; set; }
        /// <summary>Codes des postes autorises (type « poste »).</summary>
        [JsonPropertyName("codesPostes")] public List<string> MachineCodes { get; set; } = new List<string>();
        [JsonPropertyName("emiseLe")] public DateTime IssuedAt { get; set; }
        /// <summary>Fin de la licence ; null = sans limite de duree.</summary>
        [JsonPropertyName("finLe")] public DateTime? Expires { get; set; }
        [JsonPropertyName("signature")] public string Signature { get; set; }

        /// <summary>Texte signe : la licence sans sa signature, champs dans un ordre fixe, dates ISO.</summary>
        public string Payload()
        {
            string D(DateTime? d) => d.HasValue ? d.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
            return string.Join("\n", new[]
            {
                "DANCI-LICENCE-1", Product ?? "", Id ?? "", Licensee ?? "", Contact ?? "", Type ?? "",
                Seats.ToString(CultureInfo.InvariantCulture),
                string.Join(",", (MachineCodes ?? new List<string>()).Select(LicenseManager.NormalizeCode).OrderBy(c => c, StringComparer.Ordinal)),
                D(IssuedAt), D(Expires)
            });
        }
    }

    public enum LicenseState
    {
        /// <summary>Licence valide.</summary>
        Licensed,
        /// <summary>Periode d'essai en cours.</summary>
        Trial,
        /// <summary>Periode d'essai terminee, pas de licence.</summary>
        TrialExpired,
        /// <summary>Licence arrivee a son terme.</summary>
        Expired,
        /// <summary>Fichier de licence modifie, illisible ou non signe par l'editeur.</summary>
        Invalid,
        /// <summary>Licence « poste » d'un autre poste.</summary>
        WrongMachine
    }

    /// <summary>Etat de la licence sur ce poste.</summary>
    public sealed class LicenseStatus
    {
        public LicenseState State { get; set; }
        public LicenseInfo License { get; set; }
        public int DaysLeft { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        /// <summary>Vrai : les exports portent la mention « version d'evaluation » (rien n'est bloque).</summary>
        public bool IsEvaluation => State != LicenseState.Licensed;
        /// <summary>Mention portee par les exports (null si licence valide).</summary>
        public string ExportNotice => !IsEvaluation ? null
            : State == LicenseState.Trial ? "Version d'évaluation de DanCI — Métré & BOQ (essai, " + DaysLeft + " jour(s) restant(s))"
            : "Version d'évaluation de DanCI — Métré & BOQ : sans licence valide";
        public string Color => State == LicenseState.Licensed ? (DaysLeft >= 0 && DaysLeft <= 30 ? "#FFC21A" : "#2EBD6B") : State == LicenseState.Trial ? "#FFC21A" : "#F0306E";
    }

    /// <summary>
    /// Verification des licences et periode d'essai. Rien n'est jamais bloque : sans licence valide,
    /// l'extension fonctionne entierement et ses exports portent la mention « version d'evaluation ».
    /// </summary>
    public static class LicenseManager
    {
        public const int TrialDays = 30;
        public const string FileExtension = ".danci-licence";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Cle publique de l'editeur (la cle privee, qui signe les licences, n'est jamais livree).</summary>
        public const string PublisherPublicKey = "MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEAmhuDLssG+drG6/AZ9B/Wgkyyr0oZqij/KwY+5i+oHzB81xTRdr6YwrumqnvzP2214GqHaplqzekMxIESA/IoesC3inik3DJ3lrUkO8RRSzByxbBn0NN0pKzGPeWlS8N4M1cjvdkUV5XedVE3IzcOdO7wZLK1XN34iCtrrAuquCi9+T6QWxvxVza2rOOkpimSXBHq7/llkLukF0j9nbdrQmTbFl+6vIulNzniUbCuBQcyFY3tUZ9DgIaOGvKtUzqCSu+1dvyO+otZSd0JfKKfOWneM2pqYKlzepVIn7XfATdMh+6Qe/d2tH1h5+tKmSRHGS842H0US7p38WehA1B2D6OUAijC2iSesqFDuOxgVt427QobsnTJy9mDwU/PZ5qTA0jHoJ1nJ2EYnnGSaHMQXScu2S5QYDRyNOdYaEGyl2GfB/18xYlzg7O747SSLDChcSXbLc/AeXrCZsoTPAxvrlu4nvC6MoZUt/7RvIN1vxLCP80u1/I6HlkaT64Umb0xAgMBAAE=";

        public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "BOQ");
        public static string MachineFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DanCI", "BOQ");
        public static string UserLicensePath => Path.Combine(UserFolder, "licence" + FileExtension);
        public static string MachineLicensePath => Path.Combine(MachineFolder, "licence" + FileExtension);
        public static string TrialPath => Path.Combine(UserFolder, "essai.json");

        public static string NormalizeCode(string code) =>
            new string((code ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

        /// <summary>Code du poste : empreinte courte (16 caracteres) de l'identifiant de la machine, ex. 7F3A-91C2-0B5E-44D8.</summary>
        public static string MachineCode(string machineId)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes("DanCI|" + (machineId ?? string.Empty).Trim().ToUpperInvariant()));
                string hex = BitConverter.ToString(h, 0, 8).Replace("-", string.Empty);
                return hex.Substring(0, 4) + "-" + hex.Substring(4, 4) + "-" + hex.Substring(8, 4) + "-" + hex.Substring(12, 4);
            }
        }

        public static LicenseInfo Parse(string text) => JsonSerializer.Deserialize<LicenseInfo>(text);

        public static string Serialize(LicenseInfo l) =>
            JsonSerializer.Serialize(l, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        /// <summary>Signe une licence avec la cle privee (PEM) de l'editeur. Reserve a l'outil de licences.</summary>
        public static void Sign(LicenseInfo l, string privateKeyPem)
        {
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportFromPem(privateKeyPem);
                l.Signature = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(l.Payload()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            }
        }

        /// <summary>La signature est-elle celle de l'editeur ?</summary>
        public static bool Verify(LicenseInfo l, string publicKey = null)
        {
            if (l == null || string.IsNullOrWhiteSpace(l.Signature)) return false;
            try
            {
                using (RSA rsa = RSA.Create())
                {
                    rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey ?? PublisherPublicKey), out int _);
                    return rsa.VerifyData(Encoding.UTF8.GetBytes(l.Payload()), Convert.FromBase64String(l.Signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>Etat de la licence. licenseText null = pas de licence ; trialStart = premier lancement.</summary>
        public static LicenseStatus Evaluate(string licenseText, string machineCode, DateTime today, DateTime trialStart, string publicKey = null)
        {
            today = today.Date;
            if (!string.IsNullOrWhiteSpace(licenseText))
            {
                LicenseInfo l;
                try { l = Parse(licenseText); } catch (Exception) { l = null; }
                if (l == null || !Verify(l, publicKey))
                    return Trial(trialStart, today, LicenseState.Invalid, "Fichier de licence invalide (modifié, illisible ou non signé par l'éditeur).");
                if (l.Expires.HasValue && today > l.Expires.Value.Date)
                    return new LicenseStatus { State = LicenseState.Expired, License = l, DaysLeft = 0,
                        Title = "Licence expirée le " + l.Expires.Value.ToString("dd/MM/yyyy", Fr),
                        Detail = "Titulaire : " + l.Licensee + ". Les exports portent la mention « version d'évaluation » jusqu'au renouvellement." };
                if (l.Type == LicenseTypes.Workstation &&
                    !(l.MachineCodes ?? new List<string>()).Any(c => NormalizeCode(c) == NormalizeCode(machineCode)))
                    return Trial(trialStart, today, LicenseState.WrongMachine, "Cette licence est attribuée à d'autres postes ; code de ce poste : " + machineCode + ".");
                int left = l.Expires.HasValue ? (int)(l.Expires.Value.Date - today).TotalDays : -1;
                string type = l.Type == LicenseTypes.Workstation ? "licence par poste" : l.Type == LicenseTypes.Evaluation ? "licence d'évaluation" : "licence entreprise" + (l.Seats > 0 ? " (" + l.Seats + " postes)" : string.Empty);
                return new LicenseStatus
                {
                    State = LicenseState.Licensed, License = l, DaysLeft = left,
                    Title = "Licence valide — " + l.Licensee,
                    Detail = type + " n° " + l.Id + (l.Expires.HasValue ? ", jusqu'au " + l.Expires.Value.ToString("dd/MM/yyyy", Fr) + " (" + left + " jour(s))" : ", sans limite de durée") + "."
                };
            }
            return Trial(trialStart, today, null, null);
        }

        private static LicenseStatus Trial(DateTime trialStart, DateTime today, LicenseState? problem, string why)
        {
            int left = TrialDays - (int)(today - trialStart.Date).TotalDays;
            if (left > TrialDays) left = TrialDays;
            if (problem.HasValue)
                return new LicenseStatus { State = problem.Value, DaysLeft = Math.Max(0, left), Title = problem == LicenseState.WrongMachine ? "Licence d'un autre poste" : "Licence invalide",
                                           Detail = why + " Les exports portent la mention « version d'évaluation »." };
            if (left > 0)
                return new LicenseStatus { State = LicenseState.Trial, DaysLeft = left, Title = "Période d'essai — " + left + " jour(s) restant(s)",
                                           Detail = "Toutes les fonctions sont disponibles ; les exports portent la mention « version d'évaluation ». Installez une licence pour la retirer." };
            return new LicenseStatus { State = LicenseState.TrialExpired, DaysLeft = 0, Title = "Période d'essai terminée",
                                       Detail = "L'extension reste utilisable ; les exports portent la mention « version d'évaluation ». Installez une licence pour la retirer." };
        }

        /// <summary>Date du premier lancement (creee au premier appel).</summary>
        public static DateTime TrialStart(string path = null)
        {
            path = path ?? TrialPath;
            try
            {
                if (File.Exists(path))
                {
                    var doc = JsonDocument.Parse(File.ReadAllText(path));
                    if (doc.RootElement.TryGetProperty("debut", out JsonElement e) && e.TryGetDateTime(out DateTime d)) return d;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                DateTime now = DateTime.Today;
                File.WriteAllText(path, "{ \"debut\": \"" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\" }");
                return now;
            }
            catch (Exception) { return DateTime.Today; }
        }

        /// <summary>Texte de la licence installee : celle de l'utilisateur, sinon celle du poste (tous utilisateurs) ; null sinon.</summary>
        public static string ReadInstalled()
        {
            foreach (string p in new[] { UserLicensePath, MachineLicensePath })
            {
                try { if (File.Exists(p)) return File.ReadAllText(p); } catch (Exception) { }
            }
            return null;
        }

        /// <summary>Installe une licence pour l'utilisateur (copie dans AppData) si elle est valide pour ce poste.</summary>
        public static LicenseStatus Install(string sourcePath, string machineCode, DateTime today)
        {
            string text = File.ReadAllText(sourcePath);
            LicenseStatus s = Evaluate(text, machineCode, today, today);
            if (s.State == LicenseState.Licensed)
            {
                Directory.CreateDirectory(UserFolder);
                File.WriteAllText(UserLicensePath, text, new UTF8Encoding(false));
            }
            return s;
        }
    }
}
