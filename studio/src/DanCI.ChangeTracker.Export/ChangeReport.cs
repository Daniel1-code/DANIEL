using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Model;
using DanCI.ChangeTracker.Core;
using DanCI.Studio.Common;

namespace DanCI.ChangeTracker.Export
{
    /// <summary>Contexte d'un rapport : langue, licence, projet.</summary>
    public sealed class ReportContext
    {
        public Localizer Tr { get; set; } = Localizer.Empty;
        /// <summary>Mention « version d'evaluation » (null avec une licence valide).</summary>
        public string LicenseNotice { get; set; }
        /// <summary>Titulaire de la licence imprime en pied (null pendant l'essai).</summary>
        public string Licensee { get; set; }
        public string ToolVersion { get; set; }
        public string CountryName { get; set; }
        public string ProjectCurrency { get; set; }
        public DateTime GeneratedAt { get; set; } = DateTime.Now;
    }

    /// <summary>Rapport de comparaison : classeur Excel (5 feuilles) et CSV des modifications.</summary>
    public static class ChangeReport
    {
        private static readonly XLColor Head = XLColor.FromHtml("#0B2545");
        private static readonly XLColor AddedColor = XLColor.FromHtml("#E3F6E8");
        private static readonly XLColor RemovedColor = XLColor.FromHtml("#FDE4E4");
        private static readonly XLColor ModifiedColor = XLColor.FromHtml("#FFF4D6");

        public static string KindLabel(ChangeKind k, Localizer tr) =>
            tr.T(k == ChangeKind.Added ? "kind.added" : k == ChangeKind.Removed ? "kind.removed" : "kind.modified");

        public static string Aspects(ElementChange c, Localizer tr) => c.AspectsText(a => tr.T("aspect." + a));

        public static string Text(Notice n, Localizer tr) => n == null ? null : tr.T(n.Key, n.Args);

        public static void WriteExcel(string path, ComparisonResult r, ReportContext ctx)
        {
            if (r == null) throw new ArgumentNullException(nameof(r));
            ctx = ctx ?? new ReportContext();
            Localizer tr = ctx.Tr ?? Localizer.Empty;
            using (var wb = new XLWorkbook())
            {
                Summary(wb.AddWorksheet(Sheet(tr, "report.sheet.summary")), r, ctx);
                Changes(wb.AddWorksheet(Sheet(tr, "report.sheet.changes")), r, tr);
                Details(wb.AddWorksheet(Sheet(tr, "report.sheet.details")), r, tr);
                Cost(wb.AddWorksheet(Sheet(tr, "report.sheet.cost")), r, tr);
                Messages(wb.AddWorksheet(Sheet(tr, "report.sheet.messages")), r, tr);
                wb.Properties.Author = "DanCI Studio — Change Tracker";
                wb.Properties.Title = tr.T("report.title");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                wb.SaveAs(path);
            }
        }

        /// <summary>Nom de feuille Excel valide (31 caracteres, sans caracteres interdits).</summary>
        private static string Sheet(Localizer tr, string key)
        {
            string s = tr.T(key);
            foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' }) s = s.Replace(c, ' ');
            return s.Length > 31 ? s.Substring(0, 31) : s;
        }

        private static void Header(IXLWorksheet ws, int row, params string[] titles)
        {
            for (int i = 0; i < titles.Length; i++)
            {
                IXLCell c = ws.Cell(row, i + 1);
                c.Value = titles[i];
                c.Style.Font.Bold = true;
                c.Style.Font.FontColor = XLColor.White;
                c.Style.Fill.BackgroundColor = Head;
                c.Style.Alignment.WrapText = true;
            }
            ws.SheetView.FreezeRows(row);
        }

