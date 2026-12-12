using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Reinforcement;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Ferraillage reel (0.228.0) : nomenclature d'aciers faconnes lue dans les armatures MODELISEES de Revit.
    ///   • Nomenclature : element porteur → jeux de barres (repere, forme, Ø, nombre, longueur, cotes, masse), repliable.
    ///   • Récap par diamètre : longueur, masse, commande en barres du commerce (decoupe optimisee) et chutes.
    ///   • Par niveau : masse par niveau et par diametre.
    ///   • Ratios réels : acier modelise / beton de chaque element (kg/m³).
    ///   • Treillis soudés, À vérifier.
    /// Memes masses que le BOQ ; rien n'est invente. Ne remplace aucun export existant.
    /// </summary>
    public static class BarScheduleWorkbook
    {
        public static readonly string[] SheetNames = { "Lisez-moi", "Nomenclature", "Récap par diamètre", "Par niveau", "Ratios réels", "Treillis soudés", "À vérifier" };

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string HostFill = "#D9E7F3";
        private const string TotalFill = "#EEF3F8";
        private const string Warn = "#B4232A";
        private const string Kg = "#,##0.00";
        private const string M = "#,##0.00";

        public static bool CanWrite(ExportContext ctx) => ctx?.Quantities != null && ctx.Quantities.Any(BarSchedule.IsModelled);

        public static void Write(ExportContext ctx, string path)
        {
            if (!CanWrite(ctx)) throw new ArgumentException("Aucune armature modélisée dans le modèle.");
            BarScheduleResult s = BarSchedule.Build(ctx.Quantities, ctx.LevelOrder?.ToList());
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                ReadMe(wb.AddWorksheet(SheetNames[0]), ctx, s);
                Schedule(wb.AddWorksheet(SheetNames[1]), ctx, s);
                Diameters(wb.AddWorksheet(SheetNames[2]), ctx, s);
                Levels(wb.AddWorksheet(SheetNames[3]), ctx, s);
                Ratios(wb.AddWorksheet(SheetNames[4]), ctx, s);
                Fabric(wb.AddWorksheet(SheetNames[5]), ctx, s);
                Problems(wb.AddWorksheet(SheetNames[6]), ctx, s);
                foreach (IXLWorksheet ws in wb.Worksheets)
                {
                    ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    ws.PageSetup.FitToPages(1, 0);
                    ws.PageSetup.SetRowsToRepeatAtTop(3, 3);
                }
                wb.SaveAs(path);
            }
        }

        // ------------------------------------------------------------------ Nomenclature
        private static void Schedule(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            // 0.229.0 : colonne « Croquis » (forme reelle lue dans Revit, longueurs des parties en mm).
            string[] head = { "Repère", "Forme", "Croquis (mm, non à l'échelle)", "Ø (mm)", "Nombre", "Long. barre (m)", "Long. totale (m)", "kg/m", "Masse (kg)", "Cotes (mm)", "Crochets", "Remarque" };
            Title(ws, "Nomenclature d'aciers façonnés — " + ctx.ProjectTitle, head.Length);
            int r = Header(ws, 3, head);
            var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            int pictures = 0;
            foreach (BarHost h in s.Hosts)
            {
                List<BarItem> bars = h.Bars.Where(b => !b.IsFabric).ToList();
                if (bars.Count == 0) continue;
                r++;
                ws.Cell(r, 1).SetValue(HostTitle(h));
                ws.Range(r, 1, r, 8).Merge();
                Num(ws.Cell(r, 9), bars.Sum(b => b.MassKg), Kg);
                if (h.RatioKgM3.HasValue) ws.Cell(r, 10).SetValue("Béton " + h.ConcreteM3.Value.ToString("0.000", Fr) + " m³ · " + h.RatioKgM3.Value.ToString("0", Fr) + " kg/m³");
                Fill(ws, r, head.Length, HostFill, bold: true);
                int first = r + 1;
                foreach (BarItem b in bars)
                {
                    r++;
                    ws.Cell(r, 1).SetValue(string.IsNullOrEmpty(b.Mark) ? "—" : b.Mark);
                    ws.Cell(r, 2).SetValue(b.Shape);
                    if (b.Sketch != null && pictures < MaxPictures)
                    {
                        string key = b.Sketch.Key;
                        if (!images.TryGetValue(key, out byte[] png)) images[key] = png = BarShapeImage.Png(b.Sketch);
                        using (var stream = new System.IO.MemoryStream(png))
                        {
                            ws.AddPicture(stream).MoveTo(ws.Cell(r, 3), 3, 3).WithSize(SketchWidth, SketchHeight);
                        }
                        pictures++;
                        ws.Row(r).Height = SketchHeight * 0.75 + 6;
                        if (b.Sketch.Projected) ws.Cell(r, 3).CreateComment().AddText("Forme hors d'un plan (spirale, barre gauche) : croquis projeté.");
                    }
                    else if (b.Sketch == null) ws.Cell(r, 3).SetValue("forme non lue");
                    if (b.DiameterMm > 0) ws.Cell(r, 4).Value = b.DiameterMm;
                    ws.Cell(r, 5).Value = b.Count;
                    if (b.BarLengthM > 0) Num(ws.Cell(r, 6), b.BarLengthM, "0.000");
                    if (b.VariableLength) ws.Cell(r, 6).CreateComment().AddText("Longueur variable : " + b.MinLengthM.ToString("0.000", Fr) + " à " + b.MaxLengthM.ToString("0.000", Fr) + " m (moyenne affichée).");
                    if (b.TotalLengthM > 0) Num(ws.Cell(r, 7), b.TotalLengthM, M);
                    if (b.KgPerM > 0) Num(ws.Cell(r, 8), b.KgPerM, "0.000");
                    Num(ws.Cell(r, 9), b.MassKg, Kg);
                    ws.Cell(r, 10).SetValue(b.Dimensions);
                    ws.Cell(r, 11).SetValue(b.Hooks);
                    if (b.Problems.Count > 0)
                    {
                        ws.Cell(r, 12).SetValue(string.Join(" ; ", b.Problems));
                        ws.Cell(r, 12).Style.Font.FontColor = XLColor.FromHtml(Warn);
                    }
                    ws.Range(r, 1, r, head.Length).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                }
                if (r >= first) ws.Rows(first, r).Group();
            }
            r += 2;
            ws.Cell(r, 1).SetValue("Total barres");
            ws.Cell(r, 5).Value = s.BarCount;
            Num(ws.Cell(r, 7), s.Items.Sum(i => i.TotalLengthM), M);
            Num(ws.Cell(r, 9), s.BarMassKg, Kg);
            Fill(ws, r, head.Length, TotalFill, bold: true);
            if (pictures >= MaxPictures)
                ws.Cell(r + 1, 1).SetValue("Croquis limités aux " + MaxPictures + " premières lignes (classeur trop lourd au-delà) ; les autres lignes gardent leurs cotes.");
            ws.Outline.SummaryVLocation = XLOutlineSummaryVLocation.Top;
            Widths(ws, 10, 12, 32, 7, 8, 12, 13, 7, 11, 30, 20, 36);
            ws.Column(10).Style.Alignment.Indent = 1;
            ws.Column(11).Style.Alignment.Indent = 1;
            ws.SheetView.FreezeRows(3);
        }

        /// <summary>Taille d'affichage du croquis (pixels) et nombre maximal d'images par classeur.</summary>
        private const int SketchWidth = 220, SketchHeight = 66, MaxPictures = 3000;

        // ------------------------------------------------------------------ Diametres + commande
        private static void Diameters(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            string[] head = { "Ø (mm)", "kg/m", "Barres", "Longueur (m)", "Masse (kg)", "Part", "Barres de " + s.StockLengthM.ToString("0.#", Fr) + " m à commander", "Masse commandée (kg)", "Chutes (m)", "Chutes (%)", "Barres > " + s.StockLengthM.ToString("0.#", Fr) + " m" };
            Title(ws, "Récapitulatif par diamètre et commande — " + ctx.ProjectTitle, head.Length);
            int r = Header(ws, 3, head);
            double total = s.BarMassKg;
            foreach (DiameterTotal d in s.ByDiameter)
            {
                r++;
                ws.Cell(r, 1).SetValue("HA" + d.DiameterMm);
                Num(ws.Cell(r, 2), d.KgPerM, "0.000");
                ws.Cell(r, 3).Value = d.Bars;
                Num(ws.Cell(r, 4), d.TotalLengthM, M);
                Num(ws.Cell(r, 5), d.MassKg, Kg);
                if (total > 0) Num(ws.Cell(r, 6), d.MassKg / total, "0.0%");
                ws.Cell(r, 7).Value = d.StockBars;
                Num(ws.Cell(r, 8), d.StockMassKg, Kg);
                Num(ws.Cell(r, 9), d.OffcutM, M);
                Num(ws.Cell(r, 10), d.OffcutPercent / 100, "0.0%");
                if (d.LongBars > 0)
                {
                    ws.Cell(r, 11).Value = d.LongBars;
                    ws.Cell(r, 11).Style.Font.FontColor = XLColor.FromHtml(Warn);
                }
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            ws.Cell(r, 3).Value = s.ByDiameter.Sum(d => d.Bars);
            Num(ws.Cell(r, 4), s.ByDiameter.Sum(d => d.TotalLengthM), M);
            Num(ws.Cell(r, 5), s.ByDiameter.Sum(d => d.MassKg), Kg);
            ws.Cell(r, 7).Value = s.ByDiameter.Sum(d => d.StockBars);
            Num(ws.Cell(r, 8), s.ByDiameter.Sum(d => d.StockMassKg), Kg);
            Num(ws.Cell(r, 9), s.ByDiameter.Sum(d => d.OffcutM), M);
            Fill(ws, r, head.Length, TotalFill, bold: true);
            r += 2;
            foreach (string line in new[]
            {
                "Commande : découpe « plus longues d'abord » dans des barres de " + s.StockLengthM.ToString("0.#", Fr) + " m, au centimètre près, sans perte de trait de scie.",
                "Les barres plus longues que " + s.StockLengthM.ToString("0.#", Fr) + " m comptent leurs barres entières + le reste ; le RECOUVREMENT n'est pas ajouté (à prévoir selon le BAEL / l'Eurocode).",
                "Les chutes restent des chutes : la réutilisation entre chantiers n'est pas comptée."
            })
            {
                ws.Cell(r++, 1).SetValue(line);
            }
            Widths(ws, 9, 8, 9, 13, 13, 8, 22, 18, 11, 10, 13);
            ws.SheetView.FreezeRows(3);
        }

        // ------------------------------------------------------------------ Par niveau
        private static void Levels(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            List<int> dias = s.ByDiameter.Select(d => d.DiameterMm).ToList();
            var head = new List<string> { "Niveau" };
            head.AddRange(dias.Select(d => "HA" + d + " (kg)"));
            head.Add("Total (kg)");
            Title(ws, "Masse d'acier par niveau et par diamètre — " + ctx.ProjectTitle, head.Count);
            int r = Header(ws, 3, head.ToArray());
            foreach (LevelDiameterRow row in s.ByLevel)
            {
                r++;
                ws.Cell(r, 1).SetValue(row.Level);
                for (int i = 0; i < dias.Count; i++)
                    if (row.ByDiameter.TryGetValue(dias[i], out double kg)) Num(ws.Cell(r, i + 2), kg, Kg);
                Num(ws.Cell(r, dias.Count + 2), row.MassKg, Kg);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            for (int i = 0; i < dias.Count; i++) Num(ws.Cell(r, i + 2), s.ByLevel.Sum(x => x.ByDiameter.TryGetValue(dias[i], out double v) ? v : 0), Kg);
            Num(ws.Cell(r, dias.Count + 2), s.ByLevel.Sum(x => x.MassKg), Kg);
            Fill(ws, r, head.Count, TotalFill, bold: true);
            ws.Column(1).Width = 24;
            for (int i = 2; i <= head.Count; i++) ws.Column(i).Width = 12;
            ws.SheetView.FreezeRows(3);
        }

        // ------------------------------------------------------------------ Ratios reels
        private static void Ratios(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            string[] head = { "Niveau", "Catégorie", "Élément", "Béton (m³)", "Acier modélisé (kg)", "Ratio réel (kg/m³)" };
            Title(ws, "Ratios réels d'acier par élément — " + ctx.ProjectTitle, head.Length);
            int r = Header(ws, 3, head);
            foreach (BarHost h in s.Hosts)
            {
                r++;
                ws.Cell(r, 1).SetValue(h.Level);
                ws.Cell(r, 2).SetValue(h.Category);
                ws.Cell(r, 3).SetValue(string.IsNullOrEmpty(h.Label) ? h.Key : h.Label);
                if (h.ConcreteM3.HasValue) Num(ws.Cell(r, 4), h.ConcreteM3.Value, "0.000");
                Num(ws.Cell(r, 5), h.MassKg, Kg);
                if (h.RatioKgM3.HasValue) Num(ws.Cell(r, 6), h.RatioKgM3.Value, "0");
                else ws.Cell(r, 6).SetValue("béton non métré");
            }
            r += 2;
            foreach (var g in s.Hosts.Where(h => h.RatioKgM3.HasValue).GroupBy(h => h.Category).OrderBy(g => g.Key))
            {
                double conc = g.Sum(h => h.ConcreteM3.Value), kg = g.Sum(h => h.MassKg);
                ws.Cell(r, 2).SetValue(g.Key);
                ws.Cell(r, 3).SetValue("Moyenne de la catégorie (" + g.Count() + " élément(s))");
                Num(ws.Cell(r, 4), conc, "0.000");
                Num(ws.Cell(r, 5), kg, Kg);
                if (conc > 0) Num(ws.Cell(r, 6), kg / conc, "0");
                Fill(ws, r, head.Length, TotalFill, bold: true);
                r++;
            }
            r++;
            ws.Cell(r, 1).SetValue("Utile pour régler les ratios des éléments non ferraillés dans la maquette (Réglages → ratios d'armatures). Valeurs calculées, pas des normes.");
            Widths(ws, 20, 22, 40, 12, 18, 16);
            ws.SheetView.FreezeRows(3);
        }

        // ------------------------------------------------------------------ Treillis
        private static void Fabric(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            string[] head = { "Niveau", "Élément porteur", "Type de panneau", "Masse (kg)", "Remarque" };
            Title(ws, "Treillis soudés — " + ctx.ProjectTitle, head.Length);
            int r = Header(ws, 3, head);
            if (s.Fabric.Count == 0) ws.Cell(++r, 1).SetValue("Aucun treillis soudé modélisé.");
            var hostLabel = s.Hosts.ToDictionary(h => h.Key, h => h.Label, StringComparer.Ordinal);
            foreach (var g in s.Fabric.GroupBy(f => (f.Level, f.HostKey, f.FabricType)))
            {
                r++;
                ws.Cell(r, 1).SetValue(g.Key.Level);
                ws.Cell(r, 2).SetValue(hostLabel.TryGetValue(g.Key.HostKey, out string l) && !string.IsNullOrEmpty(l) ? l : g.Key.HostKey);
                ws.Cell(r, 3).SetValue(g.Key.FabricType + " × " + g.Count());
                Num(ws.Cell(r, 4), g.Sum(f => f.MassKg), Kg);
                string p = string.Join(" ; ", g.SelectMany(f => f.Problems).Distinct());
                if (p.Length > 0) { ws.Cell(r, 5).SetValue(p); ws.Cell(r, 5).Style.Font.FontColor = XLColor.FromHtml(Warn); }
            }
            if (s.Fabric.Count > 0)
            {
                r++;
                ws.Cell(r, 1).SetValue("Total");
                Num(ws.Cell(r, 4), s.FabricMassKg, Kg);
                Fill(ws, r, head.Length, TotalFill, bold: true);
            }
            Widths(ws, 20, 34, 30, 12, 40);
        }

        // ------------------------------------------------------------------ A verifier
        private static void Problems(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            string[] head = { "Niveau", "Élément porteur", "Repère", "Ø", "Id Revit", "À vérifier" };
            Title(ws, "Armatures à vérifier — " + ctx.ProjectTitle, head.Length);
            int r = Header(ws, 3, head);
            var hostLabel = s.Hosts.ToDictionary(h => h.Key, h => h.Label, StringComparer.Ordinal);
            List<BarItem> bad = s.Items.Concat(s.Fabric).Where(b => b.Problems.Count > 0).ToList();
            if (bad.Count == 0) ws.Cell(++r, 1).SetValue("Rien à signaler.");
            foreach (BarItem b in bad)
            {
                r++;
                ws.Cell(r, 1).SetValue(b.Level);
                ws.Cell(r, 2).SetValue(hostLabel.TryGetValue(b.HostKey, out string l) && !string.IsNullOrEmpty(l) ? l : b.HostKey);
                ws.Cell(r, 3).SetValue(b.Mark);
                if (b.DiameterMm > 0) ws.Cell(r, 4).Value = b.DiameterMm;
                ws.Cell(r, 5).Value = b.Source?.ElementId ?? 0;
                ws.Cell(r, 6).SetValue(string.Join(" ; ", b.Problems));
                ws.Cell(r, 6).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            Widths(ws, 20, 34, 10, 6, 12, 60);
        }

        // ------------------------------------------------------------------ Lisez-moi
        private static void ReadMe(IXLWorksheet ws, ExportContext ctx, BarScheduleResult s)
        {
            var lines = new List<string>
            {
                "DanCI — ferraillage réel (nomenclature d'aciers façonnés)",
                "Projet : " + ctx.ProjectTitle + " — export du " + ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", Fr),
                "",
                "Armatures modélisées dans Revit : " + s.BarCount.ToString("#,##0", Fr) + " barre(s), " + s.BarMassKg.ToString("#,##0.0", Fr) + " kg ; treillis soudés : " + s.FabricMassKg.ToString("#,##0.0", Fr) + " kg.",
                s.EstimatedHosts > 0
                    ? "Encore ESTIMÉ par ratio (éléments sans barre modélisée) : " + s.EstimatedHosts + " élément(s), " + s.EstimatedMassKg.ToString("#,##0.0", Fr) + " kg — ils ne sont pas dans cette nomenclature."
                    : "Aucun élément n'est estimé par ratio : tout l'acier du métré vient de barres modélisées.",
                "Part de l'acier venant de la maquette : " + (s.ModelledShare * 100).ToString("0", Fr) + " %.",
                "",
                "Les feuilles :",
                "• Nomenclature : chaque élément porteur (poteau, poutre, dalle…), puis ses jeux de barres : repère, forme, diamètre, nombre, longueur d'une barre,",
                "  longueur totale, masse, cotes de la forme (A, B, C… en mm) et crochets. Cliquez sur « + » / « − » à gauche pour replier.",
                "• Récap par diamètre : longueur et masse par diamètre, nombre de barres de " + s.StockLengthM.ToString("0.#", Fr) + " m à commander (découpe optimisée) et chutes.",
                "• Par niveau : masse d'acier par niveau et par diamètre.",
                "• Ratios réels : acier modélisé ÷ béton de l'élément (kg/m³), et moyenne par catégorie.",
                "• Treillis soudés, puis À vérifier : barres sans repère, longueur variable, diamètre hors table, nombre non lu…",
                "",
                "Bon à savoir :",
                "• Les masses sont les mêmes que dans le BOQ (longueur totale du jeu × masse linéique HA : 6 = 0,222 · 8 = 0,395 · 10 = 0,617 · 12 = 0,888 ·",
                "  14 = 1,208 · 16 = 1,578 · 20 = 2,466 · 25 = 3,853 · 32 = 6,313 · 40 = 9,865 kg/m).",
                "• Le repère est le « Numéro d'armature » de Revit (sinon la « Marque »). Numérotez les armatures dans Revit pour un repérage propre.",
                "• Rien n'est inventé : ce que Revit ne donne pas reste vide et passe dans « À vérifier ».",
                "• Le recouvrement des barres plus longues que " + s.StockLengthM.ToString("0.#", Fr) + " m n'est pas ajouté à la commande.",
                "",
                DanCI.BOQ.Core.ProductInfo.Name + " " + DanCI.BOQ.Core.ProductInfo.ApplicationVersion
            };
            for (int i = 0; i < lines.Count; i++) ws.Cell(i + 1, 1).SetValue(lines[i]);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            ws.Column(1).Width = 150;
        }

        // ------------------------------------------------------------------ outils
        private static string HostTitle(BarHost h)
        {
            string label = string.IsNullOrEmpty(h.Label) ? "(élément " + h.Key + ")" : h.Label;
            return string.Join(" — ", new[] { h.Level, h.Category, label }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        private static void Num(IXLCell c, double v, string format)
        {
            c.Value = v;
            c.Style.NumberFormat.Format = format;
        }

        private static void Title(IXLWorksheet ws, string text, int cols)
        {
            ws.Cell(1, 1).SetValue(text);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(Navy);
            ws.Range(1, 1, 1, cols).Style.Border.BottomBorder = XLBorderStyleValues.Medium;
            ws.Range(1, 1, 1, cols).Style.Border.BottomBorderColor = XLColor.FromHtml(Navy);
        }

        private static int Header(IXLWorksheet ws, int row, string[] head)
        {
            for (int c = 0; c < head.Length; c++) ws.Cell(row, c + 1).SetValue(head[c]);
            IXLRange h = ws.Range(row, 1, row, head.Length);
            h.Style.Font.Bold = true;
            h.Style.Font.FontColor = XLColor.White;
            h.Style.Fill.BackgroundColor = XLColor.FromHtml(Navy);
            h.Style.Alignment.WrapText = true;
            return row;
        }

        private static void Fill(IXLWorksheet ws, int r, int cols, string color, bool bold = false)
        {
            IXLRange range = ws.Range(r, 1, r, cols);
            if (color != null) range.Style.Fill.BackgroundColor = XLColor.FromHtml(color);
            range.Style.Font.Bold = bold;
        }

        private static void Widths(IXLWorksheet ws, params double[] w)
        {
            for (int i = 0; i < w.Length; i++) ws.Column(i + 1).Width = w[i];
        }
    }
}
