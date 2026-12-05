using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ClosedXML.Excel;
using DanCI.Planning.Core;
using DanCI.Studio.Common;

namespace DanCI.Planning.Export
{
    /// <summary>Rapport 4D : classeur Excel (5 feuilles) et CSV « element -&gt; taches ».</summary>
    public static class PlanningWorkbook
    {
        private static readonly XLColor Head = XLColor.FromHtml("#0B2545");

        public static XLColor StateColor(FourDState s) =>
            s == FourDState.Done ? XLColor.FromHtml("#DDEFE3") : s == FourDState.InProgress ? XLColor.FromHtml("#FFE8C7")
            : s == FourDState.Late ? XLColor.FromHtml("#FDE4E4") : s == FourDState.NotStarted ? XLColor.FromHtml("#EEF3FA") : XLColor.FromHtml("#EEEEEE");

        public static string StateLabel(FourDState s, Localizer tr) => tr.T("plan.state." + s.ToString().ToLowerInvariant());

        public static void WriteExcel(string path, PlanSchedule schedule, LinkResult links, DateTime date, FourDMode mode, IReadOnlyList<LocalText> notes, ReportContext ctx)
        {
            if (schedule == null) throw new ArgumentNullException(nameof(schedule));
            ctx = ctx ?? new ReportContext();
            Localizer tr = ctx.Tr ?? Localizer.Empty;
            links = links ?? new LinkResult();
            var states = schedule.Activities.ToDictionary(a => a.Code, a => FourDEngine.StateOf(a, date, mode, schedule.StatusDate), StringComparer.OrdinalIgnoreCase);
            var elementStates = FourDEngine.ElementStates(schedule, links, date, mode);
            using (var wb = new XLWorkbook())
            {
                Summary(wb.AddWorksheet(Sheet(tr, "plan.sheet.summary")), schedule, links, date, mode, elementStates, notes, ctx);
                Tasks(wb.AddWorksheet(Sheet(tr, "plan.sheet.tasks")), schedule, links, states, tr);
                Elements(wb.AddWorksheet(Sheet(tr, "plan.sheet.links")), links, elementStates, tr);
                Unlinked(wb.AddWorksheet(Sheet(tr, "plan.sheet.unlinked")), links, tr);
                Checks(wb.AddWorksheet(Sheet(tr, "plan.sheet.checks")), links, notes, tr);
                wb.Properties.Author = "DanCI Studio — BIM Planning";
                wb.Properties.Title = tr.T("plan.report.title");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                wb.SaveAs(path);
            }
        }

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

