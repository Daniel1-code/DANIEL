using System;
using System.IO;
using DanCI.BOQ.Export.Excel;
using DanCI.BOQ.Export.Pdf;
using DanCI.BOQ.Export.Word;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>
    /// Habillage des documents (0.195.0) : le devis d'exemple sort en PDF, Word et Excel sans erreur.
    /// DANCI_KEEP_EXPORTS=dossier garde les trois fichiers pour les regarder.
    /// </summary>
    public class ExportLookTests
    {
        [Fact]
        public void Les_trois_documents_du_devis_sortent_sans_erreur()
        {
            var ctx = Viewer3DTests.Demo();
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_EXPORTS");
            string dir = keep ?? Path.Combine(Path.GetTempPath(), "danci_look_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string pdf = Path.Combine(dir, "Devis.pdf"), docx = Path.Combine(dir, "Devis.docx"), xlsx = Path.Combine(dir, "Devis.xlsx");
                BoqPdfWriter.Write(ctx, pdf);
                BoqWordWriter.Write(ctx, docx);
                BoqWorkbookWriter.Write(ctx, xlsx);
                Assert.True(new FileInfo(pdf).Length > 10000);
                Assert.True(new FileInfo(docx).Length > 3000);
                Assert.True(new FileInfo(xlsx).Length > 5000);
            }
            finally
            {
                if (keep == null) Directory.Delete(dir, true);
            }
        }
    }
}
