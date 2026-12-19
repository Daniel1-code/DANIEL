using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Export;
using DanCI.BOQ.Export.Excel;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class PowerBiTests
    {
        private static T With<T>(Func<XLWorkbook, ExportContext, T> check)
        {
            ExportContext ctx = LevelBreakdownTests.Context();
            string path = Path.Combine(Path.GetTempPath(), "danci-pbi-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                PowerBiWorkbook.Write(ctx, path);
                using (var wb = new XLWorkbook(path)) return check(wb, ctx);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static IXLTable Table(XLWorkbook wb, string name) =>
            wb.Worksheets.SelectMany(w => w.Tables).Single(t => t.Name == name);

        private static decimal Sum(IXLTable t, string column) =>
            t.DataRange.Rows().Select(r => r.Field(column)).Where(c => !c.IsEmpty()).Sum(c => (decimal)c.GetDouble());

        [Fact]
        public void Tous_les_tableaux_nommes_sont_presents()
        {
            With((wb, ctx) =>
            {
                var names = wb.Worksheets.SelectMany(w => w.Tables).Select(t => t.Name).ToList();
                Assert.Equal(PowerBiWorkbook.TableNames.OrderBy(n => n), names.OrderBy(n => n));
                Assert.Equal("Lisez-moi", wb.Worksheets.First().Name);
                return 0;
            });
        }

        [Fact]
        public void Montants_par_niveau_redonnent_le_total_des_travaux()
        {
            With((wb, ctx) =>
            {
                Assert.Equal(ctx.Boq.WorksTotal, Math.Round(Sum(Table(wb, "T_Montants_niveau"), "Montant"), 2));
                Assert.Equal(ctx.Boq.WorksTotal, Math.Round(Sum(Table(wb, "T_Lots"), "Total lot"), 2));
                Assert.Equal(ctx.Boq.AllLines.Count(), Table(wb, "T_Articles").DataRange.RowCount());
                return 0;
            });
        }

        [Fact]
        public void Cles_de_liaison_coherentes_et_prix_absent_laisse_vide()
        {
            With((wb, ctx) =>
            {
                IXLTable art = Table(wb, "T_Articles");
                var keys = art.DataRange.Rows().Select(r => r.Field("Clé ligne").GetDouble()).ToList();
                Assert.Equal(keys.Count, keys.Distinct().Count());
                Assert.All(Table(wb, "T_Montants_niveau").DataRange.Rows(), r => Assert.Contains(r.Field("Clé ligne").GetDouble(), keys));
                var levels = Table(wb, "T_Niveaux").DataRange.Rows().Select(r => r.Field("Niveau").GetString()).ToList();
                Assert.Equal(levels.Count, levels.Distinct().Count());
                Assert.All(Table(wb, "T_Elements").DataRange.Rows(), r => Assert.Contains(r.Field("Niveau").GetString(), levels));
                // Ligne sans prix : PU et Montant vides (pas zero).
                int unpriced = ctx.Boq.AllLines.Count(l => !l.Amount.HasValue);
                Assert.True(unpriced > 0);
                Assert.Equal(unpriced, art.DataRange.Rows().Count(r => r.Field("Montant").IsEmpty()));
                Assert.Equal(1, Table(wb, "T_Projet").DataRange.RowCount());
                return 0;
            });
        }
    }
}