        private static string D(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : string.Empty;

        private static void Summary(IXLWorksheet ws, PlanSchedule s, LinkResult links, DateTime date, FourDMode mode, Dictionary<string, FourDState> states,
                                    IReadOnlyList<LocalText> notes, ReportContext ctx)
        {
            Localizer tr = ctx.Tr;
            int row = 1;
            ws.Cell(row, 1).Value = tr.T("plan.report.title");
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
            if (!string.IsNullOrWhiteSpace(ctx.CountryName)) Line(tr.T("report.country"), ctx.CountryName);
            Line(tr.T("plan.report.source"), (s.SourceFile ?? "?") + " (" + tr.T("plan.format." + s.Format.ToString().ToLowerInvariant()) + ")");
            if (!string.IsNullOrWhiteSpace(s.ProjectName)) Line(tr.T("plan.report.project"), s.ProjectName);
            Line(tr.T("plan.report.period"), D(s.FirstDate) + " → " + D(s.LastDate));
            Line(tr.T("plan.report.status_date"), s.StatusDate.HasValue ? D(s.StatusDate) : tr.T("plan.report.none"));
            Line(tr.T("plan.report.tasks"), s.Activities.Count);
            Line(tr.T("plan.report.date"), D(date) + " — " + tr.T(mode == FourDMode.Planned ? "plan.mode.planned" : "plan.mode.actual"));
            row++;
            Line(tr.T("plan.report.elements"), links.ElementCount);
            Line(tr.T("plan.report.linked"), links.LinkedCount + " (" + links.LinkedPercent.ToString("0.#", tr.Culture) + " %)");
            foreach (FourDState st in new[] { FourDState.Done, FourDState.InProgress, FourDState.Late, FourDState.NotStarted, FourDState.Unknown })
                Line(StateLabel(st, tr), states.Values.Count(v => v == st));
            row++;
            foreach (LocalText n in notes ?? new List<LocalText>())
            {
                ws.Cell(row, 1).Value = "⚠ " + n.Render(tr);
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
            ws.Column(1).Width = 40;
            ws.Column(2).Width = 60;
        }

        private static void Tasks(IXLWorksheet ws, PlanSchedule s, LinkResult links, Dictionary<string, FourDState> states, Localizer tr)
        {
            Header(ws, tr, "plan.col.code", "plan.col.name", "plan.col.wbs", "plan.col.start", "plan.col.finish", "plan.col.actual_start", "plan.col.actual_finish",
                   "plan.col.percent", "plan.col.elements", "plan.col.state");
            int row = 2;
            foreach (PlanActivity a in s.Activities)
            {
                ws.Cell(row, 1).Value = a.Code;
                ws.Cell(row, 2).Value = a.Name;
                ws.Cell(row, 3).Value = a.Wbs;
                ws.Cell(row, 4).Value = D(a.Start);
                ws.Cell(row, 5).Value = D(a.Finish);
                ws.Cell(row, 6).Value = D(a.ActualStart);
                ws.Cell(row, 7).Value = D(a.ActualFinish);
                if (a.PercentComplete.HasValue) ws.Cell(row, 8).Value = a.PercentComplete.Value;
                ws.Cell(row, 9).Value = links.ElementsByTask.TryGetValue(a.Code, out var list) ? list.Count : 0;
                FourDState st = states.TryGetValue(a.Code, out FourDState x) ? x : FourDState.Unknown;
                ws.Cell(row, 10).Value = StateLabel(st, tr);
                ws.Cell(row, 10).Style.Fill.BackgroundColor = StateColor(st);
                row++;
            }
            ws.Columns(1, 10).AdjustToContents(1, Math.Min(row, 500), 8, 60);
        }

        private static void Elements(IXLWorksheet ws, LinkResult links, Dictionary<string, FourDState> states, Localizer tr)
        {
            Header(ws, tr, "plan.col.id", "plan.col.element", "plan.col.category", "plan.col.level", "plan.col.tasks", "plan.col.state", "plan.col.uniqueid");
            int row = 2;
            var all = links.ElementsByTask.Values.SelectMany(x => x).GroupBy(e => e.UniqueId).Select(g => g.First()).OrderBy(e => e.Level).ThenBy(e => e.CategoryName);
            foreach (ModelElementInfo e in all)
            {
                ws.Cell(row, 1).Value = e.Id;
                ws.Cell(row, 2).Value = e.Label;
                ws.Cell(row, 3).Value = e.CategoryName;
                ws.Cell(row, 4).Value = e.Level;
                ws.Cell(row, 5).Value = string.Join(", ", links.TasksByElement.TryGetValue(e.UniqueId, out var codes) ? codes : new List<string>());
                FourDState st = states.TryGetValue(e.UniqueId, out FourDState x) ? x : FourDState.Unknown;
                ws.Cell(row, 6).Value = StateLabel(st, tr);
                ws.Cell(row, 6).Style.Fill.BackgroundColor = StateColor(st);
                ws.Cell(row, 7).Value = e.UniqueId;
                if (++row > 200000) break;
            }
            ws.Columns(1, 7).AdjustToContents(1, Math.Min(row, 500), 8, 60);
        }

        private static void Unlinked(IXLWorksheet ws, LinkResult links, Localizer tr)
        {
            Header(ws, tr, "plan.col.category", "plan.col.level", "plan.col.count");
            int row = 2;
            foreach (var g in links.Unlinked.GroupBy(e => (e.CategoryName ?? e.Category ?? "?", e.Level ?? "—")).OrderByDescending(g => g.Count()))
            {
                ws.Cell(row, 1).Value = g.Key.Item1;
                ws.Cell(row, 2).Value = g.Key.Item2;
                ws.Cell(row, 3).Value = g.Count();
                row++;
            }
            ws.Columns(1, 3).AdjustToContents(1, Math.Min(row, 500), 8, 60);
        }

        private static void Checks(IXLWorksheet ws, LinkResult links, IReadOnlyList<LocalText> notes, Localizer tr)
        {
            Header(ws, tr, "plan.col.check", "plan.col.count", "plan.col.details");
            int row = 2;
            void Line(string key, int count, string details)
            {
                ws.Cell(row, 1).Value = tr.T(key);
                ws.Cell(row, 2).Value = count;
                ws.Cell(row, 3).Value = details;
                row++;
            }
            Line("plan.check.unlinked", links.Unlinked.Count, null);
            Line("plan.check.multi", links.MultiLinked.Count, string.Join(", ", links.MultiLinked.Take(50).Select(e => e.Id)));
            Line("plan.check.empty_tasks", links.TasksWithoutElements.Count, string.Join(", ", links.TasksWithoutElements.Take(50).Select(a => a.Code)));
            Line("plan.check.orphans", links.OrphanRules.Count, string.Join(", ", links.OrphanRules.Select(r => r.TaskCode).Distinct().Take(50)));
            Line("plan.check.missing_manual", links.MissingManualElements, null);
            foreach (LocalText n in notes ?? new List<LocalText>())
            {
                ws.Cell(row, 1).Value = n.Render(tr);
                row++;
            }
            ws.Column(1).Width = 60;
            ws.Column(3).Width = 80;
            ws.Column(1).Style.Alignment.WrapText = true;
        }

        /// <summary>CSV « element -&gt; taches » : a reimporter dans un autre outil (ou a relire dans Excel).</summary>
        public static void WriteCsv(string path, LinkResult links, Localizer tr)
        {
            tr = tr ?? Localizer.Empty;
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(";", new[] { "plan.col.id", "plan.col.uniqueid", "plan.col.category", "plan.col.level", "plan.col.element", "plan.col.tasks" }.Select(k => Csv(tr.T(k)))));
            foreach (var kv in links.TasksByElement)
            {
                ModelElementInfo e = links.ElementsByTask[kv.Value[0]].First(x => x.UniqueId == kv.Key);
                sb.AppendLine(string.Join(";", new[] { e.Id.ToString(CultureInfo.InvariantCulture), e.UniqueId, e.CategoryName, e.Level, e.Label, string.Join(" ", kv.Value) }.Select(Csv)));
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
