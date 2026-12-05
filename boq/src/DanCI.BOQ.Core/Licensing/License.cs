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
    /// Produits DanCI (0.132.0). Le nom du produit fait partie du texte SIGNE de la licence : une licence
    /// n'ouvre que le produit qu'elle nomme. Ces textes ne doivent JAMAIS changer une fois des licences emises.
    /// </summary>
    public static class LicenseProducts
    {
        /// <summary>DanCI — Metre &amp; BOQ (nom de toutes les licences emises avant 0.132.0).</summary>
        public const string Boq = "DanCI — Métré & BOQ";
        /// <summary>Pack complet DanCI Studio : ouvre les 10 extensions du Studio (pas le BOQ).</summary>
        public const string StudioPack = "DanCI Studio — Pack complet";
        /// <summary>Prefixe des extensions du Studio : « DanCI Studio — 06 Change Tracker ».</summary>
        public const string StudioPrefix = "DanCI Studio — ";

        /// <summary>Nom signe d'une extension du Studio, ex. Studio("06", "Change Tracker").</summary>
        public static string Studio(string number, string name) => StudioPrefix + number + " " + name;

        /// <summary>Licence sans nom de produit (impossible en pratique : le nom par defaut est celui du BOQ).</summary>
        public static bool Covers(LicenseInfo l, IEnumerable<string> accepted)
        {
            if (accepted == null) return true;
            string p = string.IsNullOrWhiteSpace(l?.Product) ? Boq : l.Product.Trim();
            return accepted.Any(a => string.Equals(a, p, StringComparison.Ordinal));
        }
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
        /// <summary>E-mail du titulaire (format 2) : a ressaisir a l'activation, avec le nom.</summary>
        [JsonPropertyName("email")] public string Email { get; set; }
        /// <summary>Format de la licence : 2 = activation nominative (nom + e-mail ressaisis, poste lie).</summary>
        [JsonPropertyName("format")] public int Format { get; set; }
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
            if (Format >= 2)
                return string.Join("\n", new[]
                {
                    "DANCI-LICENCE-2", Product ?? "", Id ?? "", Licensee ?? "", Email ?? "", Contact ?? "", Type ?? "",
                    Seats.ToString(CultureInfo.InvariantCulture),
                    string.Join(",", (MachineCodes ?? new List<string>()).Select(LicenseManager.NormalizeCode).OrderBy(c => c, StringComparer.Ordinal)),
                    D(IssuedAt), D(Expires)
                });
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
        WrongMachine,
        /// <summary>Licence arrivee a son terme, dans le delai de grace (tout fonctionne encore).</summary>
        Grace,
        /// <summary>Nom ou e-mail saisis differents de ceux de la licence.</summary>
        IdentityMismatch,
        /// <summary>L'horloge du poste a ete reculee : DanCI refuse de s'ouvrir tant que la date n'est pas corrigee.</summary>
        ClockBack,
        /// <summary>Licence valide, mais pour un autre produit DanCI (ex. cle Change Tracker collee dans le BOQ).</summary>
        WrongProduct
    }

    /// <summary>Nom et e-mail saisis par le client a l'activation.</summary>
    public sealed class LicenseIdentity
    {
        [JsonPropertyName("nom")] public string Name { get; set; }
        [JsonPropertyName("email")] public string Email { get; set; }

        /// <summary>Comparaison souple : espaces en trop et majuscules ignores ; tout le reste doit etre identique.</summary>
        public static string Norm(string s) => string.Join(" ", (s ?? string.Empty).Trim().ToUpperInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));

        public bool Matches(LicenseInfo l) => l != null && Norm(Name) == Norm(l.Licensee) && Norm(Email) == Norm(l.Email);
    }

    /// <summary>Etat de la licence sur ce poste.</summary>
    public sealed class LicenseStatus
    {
        public LicenseState State { get; set; }
        public LicenseInfo License { get; set; }
        public int DaysLeft { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        /// <summary>Licence de l'editeur lui-meme (n° DANCI-EDITEUR-…) : aucune mention de licence sur ses documents.</summary>
        public bool IsPublisher => License?.Id != null && License.Id.StartsWith("DANCI-EDITEUR", StringComparison.OrdinalIgnoreCase) && !IsEvaluation;

        /// <summary>Titulaire a imprimer en pied de page des exports ; null pendant l'essai et pour l'editeur.</summary>
        public string ExportLicensee => IsEvaluation || IsPublisher ? null : License?.Licensee;

        /// <summary>Vrai : les exports portent la mention « version d'evaluation ».</summary>
        public bool IsEvaluation => State != LicenseState.Licensed && State != LicenseState.Grace;

        /// <summary>
        /// Vrai : DanCI ne s'ouvre pas (seule la fenetre d'activation s'affiche). Essai termine, licence expiree
        /// apres le delai de grace, horloge reculee, ou licence refusee une fois l'essai termine.
        /// </summary>
        public bool IsBlocked => State == LicenseState.TrialExpired || State == LicenseState.Expired || State == LicenseState.ClockBack ||
                                 ((State == LicenseState.Invalid || State == LicenseState.WrongMachine || State == LicenseState.IdentityMismatch || State == LicenseState.WrongProduct) && DaysLeft <= 0);

        /// <summary>Rappel de renouvellement (30 derniers jours, puis delai de grace) ; null sinon.</summary>
        public string Reminder => State == LicenseState.Grace ? Title
            : State == LicenseState.Licensed && DaysLeft >= 0 && DaysLeft <= LicenseManager.ReminderDays
                ? "Votre licence DanCI se termine dans " + DaysLeft + " jour(s) : pensez à la renouveler." : null;
        /// <summary>Mention portee par les exports (null si licence valide).</summary>
        public string ExportNotice => !IsEvaluation ? null
            : State == LicenseState.Trial ? "Version d'évaluation de DanCI — Métré & BOQ (essai, " + DaysLeft + " jour(s) restant(s))"
            : "Version d'évaluation de DanCI — Métré & BOQ : sans licence valide";
        public string Color => State == LicenseState.Grace ? "#FFC21A" : State == LicenseState.Licensed ? (DaysLeft >= 0 && DaysLeft <= 30 ? "#FFC21A" : "#2EBD6B") : State == LicenseState.Trial ? "#FFC21A" : "#F0306E";
    }

    /// <summary>
    /// Verification des licences et periode d'essai (0.112.0) : essai de 15 jours, puis DanCI ne s'ouvre plus sans
    /// licence ; licence liee au poste et au nom + e-mail ressaisis ; rappel 30 jours avant la fin, 7 jours de grace ;
    /// horloge reculee detectee. Tout fonctionne sans Internet : la licence est signee par l'editeur.
    /// </summary>
    public static class LicenseManager
    {
        public const int TrialDays = 15;
        public const int GraceDays = 7;
        public const int ReminderDays = 30;
        /// <summary>Recul d'horloge tolere (fuseaux, correction de l'heure) avant de refuser l'ouverture.</summary>
        public const int ClockToleranceDays = 2;
        /// <summary>Adresse a laquelle les clients envoient leur demande d'activation.</summary>
        public const string PublisherEmail = "ridvadany@gmail.com";
        /// <summary>WhatsApp de l'editeur pour les demandes d'activation (format international).</summary>
        public const string PublisherWhatsApp = "+243971850675";
        public const string PublisherWhatsAppDisplay = "+243 971 850 675";

        /// <summary>Lien Gmail (navigateur) avec la demande pre-remplie : pour les clients sans logiciel de messagerie.</summary>
        public static string GmailLink(string subject, string body) =>
            "https://mail.google.com/mail/?view=cm&fs=1&to=" + Uri.EscapeDataString(PublisherEmail) +
            "&su=" + Uri.EscapeDataString(subject ?? string.Empty) + "&body=" + Uri.EscapeDataString(body ?? string.Empty);

        /// <summary>Lien WhatsApp (application ou WhatsApp Web) vers l'editeur, message pre-rempli.</summary>
        public static string WhatsAppLink(string text) =>
            "https://wa.me/" + new string(PublisherWhatsApp.Where(char.IsDigit).ToArray()) + "?text=" + Uri.EscapeDataString(text ?? string.Empty);

        /// <summary>Lien de messagerie installee (Outlook, Courrier...).</summary>
        public static string MailtoLink(string subject, string body) =>
            "mailto:" + PublisherEmail + "?subject=" + Uri.EscapeDataString(subject ?? string.Empty) + "&body=" + Uri.EscapeDataString(body ?? string.Empty);
        public const string KeyPrefix = "DANCI-CLE:";
        public const string FileExtension = ".danci-licence";
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        /// <summary>Cle publique de l'editeur (la cle privee, qui signe les licences, n'est jamais livree).</summary>
        public const string PublisherPublicKey = "MIIBojANBgkqhkiG9w0BAQEFAAOCAY8AMIIBigKCAYEAmhuDLssG+drG6/AZ9B/Wgkyyr0oZqij/KwY+5i+oHzB81xTRdr6YwrumqnvzP2214GqHaplqzekMxIESA/IoesC3inik3DJ3lrUkO8RRSzByxbBn0NN0pKzGPeWlS8N4M1cjvdkUV5XedVE3IzcOdO7wZLK1XN34iCtrrAuquCi9+T6QWxvxVza2rOOkpimSXBHq7/llkLukF0j9nbdrQmTbFl+6vIulNzniUbCuBQcyFY3tUZ9DgIaOGvKtUzqCSu+1dvyO+otZSd0JfKKfOWneM2pqYKlzepVIn7XfATdMh+6Qe/d2tH1h5+tKmSRHGS842H0US7p38WehA1B2D6OUAijC2iSesqFDuOxgVt427QobsnTJy9mDwU/PZ5qTA0jHoJ1nJ2EYnnGSaHMQXScu2S5QYDRyNOdYaEGyl2GfB/18xYlzg7O747SSLDChcSXbLc/AeXrCZsoTPAxvrlu4nvC6MoZUt/7RvIN1vxLCP80u1/I6HlkaT64Umb0xAgMBAAE=";

        public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "BOQ");
        public static string MachineFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DanCI", "BOQ");
        public static string UserLicensePath => Path.Combine(UserFolder, "licence" + FileExtension);
        public static string MachineLicensePath => Path.Combine(MachineFolder, "licence" + FileExtension);
        public static string TrialPath => Path.Combine(UserFolder, "essai.json");
        public static string IdentityPath => Path.Combine(UserFolder, "activation.json");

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
        public static LicenseStatus Evaluate(string licenseText, string machineCode, DateTime today, DateTime trialStart, string publicKey = null,
            LicenseIdentity identity = null, DateTime? lastSeen = null, IEnumerable<string> acceptedProducts = null)
        {
            today = today.Date;
            if (lastSeen.HasValue && today < lastSeen.Value.Date.AddDays(-ClockToleranceDays))
                return new LicenseStatus
                {
                    State = LicenseState.ClockBack, DaysLeft = 0, Title = "Date du poste incorrecte",
                    Detail = "La date de ce PC (" + today.ToString("dd/MM/yyyy", Fr) + ") est antérieure à la dernière utilisation de DanCI (" +
                             lastSeen.Value.ToString("dd/MM/yyyy", Fr) + "). Remettez la date et l'heure de Windows à l'heure exacte, puis relancez DanCI."
                };
            if (!string.IsNullOrWhiteSpace(licenseText))
            {
                LicenseInfo l;
                try { l = Parse(licenseText); } catch (Exception) { l = null; }
                if (l == null || !Verify(l, publicKey))
                    return Trial(trialStart, today, LicenseState.Invalid, "Licence invalide (modifiée, illisible ou non signée par l'éditeur).");
                if (!LicenseProducts.Covers(l, acceptedProducts))
                    return Trial(trialStart, today, LicenseState.WrongProduct, "Cette licence est celle de « " + l.Product + " » : elle n'ouvre pas « " +
                                 string.Join(" » ni « ", acceptedProducts) + " ».");
                if (l.Format >= 2 && (identity == null || !identity.Matches(l)))
                    return Trial(trialStart, today, LicenseState.IdentityMismatch, "Le nom ou l'e-mail saisis ne sont pas ceux de la licence : saisissez-les exactement comme dans votre demande d'activation.");
                if (l.Type == LicenseTypes.Workstation &&
                    !(l.MachineCodes ?? new List<string>()).Any(c => NormalizeCode(c) == NormalizeCode(machineCode)))
                    return Trial(trialStart, today, LicenseState.WrongMachine, "Cette licence est attribuée à un autre PC ; code de ce PC : " + machineCode + ".");
                if (l.Expires.HasValue && today > l.Expires.Value.Date)
                {
                    int over = (int)(today - l.Expires.Value.Date).TotalDays;
                    if (over <= GraceDays)
                        return new LicenseStatus { State = LicenseState.Grace, License = l, DaysLeft = GraceDays - over,
                            Title = "Licence terminée le " + l.Expires.Value.ToString("dd/MM/yyyy", Fr) + " — délai de grâce : " + (GraceDays - over) + " jour(s)",
                            Detail = "Titulaire : " + l.Licensee + ". Tout fonctionne encore ; renouvelez la licence avant la fin du délai de grâce, sinon DanCI ne s'ouvrira plus." };
                    return new LicenseStatus { State = LicenseState.Expired, License = l, DaysLeft = 0,
                        Title = "Licence expirée le " + l.Expires.Value.ToString("dd/MM/yyyy", Fr),
                        Detail = "Titulaire : " + l.Licensee + ". Renouvelez la licence pour rouvrir DanCI : vos fichiers projet sont intacts." };
                }
                int left = l.Expires.HasValue ? (int)(l.Expires.Value.Date - today).TotalDays : -1;
                string type = l.Type == LicenseTypes.Workstation ? ((l.MachineCodes?.Count ?? 0) > 1 ? "licence " + l.MachineCodes.Count + " postes" : "licence 1 poste") : l.Type == LicenseTypes.Evaluation ? "licence d'évaluation" : "licence entreprise" + (l.Seats > 0 ? " (" + l.Seats + " postes)" : string.Empty);
                return new LicenseStatus
                {
                    State = LicenseState.Licensed, License = l, DaysLeft = left,
                    Title = "Licence valide — " + l.Licensee,
                    Detail = type + " n° " + l.Id + (string.IsNullOrWhiteSpace(l.Email) ? string.Empty : " (" + l.Email + ")") +
                             (l.Expires.HasValue ? ", jusqu'au " + l.Expires.Value.ToString("dd/MM/yyyy", Fr) + " (" + left + " jour(s))" : ", à vie") + "."
                };
            }
            return Trial(trialStart, today, null, null);
        }

        private static LicenseStatus Trial(DateTime trialStart, DateTime today, LicenseState? problem, string why)
        {
            int left = TrialDays - (int)(today - trialStart.Date).TotalDays;
            if (left > TrialDays) left = TrialDays;
            if (problem.HasValue)
                return new LicenseStatus { State = problem.Value, DaysLeft = Math.Max(0, left),
                                           Title = problem == LicenseState.WrongMachine ? "Licence d'un autre PC" : problem == LicenseState.IdentityMismatch ? "Nom ou e-mail incorrect"
                                                 : problem == LicenseState.WrongProduct ? "Licence d'un autre produit DanCI" : "Licence invalide",
                                           Detail = why + (left > 0 ? " Essai : " + left + " jour(s) restant(s)." : " Période d'essai terminée : DanCI ne s'ouvre pas sans licence valide.") };
            if (left > 0)
                return new LicenseStatus { State = LicenseState.Trial, DaysLeft = left, Title = "Période d'essai — " + left + " jour(s) restant(s)",
                                           Detail = "Toutes les fonctions sont disponibles ; les exports portent la mention « version d'évaluation ». Activez une licence pour la retirer." };
            return new LicenseStatus { State = LicenseState.TrialExpired, DaysLeft = 0, Title = "Période d'essai terminée",
                                       Detail = "DanCI ne s'ouvre plus sans licence : envoyez votre demande d'activation, puis collez la clé reçue. Vos fichiers projet sont intacts." };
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
            string text = DecodeKey(File.ReadAllText(sourcePath));
            LicenseStatus s = Evaluate(text, machineCode, today, today, null, ReadIdentity());
            if (s.State == LicenseState.Licensed || s.State == LicenseState.Grace)
            {
                Directory.CreateDirectory(UserFolder);
                File.WriteAllText(UserLicensePath, text, new UTF8Encoding(false));
            }
            return s;
        }

        // ---------------------------------------------------------------- activation par cle (format 2)

        /// <summary>Cle d'activation : la licence signee en un bloc de texte a copier-coller (e-mail, WhatsApp).</summary>
        public static string EncodeKey(LicenseInfo l)
        {
            // JSON compact : champs vides omis, accents non echappes (cle plus courte a copier).
            string json = JsonSerializer.Serialize(l, new JsonSerializerOptions
            {
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
            var sb = new StringBuilder(KeyPrefix);
            for (int i = 0; i < b64.Length; i += 64) sb.Append('\n').Append(b64.Substring(i, Math.Min(64, b64.Length - i)));
            return sb.ToString();
        }

        /// <summary>Texte de licence (JSON) a partir d'une cle collee ou d'un fichier ; renvoie le texte tel quel s'il est deja du JSON.</summary>
        public static string DecodeKey(string text)
        {
            string t = (text ?? string.Empty).Trim();
            if (t.StartsWith("{", StringComparison.Ordinal)) return t;
            int i = t.IndexOf(KeyPrefix, StringComparison.OrdinalIgnoreCase);
            if (i >= 0) t = t.Substring(i + KeyPrefix.Length);
            string b64 = new string(t.Where(c => char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=').ToArray());
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
            catch (FormatException) { return null; }
        }

        /// <summary>
        /// Active DanCI avec la cle recue : verifie la signature, le PC, le nom et l'e-mail saisis, la date ;
        /// si tout est bon, enregistre la licence et l'identite pour cet utilisateur.
        /// </summary>
        public static LicenseStatus Activate(string keyText, string name, string email, string machineCode, DateTime today,
            string folder = null, string publicKey = null, IEnumerable<string> acceptedProducts = null)
        {
            string text = DecodeKey(keyText);
            var id = new LicenseIdentity { Name = (name ?? string.Empty).Trim(), Email = (email ?? string.Empty).Trim() };
            if (string.IsNullOrWhiteSpace(text))
                return new LicenseStatus { State = LicenseState.Invalid, Title = "Clé illisible", Detail = "Collez la clé reçue en entier, de « " + KeyPrefix + " » jusqu'à la dernière ligne." };
            LicenseStatus s = Evaluate(text, machineCode, today, today.AddDays(-TrialDays), publicKey, id, null, acceptedProducts);
            if (s.State == LicenseState.Licensed || s.State == LicenseState.Grace)
            {
                folder = folder ?? UserFolder;
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "licence" + FileExtension), text, new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(folder, "activation.json"), JsonSerializer.Serialize(id, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
            }
            return s;
        }

        /// <summary>Nom et e-mail enregistres a l'activation ; null si aucune activation.</summary>
        public static LicenseIdentity ReadIdentity(string path = null)
        {
            try
            {
                // Celle de l'utilisateur, sinon celle du poste (deploiement par le service informatique).
                path = path ?? (File.Exists(IdentityPath) ? IdentityPath : Path.Combine(MachineFolder, "activation.json"));
                return File.Exists(path) ? JsonSerializer.Deserialize<LicenseIdentity>(File.ReadAllText(path)) : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Derniere date d'utilisation connue (controle du recul d'horloge) ; null la premiere fois.</summary>
        public static DateTime? LastSeen(string path = null)
        {
            try
            {
                path = path ?? TrialPath;
                if (!File.Exists(path)) return null;
                var doc = JsonDocument.Parse(File.ReadAllText(path));
                return doc.RootElement.TryGetProperty("vu", out JsonElement e) && e.TryGetDateTime(out DateTime d) ? d : (DateTime?)null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Enregistre la date du jour comme derniere utilisation si elle est plus recente (jamais en arriere).</summary>
        public static void TouchLastSeen(DateTime today, string path = null)
        {
            try
            {
                path = path ?? TrialPath;
                DateTime start = TrialStart(path);
                DateTime? seen = LastSeen(path);
                DateTime keep = seen.HasValue && seen.Value.Date > today.Date ? seen.Value.Date : today.Date;
                File.WriteAllText(path, "{ \"debut\": \"" + start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\", \"vu\": \"" +
                                        keep.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\" }");
            }
            catch (Exception) { }
        }

        /// <summary>Texte de la demande d'activation a envoyer a l'editeur.</summary>
        public static string RequestText(string name, string email, string machineCode, string product = null, string version = null) =>
            "DEMANDE D'ACTIVATION — " + (product ?? "DanCI Métré & BOQ") + "\n" +
            (product == null ? string.Empty : "Produit : " + product + "\n") +
            "Nom : " + (name ?? string.Empty).Trim() + "\n" +
            "E-mail : " + (email ?? string.Empty).Trim() + "\n" +
            "Code du PC : " + machineCode + "\n" +
            "Version : " + (version ?? DanCI.BOQ.Core.ProductInfo.ApplicationVersion) + "\n" +
            "Date : " + DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Marque d'essai (0.112.1) : date de debut d'essai et derniere date d'utilisation, signees (HMAC) avec le code du PC.
    /// Elle est ecrite a plusieurs endroits du PC (fichiers de l'utilisateur et du poste, registre) que la
    /// desinstallation ne touche pas : la date la plus ANCIENNE l'emporte, une marque supprimee est reecrite,
    /// une marque modifiee a la main est detectee (essai considere comme termine).
    /// </summary>
    public static class TrialMarker
    {
        private const string Prefix = "DT1.";
        // Secret d'obfuscation (pas une protection cryptographique forte : il est dans le programme).
        private static readonly byte[] Secret = Encoding.UTF8.GetBytes("DanCI|essai|7c1e9b52-4f0a-4d8e-9a61-b3f02d6c88e4");

        public sealed class Info
        {
            public DateTime Start { get; set; }
            public DateTime LastSeen { get; set; }
        }

        /// <summary>Resultat de la lecture de toutes les marques : debut le plus ancien, derniere date la plus recente.</summary>
        public sealed class Merged
        {
            public DateTime? Start { get; set; }
            public DateTime? LastSeen { get; set; }
            /// <summary>Une marque au moins a ete modifiee a la main (signature fausse).</summary>
            public bool Tampered { get; set; }
        }

        public static string Encode(DateTime start, DateTime lastSeen, string machineCode)
        {
            string body = start.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + lastSeen.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            string b = Convert.ToBase64String(Encoding.UTF8.GetBytes(body));
            return Prefix + b + "." + Mac(b, machineCode);
        }

        /// <summary>Marque lue ; null si absente ou illisible ; tampered = signature fausse.</summary>
        public static Info Decode(string text, string machineCode, out bool tampered)
        {
            tampered = false;
            string t = (text ?? string.Empty).Trim();
            if (!t.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            string[] parts = t.Substring(Prefix.Length).Split('.');
            if (parts.Length != 2) { tampered = true; return null; }
            if (!string.Equals(Mac(parts[0], machineCode), parts[1], StringComparison.Ordinal)) { tampered = true; return null; }
            try
            {
                string[] d = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0])).Split('|');
                return new Info
                {
                    Start = DateTime.ParseExact(d[0], "yyyyMMdd", CultureInfo.InvariantCulture),
                    LastSeen = DateTime.ParseExact(d[1], "yyyyMMdd", CultureInfo.InvariantCulture)
                };
            }
            catch (Exception) { tampered = true; return null; }
        }

        /// <summary>Fusionne les marques trouvees (et l'ancien fichier essai.json en clair) : debut le plus ancien, derniere date la plus recente.</summary>
        public static Merged Merge(IEnumerable<string> markers, string machineCode, IEnumerable<DateTime> legacyStarts = null, IEnumerable<DateTime> legacySeen = null)
        {
            var m = new Merged();
            foreach (string text in markers ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(text)) continue;
                Info i = Decode(text, machineCode, out bool bad);
                if (bad) m.Tampered = true;
                if (i == null) continue;
                if (!m.Start.HasValue || i.Start < m.Start) m.Start = i.Start;
                if (!m.LastSeen.HasValue || i.LastSeen > m.LastSeen) m.LastSeen = i.LastSeen;
            }
            foreach (DateTime d in legacyStarts ?? Enumerable.Empty<DateTime>())
                if (!m.Start.HasValue || d.Date < m.Start) m.Start = d.Date;
            foreach (DateTime d in legacySeen ?? Enumerable.Empty<DateTime>())
                if (!m.LastSeen.HasValue || d.Date > m.LastSeen) m.LastSeen = d.Date;
            return m;
        }

        private static string Mac(string body, string machineCode)
        {
            using (var h = new HMACSHA256(Secret))
            {
                byte[] x = h.ComputeHash(Encoding.UTF8.GetBytes(body + "|" + LicenseManager.NormalizeCode(machineCode)));
                return BitConverter.ToString(x, 0, 12).Replace("-", string.Empty);
            }
        }
    }
}
