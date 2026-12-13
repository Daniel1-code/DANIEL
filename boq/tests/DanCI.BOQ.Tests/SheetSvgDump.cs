using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Sheets;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Apercu SVG des modeles de feuille (ecrit seulement si DANCI_SHEET_SVG est defini).</summary>
    public class SheetSvgDump
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Svg(SheetDrawing d, PlannedSheet sheet = null)
        {
            double w = d.Format.WidthMm, h = d.Format.HeightMm;
            string F(double v) => v.ToString("0.###", Inv);
            var sb = new StringBuilder();
            sb.Append("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 " + F(w) + " " + F(h) + "' width='" + F(w * 4) + "' height='" + F(h * 4) + "'>");
            sb.Append("<rect width='100%' height='100%' fill='white'/>");
            PaperRect area = SheetPlanner.DrawingAreas(d.Format).OrderByDescending(a => a.W * a.H).First();
            double bw = area.W * 0.55, bh = area.H * 0.5, bx = area.X + (area.W - bw) / 2, by = area.Y + (area.H - bh) / 2;
            if (sheet == null)
                sb.Append("<rect x='" + F(bx) + "' y='" + F(h - by - bh) + "' width='" + F(bw) + "' height='" + F(bh) + "' fill='none' stroke='#B8C4D0' stroke-width='0.6' stroke-dasharray='4 3'/>");
            else
                foreach (ViewPlacement v in sheet.Views)
                {
                    double l = v.CenterXMm - v.WidthMm / 2, t = v.CenterYMm + v.HeightMm / 2, b = v.CenterYMm - v.HeightMm / 2;
                    sb.Append("<rect x='" + F(l) + "' y='" + F(h - t) + "' width='" + F(v.WidthMm) + "' height='" + F(v.HeightMm) + "' fill='#F3F6F9' stroke='#8FA3B5' stroke-width='0.5' stroke-dasharray='4 3'/>" +
                              "<text x='" + F(l) + "' y='" + F(h - b + 6) + "' font-family='Arial' font-size='4' font-weight='bold' fill='#2B3440'>" +
                              System.Security.SecurityElement.Escape(v.View.Name) + "  " + sheet.ScaleText + "</text>");
                }
            foreach (DrawFill f in d.Fills)
                sb.Append("<polygon fill='" + f.Color + "' points='" + string.Join(" ", f.Points.Select(p => F(p.X) + "," + F(h - p.Y))) + "'/>");
            foreach (DrawLine l in d.Lines)
                sb.Append("<line x1='" + F(l.X1) + "' y1='" + F(h - l.Y1) + "' x2='" + F(l.X2) + "' y2='" + F(h - l.Y2) + "' stroke='" + l.Color + "' stroke-width='" + F(l.PaperEdge ? 0.3 : 0.12 + 0.13 * l.Weight) + "'/>");
            foreach (LogoSlot s in d.Logos)
                sb.Append("<rect x='" + F(s.X) + "' y='" + F(h - s.Y - s.H) + "' width='" + F(s.W) + "' height='" + F(s.H) + "' fill='#FFFFFF22' stroke='#8FA3B5' stroke-width='0.3' stroke-dasharray='1 1'/>" +
                          "<text x='" + F(s.X + s.W / 2) + "' y='" + F(h - s.Y - s.H / 2 + 1) + "' font-family='Arial' font-size='2.6' fill='#8FA3B5' text-anchor='middle'>LOGO</text>");
            if (d.View3DSlot.HasValue)
            {
                PaperRect r = d.View3DSlot.Value;
                double u = Math.Min(r.W / 5.2, r.H / 5.4), cx = r.X + r.W / 2, cy = h - (r.Y + r.H / 2);
                string P(double x, double y, double z) => F(cx + ((x - y) * 0.87 + 0.17) * u) + "," + F(cy + ((x + y) * 0.5 - z - 0.1) * u);
                sb.Append("<polygon fill='#C9D6E2' stroke='#2B3440' stroke-width='0.2' points='" + P(0, 2.4, 0) + " " + P(2, 2.4, 0) + " " + P(2, 2.4, 2) + " " + P(0, 2.4, 2) + "'/>");
                sb.Append("<polygon fill='#9FB3C6' stroke='#2B3440' stroke-width='0.2' points='" + P(2, 0, 0) + " " + P(2, 2.4, 0) + " " + P(2, 2.4, 2) + " " + P(2, 0, 2) + "'/>");
                sb.Append("<polygon fill='#E6EEF5' stroke='#2B3440' stroke-width='0.2' points='" + P(0, 0, 2) + " " + P(2, 0, 2) + " " + P(2, 2.4, 2) + " " + P(0, 2.4, 2) + "'/>");
            }
            foreach (DrawText t in d.Texts)
                sb.Append("<text x='" + F(t.X) + "' y='" + F(h - t.YTop + t.SizeMm) + "' font-family='Arial' font-size='" + F(t.SizeMm * 1.4) + "' font-weight='" + (t.Bold ? "bold" : "normal") + "' fill='" + t.Color + "'>" +
                          System.Security.SecurityElement.Escape(t.Text) + "</text>");
            sb.Append("</svg>");
            return sb.ToString();
        }

        [Fact]
        public void Ecrire_les_apercus()
        {
            string dir = Environment.GetEnvironmentVariable("DANCI_SHEET_SVG");
            var info = new ProjectInfo
            {
                Name = "Immeuble de bureaux R+2", Purpose = "Construction neuve", Location = "Kinshasa, Gombe", Number = "2026-014",
                Architect = "Atelier X", Contractor = "Entreprise Z", Revision = "B", Author = "D. Amisi", CheckedBy = "J. Mbuyi", Status = "APD",
                Company = new PartyInfo { ShortName = "DanCI", Name = "Dan Consult Intelligence", Activity = "Bureau d'études", City = "Kinshasa", Country = "RDC", Phone = "+243 000 000", Email = "contact@exemple.cd", Logo = "x.png" },
                ClientParty = new PartyInfo { Name = "Société Y", Address = "12 avenue X", City = "Kinshasa", Logo = "y.png" }
            };
            foreach (SheetModel m in new[] { SheetModel.Holo, SheetModel.Signal, SheetModel.Epure })
                foreach (string f in new[] { "A3", "A1" })
                {
                    string svg = Svg(SheetDesign.Build(info, "P01", "Plan du rez-de-chaussée", "1:100", PaperFormat.Find(f), m, new DateTime(2026, 12, 13)));
                    Assert.StartsWith("<svg", svg);
                    if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "feuille_" + m + "_" + f + ".svg"), svg);
                }

            // 0.249.0 : couleurs choisies + tableau d'aciers.
            var look = new SheetLook { Model = SheetModel.Signal, Accent = "#7B5CFF", Dark = "#1F1640" };
            string custom = Svg(SheetDesign.Build(info, "C01", "Coupe AA", "1:50", PaperFormat.Find("A3"), look, new DateTime(2026, 12, 13)));
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "feuille_couleurs_A3.svg"), custom);
            var bs = new DanCI.BOQ.Core.Reinforcement.BarScheduleResult();
            string[] traces = { "0,150 0,0 3200,0 3200,150", "0,0 4000,0", "0,0 250,0 250,400 0,400 0,0 40,40", "0,300 0,0 2600,0" };
            for (int hh = 0; hh < 4; hh++)
            {
                var host = new DanCI.BOQ.Core.Reinforcement.BarHost { Key = "H" + hh, Label = "Poutre P" + (hh + 1), Category = "Ossature", Level = "R+1", ConcreteM3 = 0.42 };
                for (int b = 0; b < 4; b++)
                {
                    var bar = new DanCI.BOQ.Core.Reinforcement.BarItem { Mark = (b + 1).ToString(), Shape = b == 2 ? "51" : "21", DiameterMm = b == 2 ? 8 : 12, Count = 4, BarLengthM = 3.5, TotalLengthM = 14, MassKg = 12.43, Dimensions = "A=3200 · B=150", Sketch = DanCI.BOQ.Core.Reinforcement.BarShape.Parse(traces[b]) };
                    host.Bars.Add(bar);
                    bs.Items.Add(bar);
                }
                bs.Hosts.Add(host);
            }
            bs.ByDiameter.Add(new DanCI.BOQ.Core.Reinforcement.DiameterTotal { DiameterMm = 8, KgPerM = 0.395, Bars = 16, TotalLengthM = 56, MassKg = 22.1, StockBars = 5, StockLengthM = 12 });
            bs.ByDiameter.Add(new DanCI.BOQ.Core.Reinforcement.DiameterTotal { DiameterMm = 12, KgPerM = 0.888, Bars = 48, TotalLengthM = 168, MassKg = 149.2, StockBars = 15, StockLengthM = 12 });
            PaperFormat fa3 = PaperFormat.Find("A3");
            var tpages = BarSheetTable.Build(bs, fa3, SheetDesign.Resolve(new SheetLook()), "Immeuble de bureaux R+2");
            SheetDrawing td = SheetDesign.Build(info, "F01", "Nomenclature des aciers", string.Empty, fa3, new SheetLook(), new DateTime(2026, 12, 13));
            td.Fills.InsertRange(0, tpages[0].Fills);
            td.Lines.AddRange(tpages[0].Lines);
            td.Texts.AddRange(tpages[0].Texts);
            if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "feuille_aciers_A3.svg"), Svg(td, new PlannedSheet()));

            // 0.248.0 : dispositions (plusieurs vues par feuille, vue seule).
            var plans = new[] { "RDC", "R+1", "R+2", "Toiture" }.Select((n, i) => new SheetViewInput { Key = n, Name = n, Kind = SheetViewKind.Plan, WidthMm = 18000, HeightMm = 11000, Order = i }).ToList();
            plans.Add(new SheetViewInput { Key = "AA", Name = "Coupe AA", Kind = SheetViewKind.Section, WidthMm = 18000, HeightMm = 9500 });
            plans.Add(new SheetViewInput { Key = "BB", Name = "Coupe BB", Kind = SheetViewKind.Section, WidthMm = 11000, HeightMm = 9500 });
            foreach (SheetLayout lay in new[] { SheetLayout.Grouped, SheetLayout.Single })
            {
                SheetPlan plan = SheetPlanner.Plan(plans, new SheetOptions { Format = "A1", Layout = lay }, null);
                PlannedSheet first = plan.Sheets[0], sec = plan.Sheets.First(x => x.Kind == SheetViewKind.Section);
                foreach (PlannedSheet ps in new[] { first, sec })
                {
                    string svg = Svg(SheetDesign.Build(info, ps.Number, ps.Name, ps.ScaleText, plan.Format, SheetModel.Holo, new DateTime(2026, 12, 13)), ps);
                    if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "disposition_" + lay + "_" + ps.Number + ".svg"), svg);
                }
            }
        }
    }
}
