using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using DanCI.BimDoctor.Core;
using DanCI.Studio.Common;

namespace DanCI.BimDoctor.Export
{
    /// <summary>Rapport de diagnostic : classeur Excel (5 feuilles) et CSV des controles.</summary>
    public static class HealthWorkbook
    {
        private static readonly XLColor Head = XLColor.FromHtml("#0B2545");
        private static readonly XLColor OkColor = XLColor.FromHtml("#E3F6E8");
        private static readonly XLColor WarnColor = XLColor.FromHtml("#FFF4D6");
        private static readonly XLColor FailColor = XLColor.FromHtml("#FDE4E4");
        private static readonly XLColor GreyColor = XLColor.FromHtml("#EEEEEE");

        public static void WriteExcel(string path, HealthReport r, ModelFacts facts, HealthHistory history, ReportContext ctx)
        {
            if (r == null) throw new ArgumentNullException(nameof(r));
            ctx = ctx ?? new ReportContext();
            Localizer tr = ctx.Tr ?? Localizer.Empty;
            using (var wb = new XLWorkbook())
            {
                Summary(wb.AddWorksheet(Sheet(tr, "bd.sheet.summary")), r, history, ctx);
                Checks(wb.AddWorksheet(Sheet(tr, "bd.sheet.checks")), r, history, tr);
                Elements(wb.AddWorksheet(Sheet(tr, "bd.sheet.elements")), r, tr);
                Warnings(wb.AddWorksheet(Sheet(tr, "bd.sheet.warnings")), facts, tr);
                History(wb.AddWorksheet(Sheet(tr, "bd.sheet.history")), history, tr);
                wb.Properties.Author = "DanCI Studio — BIM Doctor";
                wb.Properties.Title = tr.T("bd.report.title");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                wb.SaveAs(path);
            }
        }

        public static XLColor StatusColor(HealthStatus s) =>
            s == HealthStatus.Ok ? OkColor : s == HealthStatus.Warning ? WarnColor : s == HealthStatus.Failed ? FailColor : GreyColor;

        private static string Sheet(Localizer tr, string key)
        {
            string s = tr.T(key);
            foreach (char c in new[] { ':', '\\', '/', '?', '*', '[', ']' }) s = s.Replace(c, ' ');
            return s.Length > 31 ? s.Substring(0, 31) : s;
        }

        private static void Header(IXLWorksheet ws, Localizer tr, params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                IXLCell c = ws.Cell(1, i + 1);
                c.Value = tr.T(keys[i]);
                c.Style.Font.Bold = true;
                c.Style.Font.FontColor = XLColor.White;
                c.Style.Fill.BackgroundColor = Head;
            }
            ws.SheetView.FreezeRows(1);
        }

