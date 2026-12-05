using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Pdf;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Devis illustré (0.122.0) : PDF client court, montants identiques au BOQ.</summary>
    public class IllustratedQuoteTests
    {
        private static ExportContext Context()
        {
            ExportContext ctx = LevelBreakdownTests.Context();
            ctx.LevelOrder = new[] { "Fondation", "RDC", "Étage 1", "Toiture" };
            ctx.LevelElevations = new Dictionary<string, double> { ["Fondation"] = -1.5, ["RDC"] = 0, ["Étage 1"] = 3.2, ["Toiture"] = 6.4 };
            return ctx;
        }

        [Fact]
        public void Devis_illustre_PDF_genere_avec_garde_coup_d_oeil_et_detail()
        {
            ExportContext ctx = Context();
            byte[] pdf = IllustratedQuotePdf.Generate(ctx);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            Assert.True(pdf.Length > 10000);
            string keep = Environment.GetEnvironmentVariable("DANCI_KEEP_ILLUSTRE");
            if (!string.IsNullOrEmpty(keep)) File.WriteAllBytes(keep, pdf);
        }

        [Fact]
        public void Le_dessin_du_batiment_a_un_etage_par_niveau_avec_son_montant()
        {
            ExportContext ctx = Context();
            var blocks = LevelBreakdown.Build(ctx.Boq, ctx.LevelOrder);
            DashboardVisuals v = DashboardVisuals.Build(blocks, ctx.LevelElevations, null, null, null, "USD");
            string svg = IllustratedQuotePdf.BuildingSvg(v, "USD", false, 500, 280);
            Assert.StartsWith("<svg", svg);
            // 3 faces par etage, plus le bloc de la part du montant quand il y en a une.
            Assert.Equal(v.Levels.Count * 3 + v.Levels.Count(l => l.Share > 0m), svg.Split("<polygon").Length - 1);
            Assert.Equal(v.Levels.Count, svg.Split(" USD · ").Length - 1);
            Assert.Contains(">RDC (", svg);
            Assert.EndsWith("</svg>", IllustratedQuotePdf.BuildingSvg(null, "USD", true, 100, 100));
        }

        [Fact]
        public void Sans_BOQ_message_clair()
        {
            var ex = Assert.Throws<ArgumentException>(() => IllustratedQuotePdf.Generate(new ExportContext()));
            Assert.Contains("analyse", ex.Message);
        }
    }
}
