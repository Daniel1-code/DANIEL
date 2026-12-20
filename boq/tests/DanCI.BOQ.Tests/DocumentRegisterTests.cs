using System;
using System.Collections.Generic;
using System.IO;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Export.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Registre des plans et documents (0.143.0).</summary>
    public class DocumentRegisterTests
    {
        private static DocumentRegisterFile Sample()
        {
            var reg = new DocumentRegisterFile { VisaDelayDays = 15 };
            ProjectDocument p1 = DocumentBook.Create(reg, new DateTime(2027, 3, 1));
            p1.Code = "STR-PLN-RDC-01"; p1.Title = "Coffrage plancher haut RDC"; p1.Lot = "03"; p1.Author = "BET Structure"; p1.Reviewer = "Bureau de contrôle";
            ProjectDocument p2 = DocumentBook.Create(reg, new DateTime(2027, 3, 1));
            p2.Code = "ARC-PLN-R1-01"; p2.Title = "Plan R+1";
            return reg;
        }

        [Fact]
        public void Indices_visas_et_retards()
        {
            DocumentRegisterFile reg = Sample();
            ProjectDocument p1 = reg.Documents[0], p2 = reg.Documents[1];
            Assert.Equal(2, p2.Number);
            Assert.Equal("A", p1.Current.Index);
            Assert.Equal("B", DocumentBook.NextIndex("A"));
            Assert.Equal("AA", DocumentBook.NextIndex("Z"));
            Assert.Equal("AC", DocumentBook.NextIndex("AB"));

            // visa attendu : pas de nouvel indice
            Assert.NotNull(DocumentBook.AddRevision(p1, new DateTime(2027, 3, 5), "x", out _));
            // retard : envoye le 01/03, delai 15 j -> attendu le 16/03
            Assert.Equal(new DateTime(2027, 3, 16), p1.VisaDue(15));
            Assert.False(p1.IsVisaLate(new DateTime(2027, 3, 16), 15));
            Assert.True(p1.IsVisaLate(new DateTime(2027, 3, 17), 15));
            Assert.False(p1.IsVisaLate(new DateTime(2027, 6, 1), null));            // sans delai saisi : jamais en retard

            Assert.NotNull(DocumentBook.SetVisa(p1, DocVisa.Rejected, "BC", new DateTime(2027, 3, 10), null));   // observations obligatoires
            Assert.NotNull(DocumentBook.SetVisa(p1, DocVisa.Approved, " ", new DateTime(2027, 3, 10), null));   // viseur obligatoire
            Assert.NotNull(DocumentBook.SetVisa(p1, DocVisa.Approved, "BC", new DateTime(2027, 2, 10), null));  // avant l'envoi
            Assert.Null(DocumentBook.SetVisa(p1, DocVisa.Rejected, "BC", new DateTime(2027, 3, 10), "Reprendre les réservations"));
            Assert.False(p1.IsForConstruction);
            Assert.NotNull(DocumentBook.Delete(reg, p1));                            // deja vise : garde sa trace

            Assert.NotNull(DocumentBook.AddRevision(p1, new DateTime(2027, 2, 1), null, out _));
            Assert.Null(DocumentBook.AddRevision(p1, new DateTime(2027, 3, 12), "Réservations reprises", out DocRevision b));
            Assert.Equal("B", b.Index);
            Assert.Null(DocumentBook.SetVisa(p1, DocVisa.ApprovedWithComments, "BC", new DateTime(2027, 3, 20), "Vérifier l'enrobage"));
            Assert.True(p1.IsForConstruction);
            Assert.NotNull(DocumentBook.DeleteLastRevision(p1));                     // B vise

            DocumentSummary s = DocumentBook.Summarize(reg, new DateTime(2027, 3, 20));
            Assert.Equal(2, s.Total);
            Assert.Equal(1, s.ForConstruction);
            Assert.Equal(1, s.WithComments);
            Assert.Equal(1, s.Pending);
            Assert.Equal(1, s.Late);                                                 // p2 attendu le 16/03
            Assert.Null(DocumentBook.Delete(reg, p2));
            Assert.Single(reg.Documents);
        }

        [Fact]
        public void Enregistrer_et_exporter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-doc-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                string proj = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = DocumentStore.PathFor(proj);
                Assert.EndsWith("Immeuble_DanCI_documents.json", path);
                DocumentRegisterFile reg = Sample();
                DocumentBook.SetVisa(reg.Documents[0], DocVisa.Approved, "Bureau de contrôle", new DateTime(2027, 3, 8), null);
                DocumentStore.Save(path, reg);
                DocumentStore.Save(path, reg);
                var issues = new List<BoqIssue>();
                DocumentRegisterFile back = DocumentStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(15, back.VisaDelayDays);
                Assert.Equal(DocVisa.Approved, back.Documents[0].Current.Visa);
                Assert.Contains("\"Approved\"", File.ReadAllText(path));

                var req = new DocumentExportRequest { ProjectFilePath = proj, ProjectTitle = "Immeuble", Today = new DateTime(2027, 3, 20), Register = back };
                var (pdf, xlsx) = DocumentDocuments.Write(dir, req);
                Assert.EndsWith("Immeuble_Registre_documents.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.Equal("STR-PLN-RDC-01", wb.Worksheet("Documents").Cell(4, 2).GetString());
                    Assert.Equal("oui", wb.Worksheet("Documents").Cell(4, 17).GetString());
                    Assert.Equal("oui", wb.Worksheet("Documents").Cell(5, 16).GetString());   // R+1 : visa en retard
                    Assert.Equal("A", wb.Worksheet("Indices").Cell(4, 4).GetString());
                }
                File.WriteAllText(path, "{ pas du json");
                Assert.Null(DocumentStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