        private static void Summary(IXLWorksheet ws, ComparisonResult r, ReportContext ctx)
        {
            Localizer tr = ctx.Tr;
            int row = 1;
            ws.Cell(row, 1).Value = tr.T("report.title");
            ws.Cell(row, 1).Style.Font.Bold = true;
            ws.Cell(row, 1).Style.Font.FontSize = 16;
            row += 2;
            void Line(string label, object value)
            {
                ws.Cell(row, 1).Value = label;
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 2).Value = XLCellValue.FromObject(value);
                row++;
            }
            Line(tr.T("report.model"), r.B.DocumentTitle ?? r.A.DocumentTitle);
            if (!string.IsNullOrWhiteSpace(ctx.CountryName)) Line(tr.T("report.country"), ctx.CountryName);
            Line(tr.T("report.version_a"), r.A.Caption);
            Line(tr.T("report.version_b"), r.B.Caption);
            row++;
            Line(tr.T("report.count.modified"), r.Modified);
            Line(tr.T("report.count.added"), r.Added);
            Line(tr.T("report.count.removed"), r.Removed);
            Line(tr.T("report.count.unchanged"), r.Unchanged);
            row++;
            CostImpact cost = r.Cost;
            if (cost != null && cost.Available)
            {
                Line(tr.T("cost.priced_delta") + " (" + cost.Currency + ")", cost.PricedDelta);
                ws.Cell(row - 1, 2).Style.NumberFormat.Format = "#,##0.00;-#,##0.00";
                Line(tr.T("report.cost.total_a") + " (" + cost.Currency + ")", cost.TotalA);
                ws.Cell(row - 1, 2).Style.NumberFormat.Format = "#,##0.00";
                Line(tr.T("report.cost.total_b") + " (" + cost.Currency + ")", cost.TotalB);
                ws.Cell(row - 1, 2).Style.NumberFormat.Format = "#,##0.00";
                Line(tr.T("report.cost.unpriced"), cost.UnpricedChanged);
                Line(tr.T("report.cost.source"), cost.PriceSource == "installation" ? tr.T("cost.source.installation") : cost.PriceSource);
            }
            else if (cost != null)
            {
                Line(tr.T("cost.title"), Text(cost.Reason, tr));
            }
            row++;
            var notes = new List<string>();
            notes.AddRange(r.Warnings.Select(w => Text(w, tr)));
            if (cost != null)
            {
                notes.AddRange(cost.Notes.Select(w => Text(w, tr)));
                Notice cur = ChangeCosting.CurrencyWarning(cost, ctx.ProjectCurrency);
                if (cur != null) notes.Add(Text(cur, tr));
                if (cost.Available) notes.Add(tr.T("cost.estimate_note"));
            }
            foreach (string n in notes)
            {
                ws.Cell(row, 1).Value = "⚠ " + n;
                ws.Range(row, 1, row, 6).Merge().Style.Alignment.WrapText = true;
                ws.Row(row).Height = 30;
                row++;
            }
            row++;
            ws.Cell(row++, 1).Value = tr.T("report.generated", ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), ctx.ToolVersion ?? "?");
            if (!string.IsNullOrWhiteSpace(ctx.Licensee)) ws.Cell(row++, 1).Value = tr.T("report.licensee", ctx.Licensee);
            if (!string.IsNullOrWhiteSpace(ctx.LicenseNotice))
            {
                ws.Cell(row, 1).Value = ctx.LicenseNotice;
                ws.Cell(row, 1).Style.Font.FontColor = XLColor.Red;
                ws.Cell(row, 1).Style.Font.Bold = true;
            }
            ws.Column(1).Width = 42;
            ws.Column(2).Width = 60;
        }

        private static void Changes(IXLWorksheet ws, ComparisonResult r, Localizer tr)
        {
            Header(ws, 1, tr.T("col.change"), tr.T("col.nature"), tr.T("col.category"), tr.T("col.family"), tr.T("col.type"), tr.T("col.level"),
                tr.T("col.id_a"), tr.T("col.id_b"), tr.T("col.what"), tr.T("col.details"), tr.T("col.cost_delta"), tr.T("col.uniqueid"));
            int row = 2;
            foreach (ElementChange c in r.Changes)
            {
                TrackedElement e = c.Current;
                ws.Cell(row, 1).Value = KindLabel(c.Kind, tr);
                ws.Cell(row, 2).Value = tr.T("nature." + (e?.Kind ?? TrackedKinds.Instance));
                ws.Cell(row, 3).Value = e?.Category;
                ws.Cell(row, 4).Value = e?.Family;
                ws.Cell(row, 5).Value = e?.Type;
                ws.Cell(row, 6).Value = e?.Level;
                if (c.IdBefore.HasValue) ws.Cell(row, 7).Value = c.IdBefore.Value;
                if (c.IdAfter.HasValue) ws.Cell(row, 8).Value = c.IdAfter.Value;
                ws.Cell(row, 9).Value = Aspects(c, tr);
                ws.Cell(row, 10).Value = string.Join(" ; ", c.Details.Take(6).Select(d => d.DisplayName(tr) + " : " + (d.Before ?? "—") + " → " + (d.After ?? "—"))) +
                                         (c.Details.Count > 6 ? " ; …" : string.Empty);
                if (c.CostDelta.HasValue)
                {
                    ws.Cell(row, 11).Value = c.CostDelta.Value;
                    ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00;-#,##0.00";
                    if (c.CostIncomplete) ws.Cell(row, 11).GetComment().AddText(tr.T("report.cost.incomplete"));
                }
                else if (c.CostIncomplete) ws.Cell(row, 11).Value = tr.T("cost.not_priced");
                ws.Cell(row, 12).Value = c.UniqueId;
                ws.Range(row, 1, row, 12).Style.Fill.BackgroundColor = c.Kind == ChangeKind.Added ? AddedColor : c.Kind == ChangeKind.Removed ? RemovedColor : ModifiedColor;
                row++;
            }
            if (row > 2) ws.Range(1, 1, row - 1, 12).SetAutoFilter();
            ws.Columns(1, 9).AdjustToContents(1, Math.Min(row, 400), 8, 45);
            ws.Column(10).Width = 80;
            ws.Column(12).Width = 20;
        }

        private static void Details(IXLWorksheet ws, ComparisonResult r, Localizer tr)
        {
            Header(ws, 1, tr.T("col.change"), tr.T("col.category"), tr.T("col.type"), tr.T("col.id_b"), tr.T("col.property"), tr.T("col.before"), tr.T("col.after"), tr.T("col.uniqueid"));
            int row = 2;
            foreach (ElementChange c in r.Changes.Where(x => x.Kind == ChangeKind.Modified))
            {
                foreach (PropertyChange d in c.Details)
                {
                    ws.Cell(row, 1).Value = Aspects(c, tr);
                    ws.Cell(row, 2).Value = c.Category;
                    ws.Cell(row, 3).Value = c.Current?.Type;
                    if (c.IdAfter.HasValue) ws.Cell(row, 4).Value = c.IdAfter.Value;
                    ws.Cell(row, 5).Value = d.DisplayName(tr);
                    ws.Cell(row, 6).Value = d.Before;
                    ws.Cell(row, 7).Value = d.After;
                    ws.Cell(row, 8).Value = c.UniqueId;
                    row++;
                }
            }
            if (row > 2) ws.Range(1, 1, row - 1, 8).SetAutoFilter();
            ws.Columns(1, 7).AdjustToContents(1, Math.Min(row, 400), 8, 50);
        }

        private static void Cost(IXLWorksheet ws, ComparisonResult r, Localizer tr)
        {
            CostImpact cost = r.Cost;
            if (cost == null || !cost.Available)
            {
                ws.Cell(1, 1).Value = cost == null ? tr.T("report.cost.not_requested") : Text(cost.Reason, tr);
                ws.Column(1).Width = 100;
                return;
            }
            Header(ws, 1, tr.T("col.code"), tr.T("col.lot"), tr.T("col.designation"), tr.T("col.unit"), tr.T("col.qty_a"), tr.T("col.qty_b"),
                tr.T("col.qty_delta"), tr.T("col.unit_price") + " (" + cost.Currency + ")", tr.T("col.amount_a"), tr.T("col.amount_b"), tr.T("col.delta"), tr.T("col.change"));
            int row = 2;
            foreach (CostLine l in cost.Lines.Where(x => x.HasChanged))
            {
                ws.Cell(row, 1).Value = l.Code;
                ws.Cell(row, 2).Value = l.Lot;
                ws.Cell(row, 3).Value = l.Designation;
                ws.Cell(row, 4).Value = l.Unit;
                if (l.QuantityA.HasValue) ws.Cell(row, 5).Value = l.QuantityA.Value;
                if (l.QuantityB.HasValue) ws.Cell(row, 6).Value = l.QuantityB.Value;
                ws.Cell(row, 7).Value = l.QuantityDelta;
                if (l.UnitPrice.HasValue) ws.Cell(row, 8).Value = l.UnitPrice.Value;
                else ws.Cell(row, 8).Value = tr.T("cost.not_priced");
                if (l.IsPriced)
                {
                    ws.Cell(row, 9).Value = l.AmountA ?? 0m;
                    ws.Cell(row, 10).Value = l.AmountB ?? 0m;
                    ws.Cell(row, 11).Value = l.Delta ?? 0m;
                }
                ws.Cell(row, 12).Value = KindLabel(l.Kind.Value, tr);
                ws.Range(row, 5, row, 11).Style.NumberFormat.Format = "#,##0.00;-#,##0.00";
                if (!l.IsPriced) ws.Range(row, 1, row, 12).Style.Font.FontColor = XLColor.FromHtml("#B00020");
                row++;
            }
            ws.Cell(row, 3).Value = tr.T("cost.priced_delta");
            ws.Cell(row, 3).Style.Font.Bold = true;
            ws.Cell(row, 11).Value = cost.PricedDelta;
            ws.Cell(row, 11).Style.Font.Bold = true;
            ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00;-#,##0.00";
            if (row > 2) ws.Range(1, 1, row - 1, 12).SetAutoFilter();
            ws.Columns(1, 12).AdjustToContents(1, Math.Min(row, 400), 8, 60);
        }

        private static void Messages(IXLWorksheet ws, ComparisonResult r, Localizer tr)
        {
            Header(ws, 1, tr.T("col.severity"), tr.T("col.code"), tr.T("col.message"));
            int row = 2;
            foreach (string note in r.A.Notes.Select(n => "A : " + n).Concat(r.B.Notes.Select(n => "B : " + n)))
            {
                ws.Cell(row, 1).Value = "Info";
                ws.Cell(row, 3).Value = note;
                row++;
            }
            foreach (BoqIssue i in r.Cost?.Issues ?? new List<BoqIssue>())
            {
                ws.Cell(row, 1).Value = i.Severity.ToString();
                ws.Cell(row, 2).Value = i.Code;
                ws.Cell(row, 3).Value = i.Message;
                row++;
            }
            ws.Column(1).Width = 12;
            ws.Column(2).Width = 30;
            ws.Column(3).Width = 120;
        }

        /// <summary>CSV des modifications (point-virgule, UTF-8 avec BOM : s'ouvre tel quel dans Excel en francais).</summary>
        public static void WriteCsv(string path, ComparisonResult r, Localizer tr)
        {
            tr = tr ?? Localizer.Empty;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", new[] { "col.change", "col.category", "col.family", "col.type", "col.level", "col.id_a", "col.id_b", "col.what", "col.property", "col.before", "col.after", "col.cost_delta", "col.uniqueid" }.Select(k => Csv(tr.T(k)))));
            foreach (ElementChange c in r.Changes)
            {
                IEnumerable<PropertyChange> rows = c.Details.Count > 0 ? c.Details : new List<PropertyChange> { null };
                foreach (PropertyChange d in rows)
                {
                    sb.AppendLine(string.Join(";", new[]
                    {
                        KindLabel(c.Kind, tr), c.Category, c.Current?.Family, c.Current?.Type, c.Current?.Level,
                        c.IdBefore?.ToString(CultureInfo.InvariantCulture), c.IdAfter?.ToString(CultureInfo.InvariantCulture), Aspects(c, tr),
                        d?.DisplayName(tr), d?.Before, d?.After, c.CostDelta?.ToString("0.00", CultureInfo.InvariantCulture), c.UniqueId
                    }.Select(Csv)));
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Csv(string s)
        {
            s = s ?? string.Empty;
            return s.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
