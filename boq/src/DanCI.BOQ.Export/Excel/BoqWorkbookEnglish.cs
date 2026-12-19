using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Localization;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Bordereau des quantites en anglais (fichier separe, 0.238.0) : Bill of Quantities, Grand Summary,
    /// Schedule of Rates. Memes quantites, PU et montants que le devis francais ; seuls les textes changent.
    /// </summary>
    public static class BoqWorkbookEnglish
    {
        private static readonly XLColor Navy = XLColor.FromHtml("#13294B");
        private static readonly XLColor Pale = XLColor.FromHtml("#E8EFF8");
        private static readonly XLColor Band = XLColor.FromHtml("#DCE5F2");
        private static readonly XLColor Orange = XLColor.FromHtml("#FFE2B8");
        private const string Money = "#,##0.00";

        public const string BillSheet = "Bill of Quantities";
        public const string SummarySheet = "Grand Summary";
        public const string RatesSheet = "Schedule of Rates";
        public const string MissingSheet = "To translate";

        public static void Write(ExportContext ctx, EnglishBoq en, string path)
        {
            using (var wb = new XLWorkbook())
            {
                Build(wb, ctx, en);
                wb.SaveAs(path);
            }
        }

        public static void Build(XLWorkbook wb, ExportContext ctx, EnglishBoq en)
        {
            var summary = wb.AddWorksheet(SummarySheet);
            var bills = wb.AddWorksheet(BillSheet);
            List<string> billTotals = Bills(bills, ctx, en);
            Summary(summary, ctx, en, billTotals);
            Rates(wb.AddWorksheet(RatesSheet), ctx, en);
            if (en.Untranslated.Count > 0) Missing(wb.AddWorksheet(MissingSheet), en);
            summary.SetTabActive();
            wb.Properties.Title = "Bill of Quantities — " + ctx.ProjectTitle;
            wb.Properties.Author = "DanCI";
        }

        private static string Q(int decimals) => decimals <= 0 ? "#,##0" : "#,##0." + new string('0', decimals);

        private static int Heading(IXLWorksheet ws, ExportContext ctx, EnglishBoq en, string title)
        {
            ws.Range("A1:F1").Merge().Value = title;
            ws.Cell("A1").Style.Font.SetFontName("Segoe UI Light").Font.SetFontSize(18).Font.SetFontColor(Navy);
            ws.Row(1).Height = 30;
            ws.Range("A2:F2").Merge().Value = ctx.ProjectTitle + (string.IsNullOrWhiteSpace(ctx.Project?.Number) ? string.Empty : " — No. " + ctx.Project.Number);
            ws.Cell("A2").Style.Font.SetBold();
            ws.Range("A3:F3").Merge().Value =
                "Employer: " + (string.IsNullOrWhiteSpace(ctx.Project?.Client) ? "—" : ctx.Project.Client) +
                (string.IsNullOrWhiteSpace(ctx.Project?.Location) ? string.Empty : "   |   Location: " + ctx.Project.Location) +
                "   |   Currency: " + en.Currency +
                "   |   Revision: " + (string.IsNullOrWhiteSpace(ctx.Project?.Revision) ? "—" : ctx.Project.Revision) +
                "   |   Date: " + ctx.GeneratedAt.ToString("dd MMM yyyy", English.Culture);
            ws.Cell("A3").Style.Font.SetFontColor(XLColor.FromHtml("#56657A"));
            int r = 4;
            if (!en.IsComplete)
            {
                ws.Range(r, 1, r, 6).Merge().Value = en.UnpricedItems > 0
                    ? "WARNING: " + en.UnpricedItems + " item(s) without a rate — totals are LOWER BOUNDS of the real cost."
                    : "WARNING: incomplete estimate (see the audit of the French workbook) — totals are LOWER BOUNDS of the real cost.";
                ws.Range(r, 1, r, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#C0392B"));
                r++;
            }
            return r + 1;
        }

        private static void HeaderRow(IXLWorksheet ws, int r, params string[] titles)
        {
            for (int c = 0; c < titles.Length; c++) ws.Cell(r, c + 1).Value = titles[c];
            ws.Range(r, 1, r, titles.Length).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(Navy)
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center).Alignment.SetVertical(XLAlignmentVerticalValues.Center).Alignment.SetWrapText();
            ws.Row(r).Height = 26;
        }

        private static void Columns(IXLWorksheet ws)
        {
            ws.Column(1).Width = 11; ws.Column(2).Width = 62; ws.Column(3).Width = 7;
            ws.Column(4).Width = 13; ws.Column(5).Width = 14; ws.Column(6).Width = 17;
        }

        private static List<string> Bills(IXLWorksheet ws, ExportContext ctx, EnglishBoq en)
        {
            Columns(ws);
            string cur = en.Currency.ToString();
            int header = Heading(ws, ctx, en, "BILL OF QUANTITIES");
            HeaderRow(ws, header, "Item", "Description", "Unit", "Quantity", "Rate (" + cur + ")", "Amount (" + cur + ")");
            int r = header + 1;
            var totals = new List<string>();
            foreach (EnglishBoqBill bill in en.Bills)
            {
                ws.Cell(r, 1).Value = "BILL No. " + bill.Number;
                ws.Cell(r, 2).Value = bill.Title.ToUpperInvariant();
                ws.Range(r, 1, r, 6).Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(Navy);
                r++;
                var sectionTotals = new List<string>();
                foreach (EnglishBoqSection s in bill.Sections)
                {
                    if (s.Title != null)
                    {
                        ws.Cell(r, 2).Value = s.Title;
                        ws.Range(r, 1, r, 6).Style.Font.SetBold().Font.SetFontColor(Navy).Fill.SetBackgroundColor(Pale);
                        if (s.LotCode != null) ws.Cell(r, 1).Style.Fill.SetBackgroundColor(XLColor.FromHtml(DanCI.BOQ.Core.Dashboard.Palette.ForLot(s.LotCode)));
                        r++;
                    }
                    int first = r;
                    string group = null;
                    foreach (EnglishBoqItem it in s.Items)
                    {
                        if (it.Group != group)
                        {
                            group = it.Group;
                            if (!string.IsNullOrEmpty(group))
                            {
                                ws.Cell(r, 2).Value = group;
                                ws.Cell(r, 2).Style.Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#3D5A80"));
                                r++;
                            }
                        }
                        ItemRow(ws, r, it, en.AmountDecimals);
                        r++;
                    }
                    if (s.Title != null)
                    {
                        ws.Cell(r, 2).Value = "Sub-total " + s.Title;
                        ws.Cell(r, 6).FormulaA1 = r > first ? "SUM(F" + first + ":F" + (r - 1) + ")" : "0";
                        ws.Cell(r, 6).Style.NumberFormat.Format = Money;
                        ws.Range(r, 2, r, 6).Style.Font.SetBold().Font.SetItalic();
                        ws.Cell(r, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                        sectionTotals.Add("F" + r);
                        r++;
                    }
                    else if (r > first)
                    {
                        sectionTotals.Add("SUM(F" + first + ":F" + (r - 1) + ")"); // postes du lot, sans sous-total
                    }
                }
                ws.Cell(r, 2).Value = "TOTAL BILL No. " + bill.Number + " CARRIED TO GRAND SUMMARY" + (bill.IsComplete ? string.Empty : " (incomplete)");
                ws.Cell(r, 6).FormulaA1 = sectionTotals.Count == 0 ? "0" : string.Join("+", sectionTotals);
                ws.Cell(r, 6).Style.NumberFormat.Format = Money;
                ws.Range(r, 1, r, 6).Style.Font.SetBold().Fill.SetBackgroundColor(Band).Border.SetTopBorder(XLBorderStyleValues.Thin);
                ws.Cell(r, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
                totals.Add("'" + BillSheet + "'!F" + r);
                r += 2;
            }
            ws.Range(r, 1, r, 6).Merge().Value = "(E): quantity estimated in whole or in part (ratio, assumption). Quantities, rates and amounts are those of the French estimate; only the texts are translated.";
            ws.Range(r, 1, r, 6).Style.Alignment.SetWrapText().Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#56657A"));
            ws.Row(r).Height = 30;
            ws.SheetView.FreezeRows(header);
            Print(ws, ctx, header, r);
            return totals;
        }

        private static void ItemRow(IXLWorksheet ws, int r, EnglishBoqItem it, int amountDecimals)
        {
            ws.Cell(r, 1).Value = it.Ref;
            ws.Cell(r, 2).Value = it.Description + (it.Estimated ? " (E)" : string.Empty);
            ws.Cell(r, 2).Style.Alignment.SetWrapText();
            ws.Cell(r, 3).Value = it.UnitText;
            ws.Cell(r, 3).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            ws.Cell(r, 4).Value = it.Quantity;
            ws.Cell(r, 4).Style.NumberFormat.Format = Q(it.QuantityDecimals);
            if (it.Rate.HasValue) ws.Cell(r, 5).Value = it.Rate.Value;
            else ws.Cell(r, 5).Style.Fill.SetBackgroundColor(Orange);
            ws.Cell(r, 5).Style.NumberFormat.Format = Money;
            if (it.AmountIsProduct) ws.Cell(r, 6).FormulaA1 = "IF(E" + r + "=\"\",\"\",ROUND(D" + r + "*E" + r + "," + amountDecimals + "))";
            else if (it.Amount.HasValue) ws.Cell(r, 6).Value = it.Amount.Value; // part d'un article reparti sur plusieurs niveaux
            ws.Cell(r, 6).Style.NumberFormat.Format = Money;
        }

        private static void Summary(IXLWorksheet ws, ExportContext ctx, EnglishBoq en, List<string> billTotals)
        {
            Columns(ws);
            string cur = en.Currency.ToString();
            int header = Heading(ws, ctx, en, "GRAND SUMMARY");
            HeaderRow(ws, header, "Bill", "Description", "", "", "%", "Amount (" + cur + ")");
            int r = header + 1, first = r;
            for (int i = 0; i < en.Bills.Count; i++)
            {
                ws.Cell(r, 1).Value = "No. " + en.Bills[i].Number;
                ws.Cell(r, 2).Value = en.Bills[i].Title;
                ws.Cell(r, 6).FormulaA1 = billTotals[i];
                ws.Cell(r, 6).Style.NumberFormat.Format = Money;
                r++;
            }
            string works = "F" + r;
            ws.Cell(r, 2).Value = "TOTAL OF WORKS (excluding VAT)";
            ws.Cell(r, 6).FormulaA1 = r > first ? "SUM(F" + first + ":F" + (r - 1) + ")" : "0";
            Total(ws, r);
            r++;
            var adj = new List<string>();
            foreach (EnglishBoqAdjustment a in en.Adjustments)
            {
                ws.Cell(r, 2).Value = a.Description;
                ws.Cell(r, 5).Value = a.Percent;
                ws.Cell(r, 5).Style.NumberFormat.Format = "0.00\" %\"";
                string basis = !a.OnCumulative || adj.Count == 0 ? works : "(" + works + "+" + string.Join("+", adj) + ")";
                ws.Cell(r, 6).FormulaA1 = "ROUND(" + basis + "*E" + r + "/100," + en.AmountDecimals + ")";
                ws.Cell(r, 6).Style.NumberFormat.Format = Money;
                adj.Add("F" + r);
                r++;
            }
            string excl = "F" + r;
            ws.Cell(r, 2).Value = "TOTAL EXCLUDING VAT";
            ws.Cell(r, 6).FormulaA1 = adj.Count == 0 ? works : works + "+" + string.Join("+", adj);
            Total(ws, r);
            r++;
            ws.Cell(r, 2).Value = "VAT";
            ws.Cell(r, 5).Value = en.VatPercent;
            ws.Cell(r, 5).Style.NumberFormat.Format = "0.00\" %\"";
            ws.Cell(r, 6).FormulaA1 = "ROUND(" + excl + "*E" + r + "/100," + en.AmountDecimals + ")";
            ws.Cell(r, 6).Style.NumberFormat.Format = Money;
            string vat = "F" + r;
            r++;
            ws.Cell(r, 2).Value = "TOTAL INCLUDING VAT (" + cur + ")";
            ws.Cell(r, 6).FormulaA1 = excl + "+" + vat;
            Total(ws, r);
            ws.Range(r, 2, r, 6).Style.Font.SetFontSize(12).Font.SetFontColor(Navy);
            r++;
            if (en.SecondaryCurrency.HasValue && en.TotalIncludingVatSecondary.HasValue)
            {
                ws.Cell(r, 2).Value = "i.e. TOTAL INCLUDING VAT in " + en.SecondaryCurrency + " (at the exchange rate of the French estimate)";
                ws.Cell(r, 6).Value = en.TotalIncludingVatSecondary.Value;
                ws.Cell(r, 6).Style.NumberFormat.Format = Money;
                r++;
            }
            r++;
            ws.Range(r, 1, r, 6).Merge().Value = en.AmountInWords + (en.IsComplete ? string.Empty : " (INCOMPLETE amount: items without a rate)");
            ws.Range(r, 1, r, 6).Style.Alignment.SetWrapText().Font.SetBold().Font.SetFontColor(Navy);
            ws.Row(r).Height = 32;
            r++;
            ws.Range(r, 1, r, 6).Merge().Value = "The amount in words is the amount calculated by DanCI at export; it is not recalculated if a rate is changed in this workbook.";
            ws.Range(r, 1, r, 6).Style.Alignment.SetWrapText().Font.SetItalic().Font.SetFontColor(XLColor.FromHtml("#56657A"));
            Print(ws, ctx, header, r);
        }

        private static void Total(IXLWorksheet ws, int r)
        {
            ws.Cell(r, 6).Style.NumberFormat.Format = Money;
            ws.Range(r, 2, r, 6).Style.Font.SetBold().Border.SetTopBorder(XLBorderStyleValues.Thin);
            ws.Cell(r, 2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);
        }

        private static void Rates(IXLWorksheet ws, ExportContext ctx, EnglishBoq en)
        {
            Columns(ws);
            string cur = en.Currency.ToString();
            int header = Heading(ws, ctx, en, "SCHEDULE OF RATES");
            HeaderRow(ws, header, "Item", "Description", "Unit", "Total quantity", "Rate (" + cur + ")", "Amount (" + cur + ")");
            int r = header + 1;
            foreach (EnglishBoqItem it in en.Rates)
            {
                ItemRow(ws, r, it, en.AmountDecimals);
                r++;
            }
            ws.SheetView.FreezeRows(header);
            Print(ws, ctx, header, r - 1);
        }

        private static void Missing(IXLWorksheet ws, EnglishBoq en)
        {
            ws.Column(1).Width = 70; ws.Column(2).Width = 70;
            ws.Cell(1, 1).Value = "Texts kept in French (not in the glossary)";
            ws.Cell(1, 1).Style.Font.SetFontSize(14).Font.SetFontColor(Navy);
            ws.Range(2, 1, 2, 2).Merge().Value =
                "Mostly names coming from the Revit model (types, materials). To translate them, use the « Glossaire anglais… » button in DanCI: " +
                "it opens your glossary file with these texts ready to be filled in, then export again.";
            ws.Range(2, 1, 2, 2).Style.Alignment.SetWrapText();
            ws.Row(2).Height = 32;
            HeaderRow(ws, 4, "French", "English (to fill in the glossary)");
            int r = 5;
            foreach (string m in en.Untranslated) ws.Cell(r++, 1).Value = m;
        }

        private static void Print(IXLWorksheet ws, ExportContext ctx, int header, int lastRow)
        {
            ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
            ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
            ws.PageSetup.FitToPages(1, 0);
            ws.PageSetup.Margins.SetLeft(0.5).SetRight(0.5).SetTop(0.6).SetBottom(0.6);
            ws.PageSetup.SetRowsToRepeatAtTop(header, header);
            ws.PageSetup.PrintAreas.Clear();
            ws.PageSetup.PrintAreas.Add("A1:F" + System.Math.Max(lastRow, header));
            ws.PageSetup.Header.Left.AddText(ctx.Company.DisplayShort + " — " + ctx.ProjectTitle);
            ws.PageSetup.Header.Right.AddText("Revision " + (string.IsNullOrWhiteSpace(ctx.Project?.Revision) ? "—" : ctx.Project.Revision));
            ws.PageSetup.Footer.Left.AddText(ws.Name);
            if (!string.IsNullOrEmpty(ctx.LicenseNotice)) ws.PageSetup.Footer.Center.AddText(ctx.LicenseNotice);
            ws.PageSetup.Footer.Right.AddText("Page ");
            ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.PageNumber);
            ws.PageSetup.Footer.Right.AddText(" of ");
            ws.PageSetup.Footer.Right.AddText(XLHFPredefinedText.NumberOfPages);
        }
    }
}
