using System;
using System.IO;
using System.Linq;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Word;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class WordExportTests
    {
        [Fact]
        public void Le_devis_Word_est_valide_et_complet()
        {
            ExportContext ctx = ExportTests.Context();
            byte[] bytes = BoqWordWriter.Generate(ctx);
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_WORD");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, bytes);

            using (var ms = new MemoryStream(bytes))
            using (WordprocessingDocument doc = WordprocessingDocument.Open(ms, false))
            {
                // Le fichier respecte le schema Office : Word l'ouvre sans « reparer ».
                var errors = new OpenXmlValidator().Validate(doc).Take(10).Select(e => e.Description + " @ " + e.Path?.XPath).ToList();
                Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors));

                string text = doc.MainDocumentPart.Document.Body.InnerText;
                Assert.Contains("BORDEREAU DES QUANTITÉS", text);
                Assert.Contains("RÉCAPITULATIF PAR LOT", text);
                Assert.Contains("TOTAL TTC", text);
                Assert.Contains("Lu et approuvé", text);
                // Ligne sans prix : signalee, jamais inventee.
                Assert.Contains("MINORANTS", text);
                foreach (var line in ctx.Boq.AllLines.Where(l => l.Amount.HasValue).Take(3))
                    Assert.Contains(line.Code, text);
                Assert.NotNull(doc.MainDocumentPart.HeaderParts.FirstOrDefault());
                Assert.NotNull(doc.MainDocumentPart.FooterParts.FirstOrDefault());
            }
        }

        [Fact]
        public void Taille_des_images_lue_dans_l_en_tete()
        {
            string png = Path.Combine(Path.GetTempPath(), "danci-word-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                // PNG 3 x 2 minimal (en-tete IHDR suffisant pour la lecture de la taille).
                byte[] b = new byte[33];
                new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 3, 0, 0, 0, 2 }.CopyTo(b, 0);
                File.WriteAllBytes(png, b);
                var size = typeof(BoqWordWriter).GetMethod("PixelSize", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                    .Invoke(null, new object[] { png });
                Assert.Equal((3, 2), ((int, int))size);
            }
            finally { File.Delete(png); }
        }
    }
}
