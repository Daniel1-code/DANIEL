using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Export.Contract;
using DocumentFormat.OpenXml.Packaging;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class TenderTests
    {
        private static BoqResult Boq(bool priced)
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            c.Prices = new PriceLibrary
            {
                SchemaVersion = 1, Name = "test",
                Prices = priced ? new List<PriceEntry> { TestData.Price("03.01", BoqUnit.CubicMeter, 150m) } : new List<PriceEntry>()
            };
            c.Settings.Currency = Currency.USD;
            var q = new[] { TestData.Concrete(1, 10), TestData.Concrete(2, 5) };
            return new BoqEngine().Build(q, c);
        }

        private static TenderFile Filled()
        {
            TenderFile f = TenderBook.NewFile();
            f.Authority = "Ministère des Travaux publics";
            f.Subject = "Construction d'une école";
            f.Reference = "DAO-001";
            f.Deadline = new DateTime(2027, 1, 15, 10, 0, 0);
            f.OpeningDate = new DateTime(2027, 1, 15, 10, 30, 0);
            f.SubmissionPlace = "Secrétariat de la cellule des marchés";
            f.ExecutionDays = 180;
            f.BidValidityDays = 90;
            return f;
        }

        [Fact]
        public void Nouveau_dossier_liste_type_des_pieces()
        {
            TenderFile f = TenderBook.NewFile();
            Assert.Equal(TenderBook.StandardPieces.Length, f.Pieces.Count);
            Assert.All(f.Pieces, p => Assert.False(p.Provided));
            Assert.Null(f.LegalFramework);                       // jamais devine
            Assert.Equal("0 / 16 fournie", TenderBook.PiecesSummary(f, DateTime.Today));
        }

        [Fact]
        public void Compte_a_rebours_et_pieces_perimees()
        {
            var f = new TenderFile { Deadline = new DateTime(2027, 1, 15, 10, 0, 0) };
            Assert.StartsWith("Dépôt dans 5 jours", TenderBook.Countdown(f, new DateTime(2027, 1, 10, 9, 0, 0)));
            Assert.StartsWith("Dépôt aujourd'hui", TenderBook.Countdown(f, new DateTime(2027, 1, 15, 8, 0, 0)));
            Assert.StartsWith("Date limite dépassée", TenderBook.Countdown(f, new DateTime(2027, 1, 17, 8, 0, 0)));
            Assert.Equal(string.Empty, TenderBook.Countdown(new TenderFile(), DateTime.Now));

            // Perimee a la date limite, meme si encore valable aujourd'hui.
            var p = new TenderPiece { Name = "Attestation fiscale", Provided = true, ValidUntil = new DateTime(2027, 1, 10) };
            Assert.True(TenderBook.IsExpired(p, f, new DateTime(2027, 1, 5)));
            p.ValidUntil = new DateTime(2027, 2, 1);
            Assert.False(TenderBook.IsExpired(p, f, new DateTime(2027, 1, 5)));
        }

        [Fact]
        public void Controles_du_dossier()
        {
            List<TenderCheck> empty = TenderBook.CheckDossier(new TenderFile(), null);
            Assert.Contains(empty, c => c.IsBlocking && c.Text.StartsWith("Autorité"));
            Assert.Contains(empty, c => c.IsBlocking && c.Text.StartsWith("Aucun article"));
            Assert.Contains(empty, c => !c.IsBlocking && c.Text.StartsWith("Cadre juridique"));

            TenderFile f = Filled();
            List<TenderCheck> ok = TenderBook.CheckDossier(f, Boq(false));
            Assert.DoesNotContain(ok, c => c.IsBlocking);

            f.OpeningDate = f.Deadline.Value.AddDays(-1);
            Assert.Contains(TenderBook.CheckDossier(f, Boq(false)), c => c.IsBlocking && c.Text.Contains("AVANT"));
        }

        [Fact]
        public void Controles_de_l_offre()
        {
            TenderFile f = Filled();
            var now = new DateTime(2027, 1, 5);
            List<TenderCheck> c = TenderBook.CheckOffer(f, Boq(false), null, now);
            Assert.Contains(c, x => x.IsBlocking && x.Text.Contains("sans prix"));
            Assert.Contains(c, x => x.IsBlocking && x.Text.StartsWith("Notre entreprise"));
            Assert.Contains(c, x => x.IsBlocking && x.Text.StartsWith("Signataire"));
            Assert.Contains(c, x => x.Text.StartsWith("Pièce non fournie"));

            f.Signatory = "J. Kabila";
            f.ProposedDays = 200;
            foreach (TenderPiece p in f.Pieces) p.Provided = true;
            f.Pieces[0].ValidUntil = new DateTime(2027, 1, 1);
            List<TenderCheck> d = TenderBook.CheckOffer(f, Boq(true), new PartyInfo { Name = "BTP Sarl" }, now);
            Assert.DoesNotContain(d, x => x.Text.Contains("sans prix"));
            Assert.Contains(d, x => x.Text.Contains("dépasse le délai demandé"));
            Assert.Contains(d, x => x.Text.StartsWith("Pièce périmée"));
            Assert.Contains(TenderBook.CheckOffer(f, Boq(true), new PartyInfo { Name = "BTP" }, new DateTime(2027, 2, 1)), x => x.Text.Contains("dépassée"));
        }

        [Fact]
        public void Enregistrement_et_relecture()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci_ao_" + Guid.NewGuid().ToString("N"));
            string project = Path.Combine(dir, "Ecole" + ProjectFile.Extension);
            try
            {
                string path = TenderStore.PathFor(project);
                Assert.EndsWith("Ecole_DanCI_appel_offres.json", path);
                Assert.Equal(16, TenderStore.Load(path, new List<BoqIssue>()).Pieces.Count);   // absent : liste type

                TenderFile f = Filled();
                f.Pieces[2].Provided = true;
                f.Pieces[2].ValidUntil = new DateTime(2027, 3, 1);
                TenderStore.Save(path, f);
                TenderStore.Save(path, f);                                                       // remplacement
                TenderFile back = TenderStore.Load(path, new List<BoqIssue>());
                Assert.Equal("DAO-001", back.Reference);
                Assert.Equal(180, back.ExecutionDays);
                Assert.True(back.Pieces[2].Provided);
                Assert.Equal(new DateTime(2027, 3, 1), back.Pieces[2].ValidUntil);

                File.WriteAllText(path, "{ pas du json");
                var issues = new List<BoqIssue>();
                Assert.Null(TenderStore.Load(path, issues));
                Assert.NotEmpty(issues);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        private static string WordText(string path)
        {
            using (WordprocessingDocument d = WordprocessingDocument.Open(path, false)) return d.MainDocumentPart.Document.Body.InnerText;
        }

        [Fact]
        public void Dossier_prix_vides_et_offre_chiffree()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci_ao_" + Guid.NewGuid().ToString("N"));
            try
            {
                var r = new TenderExportRequest
                {
                    IsDossier = true, ProjectFilePath = Path.Combine(dir, "Ecole" + ProjectFile.Extension), ProjectTitle = "École",
                    Today = new DateTime(2027, 1, 5), Tender = Filled(), Boq = Boq(true),
                    Project = new ProjectInfo { Company = new PartyInfo { Name = "BTP Sarl" } }
                };
                var (docx, xlsx) = TenderDocuments.Write(dir, r);
                Assert.EndsWith("Ecole_DAO.docx", docx);
                string text = WordText(docx);
                Assert.Contains("DOSSIER D'APPEL D'OFFRES", text);
                Assert.Contains("DAO-001", text);
                Assert.Contains("Pièce 7", text);
                Assert.Contains("à compléter", text);                 // cadre juridique non saisi
                Assert.DoesNotContain("150,00", text);                 // le dossier ne montre pas nos prix
                using (var wb = new XLWorkbook(xlsx))
                {
                    IXLWorksheet dqe = wb.Worksheet("DQE");
                    IXLCell line = dqe.CellsUsed().First(x => x.GetString() == "03.01");
                    Assert.True(dqe.Cell(line.Address.RowNumber, 5).IsEmpty());
                    Assert.True(dqe.Cell(line.Address.RowNumber, 6).HasFormula);
                    Assert.Equal(16, wb.Worksheet("Pièces").LastRowUsed().RowNumber() - 1);
                }

                r.IsDossier = false;
                r.Tender.Signatory = "J. Kabila";
                var (offer, offerXlsx) = TenderDocuments.Write(dir, r);
                Assert.EndsWith("Ecole_Offre.docx", offer);
                string o = WordText(offer);
                Assert.Contains("OFFRE", o);
                Assert.Contains("BTP Sarl", o);
                Assert.Contains("150,00", o);
                Assert.Contains("J. Kabila", o);
                Assert.Contains("MANQUANTE", o);                       // pieces non cochees
                using (var wb = new XLWorkbook(offerXlsx))
                {
                    IXLWorksheet dqe = wb.Worksheet("DQE");
                    IXLCell line = dqe.CellsUsed().First(x => x.GetString() == "03.01");
                    Assert.Equal(150.0, dqe.Cell(line.Address.RowNumber, 5).GetDouble());
                    Assert.Equal(2250.0, dqe.Cell(line.Address.RowNumber, 6).GetDouble(), 2);   // 15 m3 x 150
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Fact]
        public void Offre_avec_prix_manquant_signalee()
        {
            var r = new TenderExportRequest { IsDossier = false, Today = DateTime.Today, Tender = Filled(), Boq = Boq(false) };
            string path = Path.Combine(Path.GetTempPath(), "danci_ao_" + Guid.NewGuid().ToString("N") + ".docx");
            try
            {
                File.WriteAllBytes(path, TenderDocuments.Word(r));
                string o = WordText(path);
                Assert.Contains("À CHIFFRER", o);
                Assert.Contains("INCOMPLET", o);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}
