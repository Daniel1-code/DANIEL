using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using DanCI.BOQ.Core.Licensing;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Licences : signature, falsification, expiration, poste, essai ; jamais de blocage, seulement la mention.</summary>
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
        public void Essai_de_trente_jours_jamais_bloquant()
        {
            LicenseStatus day5 = LicenseManager.Evaluate(null, "X", Today, Today.AddDays(-5));
            Assert.Equal(LicenseState.Trial, day5.State);
            Assert.Equal(25, day5.DaysLeft);
            Assert.Contains("25 jour", day5.ExportNotice);
            LicenseStatus after = LicenseManager.Evaluate(null, "X", Today, Today.AddDays(-45));
            Assert.Equal(LicenseState.TrialExpired, after.State);
            Assert.Contains("utilisable", after.Detail);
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
    }
}
