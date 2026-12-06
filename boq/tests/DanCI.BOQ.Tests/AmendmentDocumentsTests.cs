using System;
using System.Collections.Generic;
using System.IO;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Export.Contract;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>PDF et Excel d'un avenant (0.133.0).</summary>
    public class AmendmentDocumentsTests
    {
        [Fact]
        public void Pdf_et_Excel_de_l_avenant_ecrits_avec_ligne_a_saisir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-avdoc-" + Guid.NewGuid().ToString("N"));
            try
            {
                var a = new AmendmentRecord
                {
                    Number = 2, Title = "Extension R+1", Date = new DateTime(2026, 12, 6), Currency = "XAF",
                    Lines = new List<AmendmentRecordLine>
                    {
                        new AmendmentRecordLine { Code = "03.01", Lot = "03", Designation = "Poteaux", Unit = "m3", DeltaQuantity = 2m, UnitPrice = 100m },
                        new AmendmentRecordLine { Code = "05.01", Lot = "05", Designation = "Cloisons", Unit = "m2", DeltaQuantity = 4m, IsNewPrice = true }
                    }
                };
                var req = new AmendmentExportRequest
                {
                    ProjectFilePath = Path.Combine(dir, "Immeuble.danciboq.json"), ProjectTitle = "Immeuble", Client = "MOA",
                    BaselineLabel = "Marché signé", BaselineDate = new DateTime(2026, 12, 1), InitialWorks = 1000m, PreviousValidated = 50m, Currency = "XAF", Amendment = a
                };
                var (pdf, xlsx) = AmendmentDocuments.Write(dir, req);
                Assert.EndsWith("_Avenant_n02.pdf", pdf);
                Assert.True(new FileInfo(pdf).Length > 1000);
                using (var wb = new XLWorkbook(xlsx))
                {
                    IXLWorksheet ws = wb.Worksheet(1);
                    Assert.Equal(200d, ws.Cell(6, 6).GetDouble());
                    Assert.Equal("PRIX À SAISIR", ws.Cell(7, 6).GetString());
                    Assert.Equal(200d, ws.Cell(8, 6).GetDouble());
                    Assert.Equal(1250d, ws.Cell(12, 6).GetDouble());
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
