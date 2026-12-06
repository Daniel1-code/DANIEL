using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Reserves (0.137.0).</summary>
    public class ReserveTests
    {
        private const string Png1x1 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";

        private static ReserveRegister Sample()
        {
            var reg = new ReserveRegister();
            ReserveRecord a = ReserveBook.Create(reg, new DateTime(2027, 6, 1));
            a.Company = "Plomberie Sahel"; a.Description = "Fuite sous évier cuisine"; a.Level = "RDC"; a.Severity = ReserveSeverity.Major; a.DueDate = new DateTime(2027, 6, 10);
            ReserveRecord b = ReserveBook.Create(reg, new DateTime(2027, 6, 1));
            b.Company = "Gros œuvre BTP"; b.Description = "Fissure linteau baie séjour"; b.Severity = ReserveSeverity.Blocking;
            ReserveRecord c = ReserveBook.Create(reg, new DateTime(2027, 6, 2));
            c.Company = "plomberie sahel "; c.Description = "Robinet WC qui goutte";
            return reg;
        }

        [Fact]
        public void Numerotation_et_resume()
        {
            ReserveRegister reg = Sample();
            Assert.Equal(new[] { 1, 2, 3 }, reg.Reserves.Select(r => r.Number));
            Assert.Equal(4, reg.NextNumber);
            ReserveSummary s = ReserveBook.Summarize(reg.Reserves, new DateTime(2027, 6, 15));
            Assert.Equal(3, s.Open);
            Assert.Equal(1, s.Overdue);
            Assert.Equal(1, s.BlockingNotClosed);
            Assert.Equal(2, s.ByCompany.First().Value);              // meme entreprise, casse et espaces differents
        }

        [Fact]
        public void Cycle_levee_refus_acceptation()
        {
            ReserveRegister reg = Sample();
            ReserveRecord a = reg.Reserves[0];
            Assert.NotNull(ReserveBook.Reject(a, "pas faite", DateTime.Today));        // pas encore levee
            Assert.Null(ReserveBook.MarkLifted(a, new DateTime(2027, 6, 8), "joint refait"));
            Assert.Equal(ReserveStatus.Lifted, a.Status);
            Assert.False(a.IsOverdue(new DateTime(2027, 6, 20)));
            Assert.NotNull(ReserveBook.Reject(a, " ", DateTime.Today));               // motif obligatoire
            Assert.Null(ReserveBook.Reject(a, "fuit encore", new DateTime(2027, 6, 9)));
            Assert.Equal(ReserveStatus.Open, a.Status);
            Assert.Single(a.Rejections);
            Assert.NotNull(ReserveBook.Accept(a, "", DateTime.Today));
            Assert.Null(ReserveBook.Accept(a, "MOE", new DateTime(2027, 6, 12)));   // constatee levee au controle
            Assert.Equal(new DateTime(2027, 6, 12), a.LiftedOn);
            Assert.NotNull(ReserveBook.Delete(reg, a));
            Assert.Null(ReserveBook.Delete(reg, reg.Reserves[1]));
            Assert.Equal(2, reg.Reserves.Count);
            var empty = new ReserveRecord { Number = 9 };
            Assert.NotNull(ReserveBook.MarkLifted(empty, DateTime.Today, null));       // sans description
        }

        [Fact]
        public void Enregistrer_photo_et_exporter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-res-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = ReserveRegisterStore.PathFor(proj);
                Assert.EndsWith("Immeuble_DanCI_reserves.json", path);
                ReserveRegister reg = Sample();
                string src = Path.Combine(dir, "photo.png");
                File.WriteAllBytes(src, Convert.FromBase64String(Png1x1));
                string n1 = ReserveRegisterStore.ImportPhoto(proj, 1, src);
                string n2 = ReserveRegisterStore.ImportPhoto(proj, 1, src);
                Assert.Equal("R001_1.png", n1);
                Assert.Equal("R001_2.png", n2);
                reg.Reserves[0].Photos.Add(n1);
                reg.Reserves[0].Photos.Add("absente.jpg");
                reg.Reserves[0].Elements.Add(ReserveElement.Of(new ElementRef(123, 45)));
                ReserveRegisterStore.Save(path, reg);
                ReserveRegisterStore.Save(path, reg);
                var issues = new List<BoqIssue>();
                ReserveRegister back = ReserveRegisterStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(new ElementRef(123, 45), back.Reserves[0].Elements.Single().ToRef());
                Assert.Contains("\"Major\"", File.ReadAllText(path));

                var req = new ReserveExportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Today = new DateTime(2027, 6, 15), Register = back };
                var (pdf, xlsx) = ReserveDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Reserves.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx)) Assert.Equal("oui", wb.Worksheet(1).Cell(5, 12).GetString());

                req.Company = "Plomberie Sahel";
                Assert.Equal(2, req.Selected.Count());
                var one = ReserveDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Reserves_Plomberie_Sahel.pdf", one.Pdf);

                File.WriteAllText(path, "{ pas du json");
                Assert.Null(ReserveRegisterStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
