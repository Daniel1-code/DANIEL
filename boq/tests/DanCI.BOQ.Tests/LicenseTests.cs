using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using DanCI.BOQ.Core.Licensing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Licences : signature, falsification, expiration, poste, essai de 15 jours puis blocage, activation nominative, grace, horloge.</summary>
    public class LicenseTests
    {
        private static (string priv, string pub) Keys()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                return (new string(PemEncoding.Write("PRIVATE KEY", rsa.ExportPkcs8PrivateKey())), Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo()));
            }
        }

        private static readonly DateTime Today = new DateTime(2027, 3, 1);

        private static string Issue(string priv, Action<LicenseInfo> edit = null)
        {
            var l = new LicenseInfo { Id = "DANCI-T1", Licensee = "Bureau Test", Type = LicenseTypes.Company, Seats = 5, IssuedAt = new DateTime(2027, 1, 1), Expires = new DateTime(2027, 12, 31) };
            edit?.Invoke(l);
            LicenseManager.Sign(l, priv);
            return LicenseManager.Serialize(l);
        }

        [Fact]
        public void Licence_valide_puis_falsifiee()
        {
            var (priv, pub) = Keys();
            string text = Issue(priv);
            LicenseStatus ok = LicenseManager.Evaluate(text, "AAAA-BBBB-CCCC-DDDD", Today, Today, pub);
            Assert.Equal(LicenseState.Licensed, ok.State);
            Assert.False(ok.IsEvaluation);
            Assert.Null(ok.ExportNotice);
            Assert.Equal(305, ok.DaysLeft);
            Assert.Contains("Bureau Test", ok.Title);

            string forged = text.Replace("2027-12-31", "2099-12-31");
            Assert.NotEqual(text, forged);
            Assert.Equal(LicenseState.Invalid, LicenseManager.Evaluate(forged, "X", Today, Today, pub).State);
            // Une licence signee par une autre cle est refusee.
            var (otherPriv, _) = Keys();
            Assert.Equal(LicenseState.Invalid, LicenseManager.Evaluate(Issue(otherPriv), "X", Today, Today, pub).State);
        }

        [Fact]
        public void Expiration_et_poste()
        {
            var (priv, pub) = Keys();
            LicenseStatus expired = LicenseManager.Evaluate(Issue(priv, l => l.Expires = new DateTime(2027, 2, 1)), "X", Today, Today, pub);
            Assert.Equal(LicenseState.Expired, expired.State);
            Assert.NotNull(expired.ExportNotice);

            string station = Issue(priv, l => { l.Type = LicenseTypes.Workstation; l.MachineCodes = new List<string> { "abcd-1234-ef00-9999" }; });
            Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(station, "ABCD1234EF009999", Today, Today, pub).State);
            Assert.Equal(LicenseState.WrongMachine, LicenseManager.Evaluate(station, "FFFF-0000-1111-2222", Today, Today, pub).State);
        }

        [Fact]
        public void Essai_de_quinze_jours_puis_blocage()
        {
            LicenseStatus day5 = LicenseManager.Evaluate(null, "X", Today, Today.AddDays(-5));
            Assert.Equal(LicenseState.Trial, day5.State);
            Assert.Equal(10, day5.DaysLeft);
            Assert.False(day5.IsBlocked);
            Assert.Contains("10 jour", day5.ExportNotice);
            LicenseStatus after = LicenseManager.Evaluate(null, "X", Today, Today.AddDays(-20));
            Assert.Equal(LicenseState.TrialExpired, after.State);
            Assert.True(after.IsBlocked);
            Assert.Contains("intacts", after.Detail);
        }

        private static LicenseInfo V2(Action<LicenseInfo> edit = null)
        {
            var l = new LicenseInfo
            {
                Format = 2, Id = "DANCI-V2", Licensee = "Bureau Kongo", Email = "contact@kongo.cd", Type = LicenseTypes.Workstation,
                MachineCodes = new List<string> { "AAAA-BBBB-CCCC-DDDD", "1111-2222-3333-4444" }, IssuedAt = new DateTime(2027, 1, 1), Expires = new DateTime(2027, 12, 31)
            };
            edit?.Invoke(l);
            return l;
        }

        [Fact]
        public void Activation_nom_email_et_poste()
        {
            var (priv, pub) = Keys();
            LicenseInfo l = V2();
            LicenseManager.Sign(l, priv);
            string key = LicenseManager.EncodeKey(l);
            Assert.StartsWith(LicenseManager.KeyPrefix, key);
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci-act-" + Guid.NewGuid().ToString("N"));
            try
            {
                // Nom ou e-mail differents : refuse ; majuscules et espaces en trop : acceptes.
                Assert.Equal(LicenseState.IdentityMismatch, LicenseManager.Activate(key, "Bureau Congo", "contact@kongo.cd", "AAAA-BBBB-CCCC-DDDD", Today, folder, pub).State);
                Assert.Equal(LicenseState.IdentityMismatch, LicenseManager.Activate(key, "Bureau Kongo", "autre@kongo.cd", "AAAA-BBBB-CCCC-DDDD", Today, folder, pub).State);
                // Autre PC : refuse ; deuxieme PC de la meme licence : accepte.
                Assert.Equal(LicenseState.WrongMachine, LicenseManager.Activate(key, "Bureau Kongo", "contact@kongo.cd", "9999-9999-9999-9999", Today, folder, pub).State);
                LicenseStatus ok = LicenseManager.Activate(key, "  bureau   KONGO ", "Contact@Kongo.cd", "1111222233334444", Today, folder, pub);
                Assert.Equal(LicenseState.Licensed, ok.State);
                Assert.False(ok.IsBlocked);
                Assert.Contains("2 postes", ok.Detail);
                // La licence et l'identite enregistrees redonnent le meme etat a l'ouverture suivante.
                string saved = System.IO.File.ReadAllText(System.IO.Path.Combine(folder, "licence" + LicenseManager.FileExtension));
                LicenseIdentity id = LicenseManager.ReadIdentity(System.IO.Path.Combine(folder, "activation.json"));
                Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(saved, "1111-2222-3333-4444", Today, Today, pub, id).State);
                Assert.Equal(LicenseState.IdentityMismatch, LicenseManager.Evaluate(saved, "1111-2222-3333-4444", Today, Today.AddDays(-30), pub, null).State);
                Assert.True(LicenseManager.Evaluate(saved, "1111-2222-3333-4444", Today, Today.AddDays(-30), pub, null).IsBlocked);
                // Cle falsifiee (nom change dans la cle) : refusee.
                LicenseInfo forged = LicenseManager.Parse(LicenseManager.DecodeKey(key));
                forged.Licensee = "Pirate SARL";
                Assert.Equal(LicenseState.Invalid, LicenseManager.Activate(LicenseManager.EncodeKey(forged), "Pirate SARL", "contact@kongo.cd", "AAAA-BBBB-CCCC-DDDD", Today, folder, pub).State);
            }
            finally { if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true); }
        }

        [Fact]
        public void Rappel_grace_expiration_et_a_vie()
        {
            var (priv, pub) = Keys();
            var id = new LicenseIdentity { Name = "Bureau Kongo", Email = "contact@kongo.cd" };
            string Text(DateTime? end) { LicenseInfo l = V2(x => x.Expires = end); LicenseManager.Sign(l, priv); return LicenseManager.Serialize(l); }
            LicenseStatus soon = LicenseManager.Evaluate(Text(Today.AddDays(20)), "AAAA-BBBB-CCCC-DDDD", Today, Today, pub, id);
            Assert.Equal(LicenseState.Licensed, soon.State);
            Assert.Contains("20 jour", soon.Reminder);
            Assert.Null(LicenseManager.Evaluate(Text(Today.AddDays(90)), "AAAA-BBBB-CCCC-DDDD", Today, Today, pub, id).Reminder);
            LicenseStatus grace = LicenseManager.Evaluate(Text(Today.AddDays(-3)), "AAAA-BBBB-CCCC-DDDD", Today, Today, pub, id);
            Assert.Equal(LicenseState.Grace, grace.State);
            Assert.False(grace.IsBlocked);
            Assert.Null(grace.ExportNotice);
            Assert.Equal(4, grace.DaysLeft);
            LicenseStatus over = LicenseManager.Evaluate(Text(Today.AddDays(-8)), "AAAA-BBBB-CCCC-DDDD", Today, Today, pub, id);
            Assert.Equal(LicenseState.Expired, over.State);
            Assert.True(over.IsBlocked);
            LicenseStatus life = LicenseManager.Evaluate(Text(null), "AAAA-BBBB-CCCC-DDDD", Today, Today, pub, id);
            Assert.Equal(LicenseState.Licensed, life.State);
            Assert.Contains("à vie", life.Detail);
        }

        /// <summary>Cle creee par DanCI-Licences avec la vraie cle privee (seulement si DANCI_EDITOR_KEY_TEST est defini).</summary>
        [Fact]
        public void Cle_reelle_de_l_editeur_activee_avec_la_cle_publique_integree()
        {
            string path = Environment.GetEnvironmentVariable("DANCI_EDITOR_KEY_TEST");
            if (string.IsNullOrEmpty(path)) return;
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci-real-" + Guid.NewGuid().ToString("N"));
            try
            {
                LicenseStatus s = LicenseManager.Activate(System.IO.File.ReadAllText(path), "Bureau Kongo Construction", "contact@kongo.cd", "1111-2222-3333-4444", new DateTime(2027, 1, 15), folder);
                Assert.Equal(LicenseState.Licensed, s.State);
                Assert.Equal(LicenseState.WrongMachine, LicenseManager.Activate(System.IO.File.ReadAllText(path), "Bureau Kongo Construction", "contact@kongo.cd", "AAAA-0000-0000-0000", new DateTime(2027, 1, 15), folder).State);
            }
            finally { if (System.IO.Directory.Exists(folder)) System.IO.Directory.Delete(folder, true); }
        }

        [Fact]
        public void Marques_d_essai_signees_et_la_plus_ancienne_l_emporte()
        {
            string code = "7F3A-91C2-0B5E-44D8";
            string a = TrialMarker.Encode(new DateTime(2026, 11, 1), new DateTime(2026, 11, 20), code);
            string b = TrialMarker.Encode(new DateTime(2026, 11, 25), new DateTime(2026, 11, 28), code);
            // Reinstallation : une nouvelle marque plus recente ne remet pas l'essai a zero.
            TrialMarker.Merged m = TrialMarker.Merge(new[] { b, a, null, "" }, code);
            Assert.Equal(new DateTime(2026, 11, 1), m.Start);
            Assert.Equal(new DateTime(2026, 11, 28), m.LastSeen);
            Assert.False(m.Tampered);
            // Date modifiee a la main dans la marque : detectee.
            string body = a.Substring(4, a.IndexOf('.', 4) - 4);
            string forgedBody = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("20271201|20271201"));
            Assert.True(TrialMarker.Merge(new[] { a.Replace(body, forgedBody) }, code).Tampered);
            // Marque copiee depuis un autre PC : refusee (signee avec le code du PC).
            Assert.True(TrialMarker.Merge(new[] { a }, "0000-0000-0000-0001").Tampered);
            // Ancien fichier essai.json en clair : pris en compte.
            Assert.Equal(new DateTime(2026, 10, 1), TrialMarker.Merge(new[] { a }, code, new[] { new DateTime(2026, 10, 1) }).Start);
        }

        [Fact]
        public void Liens_d_envoi_de_la_demande()
        {
            string req = LicenseManager.RequestText("Bureau Kongo", "contact@kongo.cd", "7F3A-91C2-0B5E-44D8");
            string wa = LicenseManager.WhatsAppLink(req);
            Assert.StartsWith("https://wa.me/243971850675?text=", wa);
            Assert.Contains(Uri.EscapeDataString("Code du PC : 7F3A-91C2-0B5E-44D8"), wa);
            string gm = LicenseManager.GmailLink("Demande d'activation DanCI — Bureau Kongo", req);
            Assert.StartsWith("https://mail.google.com/mail/?view=cm&fs=1&to=ridvadany%40gmail.com&su=", gm);
            Assert.DoesNotContain(" ", gm);
            Assert.StartsWith("mailto:ridvadany@gmail.com?subject=", LicenseManager.MailtoLink("x", req));
        }

        [Fact]
        public void Licence_de_l_editeur_sans_aucune_mention()
        {
            var (priv, pub) = Keys();
            string text = Issue(priv, l => { l.Id = "DANCI-EDITEUR-0001"; l.Licensee = "DanCI — Daniel AMISI RIDVAN"; l.Expires = null; });
            LicenseStatus s = LicenseManager.Evaluate(text, "N'IMPORTE-QUEL-PC", Today, Today.AddDays(-400), pub, null, null);
            Assert.Equal(LicenseState.Licensed, s.State);
            Assert.False(s.IsBlocked);
            Assert.Null(s.ExportNotice);
            Assert.Null(s.ExportLicensee);
            Assert.Null(s.Reminder);
            Assert.Equal("Bureau Test", LicenseManager.Evaluate(Issue(priv), "X", Today, Today, pub).ExportLicensee);
        }

        [Fact]
        public void Horloge_reculee_refusee()
        {
            LicenseStatus s = LicenseManager.Evaluate(null, "X", Today, Today, null, null, Today.AddDays(10));
            Assert.Equal(LicenseState.ClockBack, s.State);
            Assert.True(s.IsBlocked);
            // Tolerance de 2 jours (fuseaux, correction de l'heure).
            Assert.Equal(LicenseState.Trial, LicenseManager.Evaluate(null, "X", Today, Today, null, null, Today.AddDays(2)).State);
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci-essai-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                LicenseManager.TouchLastSeen(Today, path);
                LicenseManager.TouchLastSeen(Today.AddDays(-5), path); // jamais en arriere
                Assert.Equal(Today, LicenseManager.LastSeen(path));
            }
            finally { System.IO.File.Delete(path); }
        }

        [Fact]
        public void Code_du_poste_stable_et_lisible()
        {
            string a = LicenseManager.MachineCode("6f1c2a9e-guid|PC-BUREAU");
            Assert.Equal(a, LicenseManager.MachineCode("6F1C2A9E-GUID|pc-bureau"));
            Assert.Matches("^[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}$", a);
            Assert.NotEqual(a, LicenseManager.MachineCode("autre"));
        }

        [Fact]
        public void Cle_publique_de_l_editeur_lisible()
        {
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(LicenseManager.PublisherPublicKey), out int _);
                Assert.Equal(3072, rsa.KeySize);
            }
        }
    

        [Fact]
        public void Mention_d_evaluation_sur_les_exports_seulement_sans_licence()
        {
            var ctx = ExportTests.Context();
            ctx.LicenseNotice = "Version d'évaluation de DanCI — Métré & BOQ : sans licence valide";
            Assert.True(DanCI.BOQ.Export.Pdf.BoqPdfWriter.Generate(ctx).Length > 1000);
            string xlsx = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci_licence_" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                    Assert.Equal(ctx.LicenseNotice, wb.Worksheet("Page de garde").Cell(1, 2).GetString());
                ctx.LicenseNotice = null;
                DanCI.BOQ.Export.Excel.BoqWorkbookWriter.Write(ctx, xlsx);
                using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
                    Assert.DoesNotContain("évaluation", wb.Worksheet("Page de garde").Cell(1, 2).GetString());
            }
            finally
            {
                System.IO.File.Delete(xlsx);
            }
        }
    

        [Fact]
        public void Guide_de_l_editeur_et_registre_des_licences()
        {
            string dir = Environment.GetEnvironmentVariable("DANCI_KEEP_LICENSE_DOCS") ?? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "danci-lic-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            byte[] pdf = DanCI.BOQ.Export.Pdf.LicenseHandbookPdf.Generate();
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "Guide_editeur_Licences_DanCI.pdf"), pdf);
            string xlsx = System.IO.Path.Combine(dir, "Registre_licences_DanCI.xlsx");
            DanCI.BOQ.Export.Excel.LicenseRegisterWorkbook.Write(xlsx);
            using (var wb = new ClosedXML.Excel.XLWorkbook(xlsx))
            {
                var ws = wb.Worksheet("Licences émises");
                Assert.Equal("Valide (sans limite)", ws.Cell(5, 10).GetString());
                ws.Cell(6, 3).Value = "Client test";
                ws.Cell(6, 8).Value = DateTime.Today.AddDays(10);
                Assert.Equal("À renouveler", ws.Cell(6, 10).GetString());
                ws.Cell(6, 8).Value = DateTime.Today.AddDays(-1);
                Assert.Equal("Expirée", ws.Cell(6, 10).GetString());
            }
        }

        [Fact]
        public void Produit_signe_une_licence_n_ouvre_que_son_produit()
        {
            var (priv, pub) = Keys();
            string boq = Issue(priv);
            string tracker = Issue(priv, l => l.Product = LicenseProducts.Studio("06", "Change Tracker"));
            string pack = Issue(priv, l => l.Product = LicenseProducts.StudioPack);
            var onlyBoq = new[] { LicenseProducts.Boq };
            var trackerOrPack = new[] { LicenseProducts.Studio("06", "Change Tracker"), LicenseProducts.StudioPack };

            // Toutes les licences emises avant 0.132.0 portent le nom du BOQ : elles restent valides pour le BOQ.
            Assert.Equal(LicenseProducts.Boq, new LicenseInfo().Product);
            Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(boq, "X", Today, Today, pub, null, null, onlyBoq).State);
            // Sans liste de produits (ancien appel), rien ne change.
            Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(tracker, "X", Today, Today, pub).State);

            LicenseStatus wrong = LicenseManager.Evaluate(tracker, "X", Today, Today, pub, null, null, onlyBoq);
            Assert.Equal(LicenseState.WrongProduct, wrong.State);
            Assert.Contains("Change Tracker", wrong.Detail);
            Assert.False(wrong.IsBlocked); // essai encore en cours
            Assert.True(LicenseManager.Evaluate(tracker, "X", Today, Today.AddDays(-30), pub, null, null, onlyBoq).IsBlocked);

            Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(tracker, "X", Today, Today, pub, null, null, trackerOrPack).State);
            Assert.Equal(LicenseState.Licensed, LicenseManager.Evaluate(pack, "X", Today, Today, pub, null, null, trackerOrPack).State);
            Assert.Equal(LicenseState.WrongProduct, LicenseManager.Evaluate(pack, "X", Today, Today, pub, null, null, onlyBoq).State);
            Assert.Equal(LicenseState.WrongProduct, LicenseManager.Evaluate(boq, "X", Today, Today, pub, null, null, trackerOrPack).State);

            // Le nom du produit est signe : le changer rend la licence invalide.
            string forged = tracker.Replace("06 Change Tracker", "Pack complet");
            Assert.Equal(LicenseState.Invalid, LicenseManager.Evaluate(forged, "X", Today, Today, pub, null, null, trackerOrPack).State);
        }

        [Fact]
        public void Demande_d_activation_nomme_le_produit()
        {
            string boq = LicenseManager.RequestText("A", "a@b.c", "1111-2222-3333-4444");
            Assert.StartsWith("DEMANDE D'ACTIVATION — DanCI Métré & BOQ", boq);
            Assert.DoesNotContain("Produit :", boq);
            string ct = LicenseManager.RequestText("A", "a@b.c", "1111-2222-3333-4444", LicenseProducts.Studio("06", "Change Tracker"), "1.0.0");
            Assert.Contains("Produit : DanCI Studio — 06 Change Tracker", ct);
            Assert.Contains("Version : 1.0.0", ct);
        }
    }
}
