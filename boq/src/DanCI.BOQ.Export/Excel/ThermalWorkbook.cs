using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Thermal;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// 0.244.0 : deperditions de l'enveloppe.
    /// - Modele « projet_DanCI_Coefficients_U.xlsx » (un par projet) : un type de paroi par ligne, U de Revit en lecture,
    ///   colonne « U saisi » a remplir par l'utilisateur (prioritaire), et feuille « Climat » (degres-jours, temperatures).
    ///   DanCI n'y met aucune valeur inventee : les cellules a remplir sont vides.
    /// - Rapport separe « projet_Deperditions.xlsx ».
    /// </summary>
    public static class ThermalWorkbook
    {
        public const string USheet = "Coefficients U";
        public const string ClimateSheet = "Climat";
        public static readonly string[] ReportSheets = { "Lisez-moi", "Bilan", "Par type", "Détail", "Sans U" };

        private static readonly string[] UHead =
        {
            "Clé", "Paroi", "Type Revit", "Surface du modèle (m²)", "U de Revit (W/m².K)", "U saisi (W/m².K)", "Source du U", "Vérifié (Oui/Non)"
        };
        public const int UUserColumn = 6;

        private static readonly string[] ClimateLabels =
        {
            "Lieu du site", "Degrés-jours annuels (K.jour)", "Température intérieure (°C)", "Température extérieure de base (°C)"
        };

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string Blue = "#2F7FC1";
        private const string Input = "#FFF7D6";
        private const string TotalFill = "#EEF3F8";
        private const string Warn = "#B4232A";

        // ------------------------------------------------------------------ modele des U + climat
        public static void WriteUValues(string path, IReadOnlyList<UValue> values, ClimateInput climate)
        {
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                IXLWorksheet ws = wb.AddWorksheet(USheet);
                Title(ws, "Coefficients U des parois de l'enveloppe", UHead.Length);
                ws.Cell(2, 1).SetValue("Remplissez « U saisi » (colonne F, cellules jaunes) quand Revit n'a pas de valeur ou pour la corriger (FDES, avis technique, calcul thermique). Une paroi sans U n'est pas comptée. Enregistrez puis « Relire » dans DanCI.");
                ws.Range(2, 1, 2, UHead.Length).Merge().Style.Alignment.WrapText = true;
                ws.Row(2).Height = 28;
                int r = Header(ws, 3, UHead);
                foreach (UValue u in values ?? new UValue[0])
                {
                    r++;
                    ws.Cell(r, 1).SetValue(u.Key);
                    ws.Cell(r, 2).SetValue(HeatLoss.KindLabel(u.Kind));
                    ws.Cell(r, 3).SetValue(u.TypeName);
                    if (u.AreaM2 > 0) Num(ws.Cell(r, 4), (decimal)u.AreaM2, "#,##0.00");
                    if (u.URevit.HasValue) Num(ws.Cell(r, 5), u.URevit.Value, "0.000");
                    else ws.Cell(r, 5).SetValue("—");
                    if (u.UUser.HasValue) Num(ws.Cell(r, UUserColumn), u.UUser.Value, "0.000");
                    ws.Cell(r, UUserColumn).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                    ws.Cell(r, 7).SetValue(u.Source ?? string.Empty);
                    ws.Cell(r, 8).SetValue(u.Verified ? "Oui" : "Non");
                }
                ws.Column(1).Width = 40; ws.Column(2).Width = 18; ws.Column(3).Width = 44; ws.Column(4).Width = 14;
                ws.Column(5).Width = 14; ws.Column(6).Width = 14; ws.Column(7).Width = 40; ws.Column(8).Width = 12;
                ws.Column(1).Style.Font.FontColor = XLColor.FromHtml("#7A8794");
                ws.SheetView.FreezeRows(3);

                IXLWorksheet c = wb.AddWorksheet(ClimateSheet);
                Title(c, "Climat du site (à saisir)", 3);
                c.Cell(2, 1).SetValue("DanCI ne fournit aucune donnée climatique : saisissez les valeurs de votre site (station météo, réglementation locale, bureau d'études). Degrés-jours de chauffage OU de climatisation selon le climat.");
                c.Range(2, 1, 2, 3).Merge().Style.Alignment.WrapText = true;
                c.Row(2).Height = 40;
                object[] v = { climate?.Site, climate?.DegreeDays, climate?.IndoorC, climate?.OutdoorBaseC };
                for (int i = 0; i < ClimateLabels.Length; i++)
                {
                    c.Cell(4 + i, 1).SetValue(ClimateLabels[i]);
                    c.Cell(4 + i, 1).Style.Font.Bold = true;
                    if (v[i] is decimal d) Num(c.Cell(4 + i, 2), d, "#,##0.0");
                    else if (v[i] is string s && s.Length > 0) c.Cell(4 + i, 2).SetValue(s);
                    c.Cell(4 + i, 2).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                }
                c.Cell(4, 3).SetValue("Nom de la ville ou de la station (pour mémoire).");
                c.Cell(5, 3).SetValue("Somme annuelle des écarts journaliers entre la température de base et la température extérieure. Sert au calcul des kWh/an.");
                c.Cell(6, 3).SetValue("Consigne intérieure, pour la puissance de pointe (facultatif).");
                c.Cell(7, 3).SetValue("Température extérieure la plus défavorable du site, pour la puissance de pointe (facultatif).");
                c.Column(1).Width = 36; c.Column(2).Width = 16; c.Column(3).Width = 90;
                wb.SaveAs(path);
            }
        }

        public static List<UValue> ReadUValues(string path, List<string> problems, out ClimateInput climate)
        {
            var result = new List<UValue>();
            climate = new ClimateInput();
            using (var wb = new XLWorkbook(path))
            {
                IXLWorksheet ws = wb.Worksheets.FirstOrDefault(w => w.Name == USheet) ?? wb.Worksheet(1);
                int header = 0;
                for (int r = 1; r <= 10 && header == 0; r++)
                    if (string.Equals(ws.Cell(r, 1).GetString().Trim(), "Clé", StringComparison.OrdinalIgnoreCase)) header = r;
                if (header == 0) { problems?.Add("Feuille « " + USheet + " » : en-tête « Clé » introuvable."); return result; }
                int last = ws.LastRowUsed()?.RowNumber() ?? header;
                for (int r = header + 1; r <= last; r++)
                {
                    string key = ws.Cell(r, 1).GetString().Trim();
                    string kind = ws.Cell(r, 2).GetString().Trim();
                    string type = ws.Cell(r, 3).GetString().Trim();
                    if (key.Length == 0 && type.Length == 0) continue;
                    if (!HeatLoss.TryParseKind(kind, out EnvelopeKind k))
                    {
                        problems?.Add("Ligne " + r + " : paroi « " + kind + " » inconnue, ligne ignorée.");
                        continue;
                    }
                    if (key.Length == 0) key = HeatLoss.TypeKey(k, type);
                    decimal? user = Number(ws.Cell(r, UUserColumn), r, key, "U saisi", problems);
                    if (user == 0m) { problems?.Add("Ligne " + r + " (" + key + ") : U = 0 refusé, laissé vide."); user = null; }
                    if (user > 10m) problems?.Add("Ligne " + r + " (" + key + ") : U = " + user.Value.ToString("0.###", Fr) + " W/m².K semble très élevé, à vérifier.");
                    result.Add(new UValue
                    {
                        Key = key, Kind = k, TypeName = type,
                        URevit = ws.Cell(r, 5).DataType == XLDataType.Number ? (decimal)ws.Cell(r, 5).GetDouble() : (decimal?)null,
                        UUser = user,
                        Source = ws.Cell(r, 7).GetString().Trim(),
                        Verified = YesNo(ws.Cell(r, 8).GetString())
                    });
                }
                IXLWorksheet c = wb.Worksheets.FirstOrDefault(w => w.Name == ClimateSheet);
                if (c != null)
                {
                    for (int r = 3; r <= 12; r++)
                    {
                        string label = c.Cell(r, 1).GetString().Trim();
                        if (label == ClimateLabels[0]) climate.Site = c.Cell(r, 2).GetString().Trim();
                        else if (label == ClimateLabels[1]) climate.DegreeDays = Positive(Number(c.Cell(r, 2), r, ClimateSheet, "degrés-jours", problems, true), r, problems);
                        else if (label == ClimateLabels[2]) climate.IndoorC = Number(c.Cell(r, 2), r, ClimateSheet, "température intérieure", problems, true);
                        else if (label == ClimateLabels[3]) climate.OutdoorBaseC = Number(c.Cell(r, 2), r, ClimateSheet, "température extérieure", problems, true);
                    }
                }
            }
            return result;
        }

        private static decimal? Positive(decimal? v, int r, List<string> problems)
        {
            if (v <= 0m) { problems?.Add("Climat ligne " + r + " : degrés-jours ≤ 0 refusés, laissés vides."); return null; }
            return v;
        }

        private static decimal? Number(IXLCell v, int r, string key, string what, List<string> problems, bool allowNegative = false)
        {
            decimal? d = null;
            if (v.DataType == XLDataType.Number) d = (decimal)v.GetDouble();
            else if (!v.IsEmpty() && v.GetString().Trim() != "—")
            {
                string t = v.GetString().Trim().Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty);
                if (decimal.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal x)) d = x;
                else problems?.Add("Ligne " + r + " (" + key + ") : " + what + " « " + v.GetString() + " » illisible, laissée vide.");
            }
            if (!allowNegative && d < 0m)
            {
                problems?.Add("Ligne " + r + " (" + key + ") : " + what + " négative refusée, laissée vide.");
                d = null;
            }
            return d;
        }

        private static bool YesNo(string s)
        {
            string t = (s ?? string.Empty).Trim().ToLowerInvariant();
            return t == "oui" || t == "o" || t == "yes" || t == "y" || t == "x" || t == "1" || t == "vrai" || t == "true";
        }

        // ------------------------------------------------------------------ rapport
        public static void WriteReport(string path, HeatLossResult h, string projectTitle, string origin)
        {
            if (h == null || !h.HasData) throw new ArgumentException("Déperditions vides : aucune paroi de l'enveloppe lue dans le modèle.");
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                ReadMe(wb.AddWorksheet(ReportSheets[0]), h, projectTitle, origin);
                Summary(wb.AddWorksheet(ReportSheets[1]), h, projectTitle);
                ByType(wb.AddWorksheet(ReportSheets[2]), h, projectTitle);
                Detail(wb.AddWorksheet(ReportSheets[3]), h, projectTitle);
                Missing(wb.AddWorksheet(ReportSheets[4]), h, projectTitle);
                foreach (IXLWorksheet ws in wb.Worksheets)
                {
                    ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    ws.PageSetup.FitToPages(1, 0);
                }
                wb.SaveAs(path);
            }
        }

        private static void ReadMe(IXLWorksheet ws, HeatLossResult h, string project, string origin)
        {
            Title(ws, "Déperditions de l'enveloppe — " + project, 2);
            int r = 3;
            void Line(string label, string value, bool bold = false)
            {
                ws.Cell(r, 1).SetValue(label);
                ws.Cell(r, 2).SetValue(value);
                if (bold) ws.Range(r, 1, r, 2).Style.Font.Bold = true;
                r++;
            }
            Line("Coefficient H (transmission)", h.TotalWPerK.ToString("#,##0.0", Fr) + " W/K", true);
            Line("Énergie annuelle", h.KWhPerYear.HasValue
                ? h.KWhPerYear.Value.ToString("#,##0", Fr) + " kWh/an (" + h.Climate.DegreeDays.Value.ToString("#,##0", Fr) + " degrés-jours" + (string.IsNullOrWhiteSpace(h.Climate.Site) ? "" : ", " + h.Climate.Site) + ")"
                : "non calculée : degrés-jours du site non saisis (feuille « Climat » du modèle des U)");
            Line("Par m² de pièces", h.KWhPerM2.HasValue ? h.KWhPerM2.Value.ToString("#,##0.0", Fr) + " kWh/m².an" : "non calculé");
            Line("Puissance de pointe", h.PeakW.HasValue
                ? (h.PeakW.Value / 1000m).ToString("#,##0.0", Fr) + " kW (écart " + Math.Abs(h.Climate.IndoorC.Value - h.Climate.OutdoorBaseC.Value).ToString("0.#", Fr) + " K)"
                : "non calculée : températures intérieure et extérieure de base non saisies");
            Line("U moyen de l'enveloppe comptée", h.MeanU.HasValue ? h.MeanU.Value.ToString("0.00", Fr) + " W/m².K" : "—");
            Line("Surface comptée", h.CountedAreaM2.ToString("#,##0.0", Fr) + " m²");
            Line("Parois sans U", h.NoULines + " (" + h.NoUAreaM2.ToString("#,##0.0", Fr) + " m², non comptées : voir « Sans U »)");
            Line("Valeurs U non vérifiées", h.TotalWPerK > 0m ? (h.UnverifiedWPerK / h.TotalWPerK).ToString("0%", Fr) + " de H" : "—");
            Line("Coefficients U", origin);
            r++;
            foreach (string t in new[]
            {
                "Méthode : H = Σ U × A sur les parois en contact avec l'extérieur lues dans la maquette : murs de fonction « Extérieur », murs-rideaux extérieurs, toitures, planchers du niveau le plus bas, fenêtres et portes posées dans un mur extérieur.",
                "U = valeur saisie par vous dans le modèle des U (prioritaire), sinon « coefficient de transfert thermique » du type dans Revit (propriétés thermiques / analytiques). Sans U, la paroi n'est pas comptée (jamais à zéro en silence).",
                "Énergie annuelle = H × degrés-jours × 24 / 1000. Puissance de pointe = H × (température intérieure − température extérieure de base).",
                "Non compris : ponts thermiques, renouvellement d'air et infiltrations, apports solaires et internes, rendement des équipements. Ordre de grandeur pour comparer des variantes, pas une étude thermique réglementaire.",
                "Surfaces : aire calculée par Revit pour les murs, toitures et planchers (ouvertures déduites par Revit pour les murs) ; largeur × hauteur pour les fenêtres et portes."
            })
            {
                ws.Cell(r, 1).SetValue(t);
                ws.Range(r, 1, r, 2).Merge().Style.Alignment.WrapText = true;
                ws.Row(r).Height = 30;
                r++;
            }
            ws.Column(1).Width = 30;
            ws.Column(2).Width = 100;
        }

        private static void Summary(IXLWorksheet ws, HeatLossResult h, string project)
        {
            Title(ws, "Déperditions — " + project, 7);
            int r = Groups(ws, 3, "Par type de paroi", h.ByKind, h);
            Groups(ws, r + 2, "Par niveau", h.ByLevel, h);
            ws.Column(1).Width = 44; ws.Column(2).Width = 12; ws.Column(3).Width = 12; ws.Column(4).Width = 12; ws.Column(5).Width = 10; ws.Column(6).Width = 10; ws.Column(7).Width = 32;
        }

        private static int Groups(IXLWorksheet ws, int r, string title, List<HeatLossGroup> groups, HeatLossResult h)
        {
            r = Header(ws, r, new[] { title, "Surface (m²)", "U moyen (W/m².K)", "H (W/K)", "Part", "Sans U", "" });
            foreach (HeatLossGroup g in groups)
            {
                r++;
                ws.Cell(r, 1).SetValue(g.Label);
                Num(ws.Cell(r, 2), g.AreaM2, "#,##0.0");
                if (g.MeanU.HasValue) Num(ws.Cell(r, 3), g.MeanU.Value, "0.00");
                Num(ws.Cell(r, 4), g.WPerK, "#,##0.0");
                Num(ws.Cell(r, 5), g.Share, "0.0%");
                ws.Cell(r, 6).SetValue(g.NoU);
                if (g.NoU > 0) ws.Cell(r, 6).Style.Font.FontColor = XLColor.FromHtml(Warn);
                ws.Cell(r, 7).SetValue(new string('█', (int)Math.Round(g.Share * 30m)));
                ws.Cell(r, 7).Style.Font.FontColor = XLColor.FromHtml(Blue);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 2), h.CountedAreaM2 + h.NoUAreaM2, "#,##0.0");
            if (h.MeanU.HasValue) Num(ws.Cell(r, 3), h.MeanU.Value, "0.00");
            Num(ws.Cell(r, 4), h.TotalWPerK, "#,##0.0");
            ws.Cell(r, 6).SetValue(h.NoULines);
            Fill(ws, r, 7, TotalFill, true);
            return r;
        }

        private static void ByType(IXLWorksheet ws, HeatLossResult h, string project)
        {
            string[] head = { "Paroi", "Type Revit", "Éléments", "Surface (m²)", "U (W/m².K)", "Origine du U", "H (W/K)", "Part" };
            Title(ws, "Par type de paroi — " + project, head.Length);
            int r = Header(ws, 3, head);
            foreach (var g in h.Lines.GroupBy(l => l.Item.Key).OrderByDescending(g => g.Sum(l => l.WPerK ?? 0m)))
            {
                HeatLossLine f = g.First();
                decimal w = g.Sum(l => l.WPerK ?? 0m);
                r++;
                ws.Cell(r, 1).SetValue(HeatLoss.KindLabel(f.Item.Kind));
                ws.Cell(r, 2).SetValue(f.Item.TypeName);
                ws.Cell(r, 3).SetValue(g.Select(l => l.Item.ElementId).Distinct().Count());
                Num(ws.Cell(r, 4), g.Sum(l => l.AreaM2), "#,##0.00");
                if (f.U.HasValue) Num(ws.Cell(r, 5), f.U.Value, "0.000");
                ws.Cell(r, 6).SetValue(f.U.HasValue ? (f.UOrigin == HeatLoss.FromUser ? "saisi" : "Revit") : "Sans U");
                if (!f.U.HasValue) ws.Cell(r, 6).Style.Font.FontColor = XLColor.FromHtml(Warn);
                if (f.U.HasValue) Num(ws.Cell(r, 7), w, "#,##0.0");
                Num(ws.Cell(r, 8), h.TotalWPerK > 0m ? w / h.TotalWPerK : 0m, "0.0%");
            }
            ws.Column(1).Width = 18; ws.Column(2).Width = 48; ws.Column(6).Width = 14;
            ws.SheetView.FreezeRows(3);
        }

        private static void Detail(IXLWorksheet ws, HeatLossResult h, string project)
        {
            string[] head = { "Id Revit", "Paroi", "Type Revit", "Niveau", "Surface (m²)", "Surface obtenue par", "U (W/m².K)", "H (W/K)", "État" };
            Title(ws, "Détail paroi par paroi — " + project, head.Length);
            int r = Header(ws, 3, head);
            foreach (HeatLossLine l in h.Lines)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.Item.ElementId);
                ws.Cell(r, 2).SetValue(HeatLoss.KindLabel(l.Item.Kind));
                ws.Cell(r, 3).SetValue(l.Item.TypeName);
                ws.Cell(r, 4).SetValue(l.Item.Level);
                Num(ws.Cell(r, 5), l.AreaM2, "#,##0.00");
                ws.Cell(r, 6).SetValue(l.Item.AreaSource);
                if (l.U.HasValue) Num(ws.Cell(r, 7), l.U.Value, "0.000");
                if (l.WPerK.HasValue) Num(ws.Cell(r, 8), l.WPerK.Value, "#,##0.00");
                ws.Cell(r, 9).SetValue(l.StateText);
                if (l.State == HeatLossState.NoU) ws.Cell(r, 9).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 8), h.TotalWPerK, "#,##0.00");
            Fill(ws, r, head.Length, TotalFill, true);
            ws.Column(2).Width = 18; ws.Column(3).Width = 44; ws.Column(4).Width = 16; ws.Column(6).Width = 30; ws.Column(9).Width = 22;
            ws.SheetView.FreezeRows(3);
            ws.Range(3, 1, r - 1, head.Length).SetAutoFilter();
        }

        private static void Missing(IXLWorksheet ws, HeatLossResult h, string project)
        {
            string[] head = { "Paroi", "Type Revit", "Éléments", "Surface (m²)", "À faire" };
            Title(ws, "Parois sans coefficient U — " + project, head.Length);
            int r = Header(ws, 3, head);
            var missing = h.Lines.Where(l => l.State == HeatLossState.NoU).GroupBy(l => l.Item.Key).ToList();
            if (missing.Count == 0) ws.Cell(++r, 1).SetValue("Toutes les parois ont un U.");
            foreach (var g in missing)
            {
                r++;
                ws.Cell(r, 1).SetValue(HeatLoss.KindLabel(g.First().Item.Kind));
                ws.Cell(r, 2).SetValue(g.First().Item.TypeName);
                ws.Cell(r, 3).SetValue(g.Select(l => l.Item.ElementId).Distinct().Count());
                Num(ws.Cell(r, 4), g.Sum(l => l.AreaM2), "#,##0.00");
                ws.Cell(r, 5).SetValue("Saisir « U saisi » de « " + g.Key + " » dans le modèle des U, ou renseigner les propriétés thermiques du type dans Revit");
            }
            ws.Column(1).Width = 18; ws.Column(2).Width = 48; ws.Column(5).Width = 90;
        }

        private static void Num(IXLCell c, decimal v, string format)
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
    }
}
