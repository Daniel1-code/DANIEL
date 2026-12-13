using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Carbon;
using DanCI.BOQ.Core.Materials;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Bilan carbone (0.231.0) :
    ///  • le MODELE DES FACTEURS (Facteurs_carbone_DanCI.xlsx, dans %AppData%\DanCI\BOQ) : une ligne par
    ///    ouvrage, a completer ou corriger par l'utilisateur ; DanCI le relit a chaque analyse ;
    ///  • le RAPPORT (_Carbone.xlsx) : total, par lot, par niveau, par ouvrage, detail ligne par ligne.
    /// </summary>
    public static class CarbonWorkbook
    {
        public const string FactorsFileName = "Facteurs_carbone_DanCI.xlsx";
        public const string FactorsSheet = "Facteurs";
        public static readonly string[] ReportSheets = { "Lisez-moi", "Bilan", "Détail", "Sans facteur", "Facteurs utilisés" };

        private static readonly string[] FactorHead =
        {
            "Clé", "Désignation", "Natures du métré", "Codes articles", "Mot-clé matériau", "Unité", "kg CO2e / unité",
            "Hors bilan (Oui/Non)", "Calcul", "Source", "Vérifié (Oui/Non)",
            "MJ / unité (énergie grise)", "Source énergie", "Énergie vérifiée (Oui/Non)"
        };

        /// <summary>0.243.0 : colonnes de l'energie grise (L, M, N), ajoutees apres celles du carbone.</summary>
        public const int EnergyColumn = 12;

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string Green = "#1F7A4D";
        private const string TotalFill = "#EEF3F8";
        private const string Warn = "#B4232A";
        private const string Kg = "#,##0.00";

        public static string FactorsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DanCI", "BOQ", FactorsFileName);

        /// <summary>Facteurs de l'utilisateur s'il a un modele, sinon facteurs de depart ICE (indicatifs).</summary>
        public static List<CarbonFactor> LoadFactors(MaterialSettings materials, List<string> problems, string path = null)
        {
            path = path ?? FactorsPath;
            if (File.Exists(path))
            {
                try
                {
                    List<CarbonFactor> read = ReadFactors(path, problems);
                    if (read.Count > 0) return read;
                    problems?.Add("Modèle des facteurs vide (" + path + ") : facteurs de départ utilisés.");
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException)
                {
                    problems?.Add("Modèle des facteurs illisible (" + ex.Message + ") : facteurs de départ utilisés. Fermez-le dans Excel s'il est ouvert.");
                }
            }
            return CarbonDefaults.Build(materials);
        }

        // ------------------------------------------------------------------ modele des facteurs
        public static void WriteFactors(string path, IReadOnlyList<CarbonFactor> factors)
        {
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                IXLWorksheet ws = wb.AddWorksheet(FactorsSheet);
                Title(ws, "Facteurs carbone DanCI — kg CO2e par unité du métré (matériaux, A1-A3)", FactorHead.Length);
                ws.Cell(2, 1).SetValue("Modifiez les valeurs, ajoutez des lignes (une ligne par code d'article pour vos FDES), puis enregistrez : DanCI relit ce fichier à chaque analyse. " +
                                       "Cochez « Vérifié » quand la valeur est confirmée.");
                ws.Cell(2, 1).Style.Font.Italic = true;
                int r = Header(ws, 3, FactorHead);
                foreach (CarbonFactor f in factors)
                {
                    r++;
                    ws.Cell(r, 1).SetValue(f.Key);
                    ws.Cell(r, 2).SetValue(f.Designation);
                    ws.Cell(r, 3).SetValue(f.Natures);
                    ws.Cell(r, 4).SetValue(f.Articles);
                    ws.Cell(r, 5).SetValue(f.Keyword);
                    ws.Cell(r, 6).SetValue(f.Unit);
                    if (f.KgPerUnit.HasValue) Num(ws.Cell(r, 7), f.KgPerUnit.Value, "#,##0.000");
                    ws.Cell(r, 8).SetValue(f.OutOfScope ? "Oui" : "Non");
                    ws.Cell(r, 9).SetValue(f.Calculation);
                    ws.Cell(r, 10).SetValue(f.Source);
                    ws.Cell(r, 11).SetValue(f.Verified ? "Oui" : "Non");
                    if (!f.Verified) ws.Cell(r, 11).Style.Font.FontColor = XLColor.FromHtml(Warn);
                    if (f.MjPerUnit.HasValue) Num(ws.Cell(r, 12), f.MjPerUnit.Value, "#,##0.000");
                    ws.Cell(r, 13).SetValue(f.EnergySource);
                    ws.Cell(r, 14).SetValue(f.OutOfScope ? string.Empty : f.EnergyVerified ? "Oui" : "Non");
                }
                ws.Range(4, 7, Math.Max(4, r), 7).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFF7D6");
                ws.Range(4, 12, Math.Max(4, r), 12).Style.Fill.BackgroundColor = XLColor.FromHtml("#E3F1FF");
                ws.Column(1).Width = 18; ws.Column(2).Width = 42; ws.Column(3).Width = 24; ws.Column(4).Width = 14; ws.Column(5).Width = 12;
                ws.Column(6).Width = 7; ws.Column(7).Width = 12; ws.Column(8).Width = 10; ws.Column(9).Width = 70; ws.Column(10).Width = 50; ws.Column(11).Width = 10;
                ws.Column(12).Width = 14; ws.Column(13).Width = 40; ws.Column(14).Width = 12;
                ws.SheetView.FreezeRows(3);

                IXLWorksheet help = wb.AddWorksheet("Natures du métré");
                Title(help, "Natures du métré utilisables dans la colonne « Natures du métré »", 2);
                int h = Header(help, 3, new[] { "Nature", "Exemple" });
                foreach (var (nature, example) in Natures)
                {
                    h++;
                    help.Cell(h, 1).SetValue(nature);
                    help.Cell(h, 2).SetValue(example);
                }
                help.Column(1).Width = 22; help.Column(2).Width = 60;
                h += 2;
                help.Cell(h++, 1).SetValue("Règles : un code d'article (colonne « Codes articles ») passe avant une nature ; à nature égale, une ligne avec mot-clé passe avant une ligne sans mot-clé.");
                help.Cell(h++, 1).SetValue("L'unité doit être celle du métré (m³, m², kg, m, U). Valeur vide = « sans facteur » : la ligne est signalée, jamais comptée à zéro en silence.");
                help.Cell(h++, 1).SetValue("Énergie grise (colonnes L à N) : MJ d'énergie primaire par unité du métré, VIDE au départ. Prenez la valeur de la FDES (indicateur « utilisation totale des ressources d'énergie primaire », modules A1-A3) ou de la base ICE, convertie à l'unité du métré. Vide = « sans facteur ».");
                help.Cell(h, 1).SetValue("Les valeurs de départ sont des valeurs génériques ICE (Circular Ecology / Univ. de Bath) et des hypothèses de conversion : à vérifier avant tout usage officiel.");
                foreach (IXLWorksheet sheet in wb.Worksheets)
                {
                    sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    sheet.PageSetup.FitToPages(1, 0);
                }
                wb.SaveAs(path);
            }
        }

        private static readonly (string, string)[] Natures =
        {
            (QuantityKinds.ConcreteVolume, "Béton des poteaux, poutres, dalles, voiles, fondations (m³)"),
            (QuantityKinds.BlindingConcrete, "Béton de propreté (m³)"),
            (QuantityKinds.Reinforcement, "Armatures (kg)"),
            (QuantityKinds.StructuralSteel, "Charpente métallique (kg)"),
            (QuantityKinds.SteelConnections, "Assemblages acier (kg)"),
            (QuantityKinds.Masonry, "Murs en blocs ou briques (m²)"),
            (QuantityKinds.Plaster, "Enduits (m²)"),
            (QuantityKinds.Paint, "Peinture (m²)"),
            (QuantityKinds.FloorFinish, "Revêtements de sol (m²)"),
            (QuantityKinds.Layer, "Couches des sols et toits (m² ou m³)"),
            (QuantityKinds.WallLayer, "Couches des murs (m²)"),
            (QuantityKinds.Insulation, "Isolation (m² ou m³)"),
            (QuantityKinds.Waterproofing, "Étanchéité (m²)"),
            (QuantityKinds.Roofing, "Couverture (m²)"),
            (QuantityKinds.Hardcore, "Hérissonnage (m³)"),
            (QuantityKinds.Polythene, "Film polyane (m²)"),
            (QuantityKinds.Timber, "Bois de charpente (m³)"),
            (QuantityKinds.Count, "Portes, fenêtres, appareils comptés (U)"),
            (QuantityKinds.Length, "Ouvrages au mètre (m)"),
            (QuantityKinds.Formwork, "Coffrages (m²)"),
            (QuantityKinds.Excavation, "Fouilles (m³)"),
            (QuantityKinds.Backfill, "Remblais (m³)")
        };

        public static List<CarbonFactor> ReadFactors(string path, List<string> problems)
        {
            var list = new List<CarbonFactor>();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var wb = new XLWorkbook(stream))
            {
                IXLWorksheet ws = wb.Worksheets.FirstOrDefault(w => w.Name == FactorsSheet) ?? wb.Worksheet(1);
                int headerRow = 0;
                for (int r = 1; r <= 10 && headerRow == 0; r++)
                {
                    if (string.Equals(ws.Cell(r, 1).GetString().Trim(), "Clé", StringComparison.OrdinalIgnoreCase)) headerRow = r;
                }
                if (headerRow == 0) throw new InvalidDataException("en-tête « Clé » introuvable dans la feuille « " + ws.Name + " »");
                var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int last = ws.LastRowUsed()?.RowNumber() ?? headerRow;
                for (int r = headerRow + 1; r <= last; r++)
                {
                    string key = ws.Cell(r, 1).GetString().Trim();
                    if (key.Length == 0) continue;
                    if (!keys.Add(key))
                    {
                        problems?.Add("Ligne " + r + " : clé « " + key + " » en double, ignorée.");
                        continue;
                    }
                    var f = new CarbonFactor
                    {
                        Key = key,
                        Designation = ws.Cell(r, 2).GetString().Trim(),
                        Natures = ws.Cell(r, 3).GetString().Trim(),
                        Articles = ws.Cell(r, 4).GetString().Trim(),
                        Keyword = ws.Cell(r, 5).GetString().Trim(),
                        Unit = ws.Cell(r, 6).GetString().Trim(),
                        OutOfScope = YesNo(ws.Cell(r, 8).GetString()),
                        Calculation = ws.Cell(r, 9).GetString().Trim(),
                        Source = ws.Cell(r, 10).GetString().Trim(),
                        Verified = YesNo(ws.Cell(r, 11).GetString()),
                        EnergySource = ws.Cell(r, 13).GetString().Trim(),
                        EnergyVerified = YesNo(ws.Cell(r, 14).GetString())
                    };
                    f.MjPerUnit = Number(ws.Cell(r, EnergyColumn), r, key, "énergie grise", problems);
                    IXLCell v = ws.Cell(r, 7);
                    if (v.DataType == XLDataType.Number)
                    {
                        f.KgPerUnit = (decimal)v.GetDouble();
                    }
                    else if (!v.IsEmpty())
                    {
                        string t = v.GetString().Trim().Replace(" ", string.Empty).Replace(" ", string.Empty).Replace(" ", string.Empty);
                        if (decimal.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d)) f.KgPerUnit = d;
                        else problems?.Add("Ligne " + r + " (" + key + ") : valeur « " + v.GetString() + " » illisible, laissée « sans facteur ».");
                    }
                    if (f.KgPerUnit < 0m)
                    {
                        problems?.Add("Ligne " + r + " (" + key + ") : valeur négative refusée, laissée « sans facteur ».");
                        f.KgPerUnit = null;
                    }
                    if (string.IsNullOrWhiteSpace(f.Natures) && string.IsNullOrWhiteSpace(f.Articles))
                    {
                        problems?.Add("Ligne " + r + " (" + key + ") : ni nature ni code d'article, elle ne s'applique à rien.");
                    }
                    list.Add(f);
                }
            }
            return list;
        }

        /// <summary>Valeur numerique positive d'une cellule ; null si vide ou illisible (signale).</summary>
        private static decimal? Number(IXLCell v, int r, string key, string what, List<string> problems)
        {
            decimal? d = null;
            if (v.DataType == XLDataType.Number) d = (decimal)v.GetDouble();
            else if (!v.IsEmpty())
            {
                string t = v.GetString().Trim().Replace(" ", string.Empty).Replace("\u00A0", string.Empty).Replace("\u202F", string.Empty);
                if (decimal.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal x)) d = x;
                else problems?.Add("Ligne " + r + " (" + key + ") : " + what + " « " + v.GetString() + " » illisible, laissée vide.");
            }
            if (d < 0m)
            {
                problems?.Add("Ligne " + r + " (" + key + ") : " + what + " négative refusée, laissée vide.");
                d = null;
            }
            return d;
        }

        /// <summary>
        /// 0.243.0 : un modele cree avant l'energie grise recoit seulement les trois en-tetes L, M, N (cellules vides).
        /// Rien d'autre n'est change. Faux si le modele a deja ces colonnes ou n'a pas d'en-tete « Clé ».
        /// </summary>
        public static bool AddEnergyColumns(string path)
        {
            using (var wb = new XLWorkbook(path))
            {
                IXLWorksheet ws = wb.Worksheets.FirstOrDefault(w => w.Name == FactorsSheet) ?? wb.Worksheet(1);
                int headerRow = 0;
                for (int r = 1; r <= 10 && headerRow == 0; r++)
                    if (string.Equals(ws.Cell(r, 1).GetString().Trim(), "Clé", StringComparison.OrdinalIgnoreCase)) headerRow = r;
                if (headerRow == 0 || !ws.Cell(headerRow, EnergyColumn).IsEmpty()) return false;
                for (int c = EnergyColumn; c <= FactorHead.Length; c++)
                {
                    ws.Cell(headerRow, c).SetValue(FactorHead[c - 1]);
                    ws.Cell(headerRow, c).Style.Font.Bold = true;
                    ws.Cell(headerRow, c).Style.Font.FontColor = XLColor.White;
                    ws.Cell(headerRow, c).Style.Fill.BackgroundColor = XLColor.FromHtml(Navy);
                    ws.Cell(headerRow, c).Style.Alignment.WrapText = true;
                }
                ws.Column(12).Width = 14; ws.Column(13).Width = 40; ws.Column(14).Width = 12;
                wb.Save();
            }
            return true;
        }

        private static bool YesNo(string s)
        {
            string t = (s ?? string.Empty).Trim().ToLowerInvariant();
            return t == "oui" || t == "o" || t == "yes" || t == "y" || t == "x" || t == "1" || t == "vrai" || t == "true";
        }

        // ------------------------------------------------------------------ rapport
        public static void WriteReport(string path, CarbonResult c, string projectTitle, string factorsOrigin)
        {
            if (c == null || !c.HasData) throw new ArgumentException("Bilan carbone vide : lancez d'abord une analyse.");
            using (var wb = new XLWorkbook())
            {
                wb.Style.Font.FontName = "Calibri";
                wb.Style.Font.FontSize = 10;
                ReadMe(wb.AddWorksheet(ReportSheets[0]), c, projectTitle, factorsOrigin);
                Summary(wb.AddWorksheet(ReportSheets[1]), c, projectTitle);
                Detail(wb.AddWorksheet(ReportSheets[2]), c, projectTitle);
                Missing(wb.AddWorksheet(ReportSheets[3]), c, projectTitle);
                Used(wb.AddWorksheet(ReportSheets[4]), c, projectTitle);
                foreach (IXLWorksheet ws in wb.Worksheets)
                {
                    ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                    ws.PageSetup.FitToPages(1, 0);
                }
                wb.SaveAs(path);
            }
        }

        private static void ReadMe(IXLWorksheet ws, CarbonResult c, string project, string origin)
        {
            Title(ws, "Bilan carbone des matériaux — " + project, 2);
            int r = 3;
            void Line(string label, string value, bool bold = false)
            {
                ws.Cell(r, 1).SetValue(label);
                ws.Cell(r, 2).SetValue(value);
                if (bold) ws.Range(r, 1, r, 2).Style.Font.Bold = true;
                r++;
            }
            Line("Total", T(c.TotalKg) + " t CO2e", true);
            if (c.KgPerM2.HasValue) Line("Par m² de pièces", c.KgPerM2.Value.ToString("#,##0.0", Fr) + " kg CO2e/m² (" + c.FloorAreaM2.Value.ToString("#,##0.0", Fr) + " m² de pièces placées)");
            else Line("Par m² de pièces", "non calculé : aucune pièce placée dans le modèle");
            Line("Facteurs non vérifiés", c.TotalKg > 0m ? (c.UnverifiedKg / c.TotalKg).ToString("0%", Fr) + " du total" : "—");
            Line("Lignes sans facteur", c.NoFactorLines + " (non comptées : voir la feuille « Sans facteur »)");
            Line("Lignes hors bilan", c.OutOfScopeLines + " (terrassements, coffrages…)");
            Line("Facteurs", origin);
            r++;
            foreach (string t in new[]
            {
                "Méthode : quantité de chaque ligne du BOQ × facteur de son ouvrage (kg CO2e par m³, m², kg…). Les quantités sont celles du BOQ : aucune n'est ajoutée.",
                "Périmètre : carbone des matériaux, de l'extraction à la sortie d'usine (modules A1-A3). Transport au chantier, mise en œuvre, vie en œuvre et fin de vie non compris.",
                "Facteurs de départ : valeurs génériques de la base ICE (Circular Ecology / Université de Bath) et hypothèses de conversion (dosages de materiaux.json, masses). " +
                "Elles sont INDICATIVES : vérifiez-les sur la base officielle, ou remplacez-les par les FDES de vos fournisseurs dans le modèle des facteurs.",
                "Une ligne sans facteur n'est jamais comptée à zéro en silence : elle est listée dans « Sans facteur ».",
                "Ce bilan sert à comparer des variantes et à repérer les postes lourds ; il ne remplace pas une étude réglementaire (RE2020, EDGE, LEED…)."
            })
            {
                ws.Cell(r, 1).SetValue(t);
                ws.Range(r, 1, r, 2).Merge().Style.Alignment.WrapText = true;
                ws.Row(r).Height = 30;
                r++;
            }
            ws.Column(1).Width = 26;
            ws.Column(2).Width = 100;
        }

        private static void Summary(IXLWorksheet ws, CarbonResult c, string project)
        {
            Title(ws, "Bilan carbone — " + project, 4);
            int r = 2;
            r = Groups(ws, r + 1, "Par lot", c.ByLot, c.TotalKg);
            r = Groups(ws, r + 2, "Par niveau", c.ByLevel, c.TotalKg);
            r = Groups(ws, r + 2, "Par ouvrage", c.ByFactor, c.TotalKg);
            r += 2;
            string[] head = { "Les 10 lignes les plus émettrices", "Quantité", "Unité", "t CO2e" };
            r = Header(ws, r, head);
            foreach (CarbonLine l in c.Top)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.Line.Code + " — " + l.Line.Designation);
                Num(ws.Cell(r, 2), l.Quantity, "#,##0.00");
                ws.Cell(r, 3).SetValue(l.Line.Unit.Symbol());
                Num(ws.Cell(r, 4), l.Kg.Value / 1000m, "#,##0.000");
            }
            ws.Column(1).Width = 60; ws.Column(2).Width = 14; ws.Column(3).Width = 10; ws.Column(4).Width = 12;
        }

        private static int Groups(IXLWorksheet ws, int r, string title, List<CarbonGroup> groups, decimal total)
        {
            r = Header(ws, r, new[] { title, "t CO2e", "Part", "" });
            foreach (CarbonGroup g in groups)
            {
                r++;
                ws.Cell(r, 1).SetValue(g.Label);
                Num(ws.Cell(r, 2), g.Kg / 1000m, "#,##0.000");
                Num(ws.Cell(r, 3), g.Share, "0.0%");
                ws.Cell(r, 4).SetValue(new string('█', (int)Math.Round(g.Share * 30m)));
                ws.Cell(r, 4).Style.Font.FontColor = XLColor.FromHtml(Green);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 2), total / 1000m, "#,##0.000");
            Fill(ws, r, 4, TotalFill, true);
            return r;
        }

        private static void Detail(IXLWorksheet ws, CarbonResult c, string project)
        {
            string[] head = { "Lot", "Code", "Désignation", "Nature", "Quantité", "Unité", "Facteur", "kg CO2e / unité", "kg CO2e", "État" };
            Title(ws, "Détail ligne par ligne — " + project, head.Length);
            int r = Header(ws, 3, head);
            foreach (CarbonLine l in c.Lines)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.LotCode);
                ws.Cell(r, 2).SetValue(l.Line.Code);
                ws.Cell(r, 3).SetValue(l.Line.Designation);
                ws.Cell(r, 4).SetValue(l.Nature);
                Num(ws.Cell(r, 5), l.Quantity, "#,##0.00");
                ws.Cell(r, 6).SetValue(l.Line.Unit.Symbol());
                ws.Cell(r, 7).SetValue(l.Factor?.Designation ?? "—");
                if (l.Factor?.KgPerUnit != null && !l.Factor.OutOfScope) Num(ws.Cell(r, 8), l.Factor.KgPerUnit.Value, "#,##0.000");
                if (l.Kg.HasValue) Num(ws.Cell(r, 9), l.Kg.Value, Kg);
                ws.Cell(r, 10).SetValue(l.StateText);
                if (l.State == CarbonState.NoFactor) ws.Cell(r, 10).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 9), c.TotalKg, Kg);
            Fill(ws, r, head.Length, TotalFill, true);
            ws.Column(1).Width = 6; ws.Column(2).Width = 10; ws.Column(3).Width = 50; ws.Column(4).Width = 16; ws.Column(5).Width = 12;
            ws.Column(6).Width = 7; ws.Column(7).Width = 40; ws.Column(8).Width = 12; ws.Column(9).Width = 13; ws.Column(10).Width = 26;
            ws.SheetView.FreezeRows(3);
            ws.Range(3, 1, r - 1, head.Length).SetAutoFilter();
        }

        private static void Missing(IXLWorksheet ws, CarbonResult c, string project)
        {
            string[] head = { "Lot", "Code", "Désignation", "Nature", "Quantité", "Unité", "À faire" };
            Title(ws, "Lignes sans facteur — " + project, head.Length);
            int r = Header(ws, 3, head);
            var missing = c.Lines.Where(l => l.State == CarbonState.NoFactor).ToList();
            if (missing.Count == 0) ws.Cell(++r, 1).SetValue("Toutes les lignes ont un facteur (ou sont hors bilan).");
            foreach (CarbonLine l in missing)
            {
                r++;
                ws.Cell(r, 1).SetValue(l.LotCode);
                ws.Cell(r, 2).SetValue(l.Line.Code);
                ws.Cell(r, 3).SetValue(l.Line.Designation);
                ws.Cell(r, 4).SetValue(l.Nature);
                Num(ws.Cell(r, 5), l.Quantity, "#,##0.00");
                ws.Cell(r, 6).SetValue(l.Line.Unit.Symbol());
                ws.Cell(r, 7).SetValue(l.Factor != null
                    ? "Renseigner « kg CO2e / unité » de la clé " + l.Factor.Key
                    : "Ajouter une ligne au modèle : code d'article " + l.Line.Code + " (ou nature " + l.Nature + "), unité " + l.Line.Unit.Symbol());
            }
            ws.Column(3).Width = 50; ws.Column(4).Width = 16; ws.Column(7).Width = 70;
        }

        private static void Used(IXLWorksheet ws, CarbonResult c, string project)
        {
            string[] head = { "Clé", "Désignation", "Unité", "kg CO2e / unité", "Calcul", "Source", "Vérifié", "t CO2e" };
            Title(ws, "Facteurs utilisés — " + project, head.Length);
            int r = Header(ws, 3, head);
            foreach (var g in c.Lines.Where(l => l.Factor != null && l.State == CarbonState.Counted).GroupBy(l => l.Factor.Key).OrderByDescending(g => g.Sum(l => l.Kg.Value)))
            {
                CarbonFactor f = g.First().Factor;
                r++;
                ws.Cell(r, 1).SetValue(f.Key);
                ws.Cell(r, 2).SetValue(f.Designation);
                ws.Cell(r, 3).SetValue(f.Unit);
                Num(ws.Cell(r, 4), f.KgPerUnit.Value, "#,##0.000");
                ws.Cell(r, 5).SetValue(f.Calculation);
                ws.Cell(r, 6).SetValue(f.Source);
                ws.Cell(r, 7).SetValue(f.Verified ? "Oui" : "Non");
                if (!f.Verified) ws.Cell(r, 7).Style.Font.FontColor = XLColor.FromHtml(Warn);
                Num(ws.Cell(r, 8), g.Sum(l => l.Kg.Value) / 1000m, "#,##0.000");
            }
            ws.Column(2).Width = 40; ws.Column(5).Width = 70; ws.Column(6).Width = 50;
        }

        private static string T(decimal kg) => (kg / 1000m).ToString("#,##0.0", Fr);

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