        private static void Summary(IXLWorksheet ws, HealthReport r, HealthHistory history, ReportContext ctx)
        {
            Localizer tr = ctx.Tr;
            int row = 1;
            ws.Cell(row, 1).Value = tr.T("bd.report.title");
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
            Line(tr.T("bd.report.model"), r.ModelName);
            if (!string.IsNullOrWhiteSpace(ctx.CountryName)) Line(tr.T("report.country"), ctx.CountryName);
            Line(tr.T("bd.report.date"), r.Date.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture));
            Line(tr.T("bd.report.elements"), r.ElementCount);
            Line(tr.T("bd.report.score"), r.Score.HasValue ? (object)r.Score.Value : "—");
            Line(tr.T("bd.report.verdict"), HealthText.Verdict(r, tr));
            HistoryEntry before = history?.Before(r.Date);
            if (before != null)
                Line(tr.T("bd.report.previous"), tr.T("bd.report.previous_value", before.Date.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                     before.Score.HasValue ? before.Score.Value.ToString(CultureInfo.InvariantCulture) : "—"));
            row++;
            Line(tr.T("bd.status.failed"), r.Count(HealthStatus.Failed));
            Line(tr.T("bd.status.warning"), r.Count(HealthStatus.Warning));
            Line(tr.T("bd.status.ok"), r.Count(HealthStatus.Ok));
            Line(tr.T("bd.status.notavailable") + " / " + tr.T("bd.status.notconfigured"), r.Count(HealthStatus.NotAvailable) + r.Count(HealthStatus.NotConfigured));
            row++;
            foreach (string n in new[] { tr.T("bd.thresholds_note") }.Concat(r.Notes))
            {
                ws.Cell(row, 1).Value = "ⓘ " + n;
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

        private static void Checks(IXLWorksheet ws, HealthReport r, HealthHistory history, Localizer tr)
        {
            Header(ws, tr, "bd.col.theme", "bd.col.check", "bd.col.status", "bd.col.measure", "bd.col.value", "bd.col.trend", "bd.col.thresholds",
                   "bd.col.why", "bd.col.fix", "bd.col.details");
            HistoryEntry before = history?.Before(r.Date);
            int row = 2;
            foreach (HealthCheck c in r.Checks)
            {
                double? prev = null;
                if (before != null && before.Values.TryGetValue(c.Id, out double? p)) prev = p;
                ws.Cell(row, 1).Value = HealthText.Theme(c.Theme, tr);
                ws.Cell(row, 2).Value = HealthText.Title(c.Id, tr);
                ws.Cell(row, 3).Value = HealthText.Status(c.Status, tr);
                ws.Cell(row, 3).Style.Fill.BackgroundColor = StatusColor(c.Status);
                ws.Cell(row, 4).Value = HealthText.Render(c.Measure, tr);
                if (c.Value.HasValue) ws.Cell(row, 5).Value = c.Value.Value;
                ws.Cell(row, 6).Value = HealthText.Trend(prev, c.Value, tr);
                ws.Cell(row, 7).Value = HealthText.Thresholds(c.Threshold, tr);
                ws.Cell(row, 8).Value = HealthText.Why(c.Id, tr);
                ws.Cell(row, 9).Value = HealthText.Fix(c.Id, tr);
                ws.Cell(row, 10).Value = string.Join(Environment.NewLine, c.Details.Take(20).Select(d => HealthText.Render(d, tr)));
                row++;
            }
            ws.Columns(1, 7).AdjustToContents(1, Math.Min(row, 200), 8, 50);
            foreach (int col in new[] { 8, 9, 10 })
            {
                ws.Column(col).Width = 60;
                ws.Column(col).Style.Alignment.WrapText = true;
            }
            ws.Column(4).Style.Alignment.WrapText = true;
            ws.Column(4).Width = 50;
        }

        private static void Elements(IXLWorksheet ws, HealthReport r, Localizer tr)
        {
            Header(ws, tr, "bd.col.check", "bd.col.id", "bd.col.element", "bd.col.uniqueid");
            int row = 2;
            foreach (HealthCheck c in r.Checks)
                foreach (ElementFact e in c.Elements)
                {
                    ws.Cell(row, 1).Value = HealthText.Title(c.Id, tr);
                    ws.Cell(row, 2).Value = e.Id;
                    ws.Cell(row, 3).Value = e.Label;
                    ws.Cell(row, 4).Value = e.UniqueId;
                    row++;
                    if (row > 100000) return;
                }
            ws.Columns(1, 4).AdjustToContents(1, Math.Min(row, 300), 8, 70);
        }

        private static void Warnings(IXLWorksheet ws, ModelFacts facts, Localizer tr)
        {
            Header(ws, tr, "bd.col.warning", "bd.col.severity", "bd.col.count", "bd.col.ids");
            int row = 2;
            if (facts == null) return;
            foreach (var g in facts.Warnings.GroupBy(w => w.Description ?? "?").OrderByDescending(g => g.Count()))
            {
                ws.Cell(row, 1).Value = g.Key;
                ws.Cell(row, 2).Value = tr.T(g.Any(w => w.IsError) ? "bd.severity.error" : "bd.severity.warning");
                ws.Cell(row, 3).Value = g.Count();
                ws.Cell(row, 4).Value = string.Join(", ", g.SelectMany(w => w.Elements).Select(e => e.Id).Distinct().Take(200));
                row++;
            }
            ws.Column(1).Width = 80;
            ws.Column(1).Style.Alignment.WrapText = true;
            ws.Column(2).Width = 16;
            ws.Column(3).Width = 10;
            ws.Column(4).Width = 60;
        }

        private static void History(IXLWorksheet ws, HealthHistory history, Localizer tr)
        {
            var entries = history?.Entries ?? new List<HistoryEntry>();
            var ids = HealthChecks.All.Select(x => x.Id).ToList();
            ws.Cell(1, 1).Value = tr.T("bd.report.date");
            ws.Cell(1, 2).Value = tr.T("bd.report.score");
            ws.Cell(1, 3).Value = tr.T("bd.report.elements");
            for (int i = 0; i < ids.Count; i++) ws.Cell(1, 4 + i).Value = HealthText.Title(ids[i], tr);
            IXLRange head = ws.Range(1, 1, 1, 3 + ids.Count);
            head.Style.Font.Bold = true;
            head.Style.Font.FontColor = XLColor.White;
            head.Style.Fill.BackgroundColor = Head;
            ws.SheetView.FreezeRows(1);
            int row = 2;
            foreach (HistoryEntry e in entries.OrderBy(e => e.Date))
            {
                ws.Cell(row, 1).Value = e.Date.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
                if (e.Score.HasValue) ws.Cell(row, 2).Value = e.Score.Value;
                ws.Cell(row, 3).Value = e.ElementCount;
                for (int i = 0; i < ids.Count; i++)
                {
                    if (e.Values.TryGetValue(ids[i], out double? v) && v.HasValue) ws.Cell(row, 4 + i).Value = v.Value;
                    if (e.Statuses.TryGetValue(ids[i], out HealthStatus s)) ws.Cell(row, 4 + i).Style.Fill.BackgroundColor = StatusColor(s);
                }
                row++;
            }
            ws.Column(1).Width = 18;
        }

        public static void WriteCsv(string path, HealthReport r, Localizer tr)
        {
            tr = tr ?? Localizer.Empty;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", new[] { "bd.col.theme", "bd.col.check", "bd.col.status", "bd.col.measure", "bd.col.value", "bd.col.thresholds", "bd.col.elements" }
                .Select(k => Csv(tr.T(k)))));
            foreach (HealthCheck c in r.Checks)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    HealthText.Theme(c.Theme, tr), HealthText.Title(c.Id, tr), HealthText.Status(c.Status, tr), HealthText.Render(c.Measure, tr),
                    c.Value?.ToString("0.##", CultureInfo.InvariantCulture), HealthText.Thresholds(c.Threshold, tr),
                    c.Elements.Count.ToString(CultureInfo.InvariantCulture)
                }.Select(Csv)));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Csv(string s)
        {
            s = s ?? string.Empty;
            if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s;
            return s.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
