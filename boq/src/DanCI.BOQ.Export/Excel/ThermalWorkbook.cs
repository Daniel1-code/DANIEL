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
        public const string LambdaSheet = "Matériaux λ";
        public const string PsiSheet = "Ponts thermiques";
        public static readonly string[] ReportSheets = { "Lisez-moi", "Bilan", "Par type", "Détail", "Sans U", "Ponts et air", "Apports solaires" };

        private static readonly string[] UHead =
        {
            "Clé", "Paroi", "Type Revit", "Surface du modèle (m²)", "U de Revit (W/m².K)", "U saisi (W/m².K)", "Source du U", "Vérifié (Oui/Non)",
            "U calculé par les couches (W/m².K)", "g de Revit (fenêtres)", "g saisi (fenêtres, 0 à 1)"
        };
        public const int GUserColumn = 11;

        private static readonly string[] LambdaHead =
        {
            "Matériau Revit", "λ de Revit (W/m.K)", "Reconnu comme", "λ normalisé (W/m.K)", "Source de la valeur normalisée", "λ saisi (W/m.K)", "Source du λ saisi", "Vérifié (Oui/Non)"
        };

        private static readonly string[] PsiHead = { "Liaison", "Longueur mesurée (m)", "Comment", "ψ saisi (W/m.K)", "Source du ψ", "Vérifié (Oui/Non)" };
        public const int UUserColumn = 6;

        private static readonly string[] ClimateLabels =
        {
            "Lieu du site", "Degrés-jours annuels (K.jour)", "Température intérieure (°C)", "Température extérieure de base (°C)",
            "Mode (Chauffage ou Climatisation)", "Renouvellement d'air (volumes/heure)", "Facteur d'ombrage des vitrages (0 à 1)",
            "Apports internes (W/m² de pièces)", "Durée de la période (jours)", "Inertie du bâtiment (classe)"
        };
        private const string IrradiationPrefix = "Ensoleillement ";
        private const string IrradiationSuffix = " (kWh/m² sur la période)";

        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
        private const string Navy = "#16324F";
        private const string Blue = "#2F7FC1";
        private const string Input = "#FFF7D6";
        private const string TotalFill = "#EEF3F8";
        private const string Warn = "#B4232A";

        // ------------------------------------------------------------------ modele des U + climat
        public static void WriteUValues(string path, IReadOnlyList<UValue> values, ClimateInput climate) =>
            WriteUValues(path, values, null, null, null, climate);

        /// <summary>0.245.0 : U, λ des materiaux, ponts thermiques (longueurs de la maquette) et climat.</summary>
        public static void WriteUValues(string path, IReadOnlyList<UValue> values, IReadOnlyList<MaterialLambda> lambdas,
            IReadOnlyList<ThermalJunction> junctions, IReadOnlyList<JunctionPsi> psis, ClimateInput climate)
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
                    if (u.ULayers.HasValue) Num(ws.Cell(r, 9), u.ULayers.Value, "0.000");
                    bool glazing = u.Kind == EnvelopeKind.Window;
                    if (glazing)
                    {
                        if (u.GRevit.HasValue) Num(ws.Cell(r, 10), u.GRevit.Value, "0.00"); else ws.Cell(r, 10).SetValue("—");
                        if (u.GUser.HasValue) Num(ws.Cell(r, GUserColumn), u.GUser.Value, "0.00");
                        ws.Cell(r, GUserColumn).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                    }
                }
                ws.Column(9).Width = 16; ws.Column(10).Width = 12; ws.Column(11).Width = 14;
                ws.Column(1).Width = 40; ws.Column(2).Width = 18; ws.Column(3).Width = 44; ws.Column(4).Width = 14;
                ws.Column(5).Width = 14; ws.Column(6).Width = 14; ws.Column(7).Width = 40; ws.Column(8).Width = 12;
                ws.Column(1).Style.Font.FontColor = XLColor.FromHtml("#7A8794");
                ws.SheetView.FreezeRows(3);

                // Materiaux : λ de Revit, valeur normalisee de depart (a verifier), λ saisi (prioritaire).
                IXLWorksheet lw = wb.AddWorksheet(LambdaSheet);
                Title(lw, "Conductivité thermique λ des matériaux des parois", LambdaHead.Length);
                lw.Cell(2, 1).SetValue("Sert à calculer le U des murs, toitures et sols à partir de leurs couches quand le type Revit n'a pas de U. λ retenu : « λ saisi » (cellules jaunes) s'il est rempli, sinon le λ du matériau Revit, sinon la valeur normalisée de départ (EN ISO 10456 ou valeur courante, À VÉRIFIER sur la fiche du produit). Lame d'air : R = 0,18 m².K/W.");
                lw.Range(2, 1, 2, LambdaHead.Length).Merge().Style.Alignment.WrapText = true;
                lw.Row(2).Height = 42;
                int lr = Header(lw, 3, LambdaHead);
                foreach (MaterialLambda m in lambdas ?? new MaterialLambda[0])
                {
                    lr++;
                    lw.Cell(lr, 1).SetValue(m.Name);
                    if (m.LambdaRevit.HasValue) Num(lw.Cell(lr, 2), m.LambdaRevit.Value, "0.000"); else lw.Cell(lr, 2).SetValue("—");
                    lw.Cell(lr, 3).SetValue(m.IsAirGap ? "Lame d'air (R = 0,18)" : string.IsNullOrEmpty(m.DefaultLabel) ? "non reconnu : λ à saisir" : m.DefaultLabel);
                    if (!m.IsAirGap && string.IsNullOrEmpty(m.DefaultLabel) && !m.LambdaRevit.HasValue) lw.Cell(lr, 3).Style.Font.FontColor = XLColor.FromHtml(Warn);
                    if (m.LambdaDefault.HasValue) Num(lw.Cell(lr, 4), m.LambdaDefault.Value, "0.000");
                    lw.Cell(lr, 5).SetValue(m.IsAirGap ? ThermalLambdas.Iso6946 : m.DefaultSource);
                    if (m.LambdaUser.HasValue) Num(lw.Cell(lr, 6), m.LambdaUser.Value, "0.000");
                    lw.Cell(lr, 6).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                    lw.Cell(lr, 7).SetValue(m.Source ?? string.Empty);
                    lw.Cell(lr, 8).SetValue(m.Verified ? "Oui" : "Non");
                }
                lw.Column(1).Width = 40; lw.Column(2).Width = 12; lw.Column(3).Width = 34; lw.Column(4).Width = 12; lw.Column(5).Width = 56;
                lw.Column(6).Width = 12; lw.Column(7).Width = 36; lw.Column(8).Width = 12;
                lw.SheetView.FreezeRows(3);

                // Ponts thermiques : longueurs mesurees, ψ a saisir (aucune valeur de depart).
                IXLWorksheet pw = wb.AddWorksheet(PsiSheet);
                Title(pw, "Ponts thermiques linéiques", PsiHead.Length);
                pw.Cell(2, 1).SetValue("DanCI mesure les longueurs dans la maquette. Saisissez ψ (W/m.K) pour chaque liaison (catalogue de ponts thermiques, EN ISO 14683, bureau d'études). Sans ψ, la liaison n'est pas comptée.");
                pw.Range(2, 1, 2, PsiHead.Length).Merge().Style.Alignment.WrapText = true;
                pw.Row(2).Height = 30;
                int pr = Header(pw, 3, PsiHead);
                var lengths = (junctions ?? new ThermalJunction[0]).GroupBy(j => j.Kind).ToDictionary(g => g.Key, g => g.ToList());
                var psiByKind = (psis ?? new JunctionPsi[0]).GroupBy(p => p.Kind).ToDictionary(g => g.Key, g => g.First());
                foreach (JunctionKind k in Enum.GetValues(typeof(JunctionKind)))
                {
                    pr++;
                    pw.Cell(pr, 1).SetValue(HeatLoss.JunctionLabel(k));
                    if (lengths.TryGetValue(k, out List<ThermalJunction> js))
                    {
                        Num(pw.Cell(pr, 2), (decimal)Math.Round(js.Sum(j => j.LengthM), 1), "#,##0.0");
                        pw.Cell(pr, 3).SetValue(string.Join(" ; ", js.Select(j => j.Source).Distinct()));
                    }
                    else
                    {
                        pw.Cell(pr, 2).SetValue(0);
                        pw.Cell(pr, 3).SetValue("aucune longueur trouvée dans la maquette");
                    }
                    if (psiByKind.TryGetValue(k, out JunctionPsi p))
                    {
                        if (p.PsiUser.HasValue) Num(pw.Cell(pr, 4), p.PsiUser.Value, "0.000");
                        pw.Cell(pr, 5).SetValue(p.Source ?? string.Empty);
                        pw.Cell(pr, 6).SetValue(p.Verified ? "Oui" : "Non");
                    }
                    else pw.Cell(pr, 6).SetValue("Non");
                    pw.Cell(pr, 4).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                }
                pw.Column(1).Width = 42; pw.Column(2).Width = 14; pw.Column(3).Width = 60; pw.Column(4).Width = 12; pw.Column(5).Width = 36; pw.Column(6).Width = 12;

                IXLWorksheet c = wb.AddWorksheet(ClimateSheet);
                Title(c, "Climat du site (à saisir)", 3);
                c.Cell(2, 1).SetValue("DanCI ne fournit aucune donnée climatique : saisissez les valeurs de votre site (station météo, réglementation locale, bureau d'études). Degrés-jours de chauffage OU de climatisation selon le climat.");
                c.Range(2, 1, 2, 3).Merge().Style.Alignment.WrapText = true;
                c.Row(2).Height = 40;
                object[] v = { climate?.Site, climate?.DegreeDays, climate?.IndoorC, climate?.OutdoorBaseC,
                               climate == null ? null : climate.Cooling ? "Climatisation" : "Chauffage", climate?.AirChangesPerHour, climate?.ShadingFactor,
                               climate?.InternalGainsWPerM2, climate?.SeasonDays, climate?.InertiaClass };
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
                c.Cell(8, 3).SetValue("« Chauffage » : les apports solaires réduisent le besoin. « Climatisation » : ils l'augmentent (et les degrés-jours sont ceux de climatisation).");
                c.Cell(9, 3).SetValue("Volumes d'air renouvelés par heure (ventilation et infiltrations), selon votre réglementation ou votre bureau d'études. Volume = celui des pièces placées.");
                c.Cell(10, 3).SetValue("Part du soleil qui atteint les vitrages (1 = aucun masque, 0 = tout masqué). Vide = 1.");
                c.Cell(11, 3).SetValue("Chaleur moyenne dégagée par les occupants, appareils et éclairage, en W par m² de pièces, selon l'usage (bureau d'études, réglementation). Vide = non comptés.");
                c.Cell(12, 3).SetValue("Nombre de jours de la période de chauffage (ou de climatisation), pour les apports internes. Vide = apports internes non comptés.");
                c.Cell(13, 3).SetValue("Choisissez : " + string.Join(", ", HeatLoss.InertiaClasses.Select(k => k.Name)) +
                                       " (EN ISO 13790). Sert au taux d'utilisation des apports en chauffage. Vide = tous les apports sont déduits (η = 1).");
                c.Cell(13, 2).CreateDataValidation().List("\"" + string.Join(",", HeatLoss.InertiaClasses.Select(k => k.Name)) + "\"", true);
                for (int i = 0; i < HeatLoss.Orientations.Length; i++)
                {
                    int row = 4 + ClimateLabels.Length + i;
                    c.Cell(row, 1).SetValue(IrradiationPrefix + HeatLoss.Orientations[i] + IrradiationSuffix);
                    c.Cell(row, 1).Style.Font.Bold = true;
                    if (climate != null && climate.Irradiation.TryGetValue(HeatLoss.Orientations[i], out decimal? irr) && irr.HasValue) Num(c.Cell(row, 2), irr.Value, "#,##0");
                    c.Cell(row, 2).Style.Fill.BackgroundColor = XLColor.FromHtml(Input);
                    c.Cell(row, 3).SetValue(i == 0 ? "Énergie solaire reçue par un vitrage vertical orienté ainsi, sur la période de chauffage (ou de climatisation) : station météo, atlas solaire, bureau d'études." : string.Empty);
                }
                c.Column(1).Width = 36; c.Column(2).Width = 16; c.Column(3).Width = 90;
                wb.SaveAs(path);
            }
        }

        public static List<UValue> ReadUValues(string path, List<string> problems, out ClimateInput climate) =>
            ReadUValues(path, problems, out climate, out _, out _);

        public static List<UValue> ReadUValues(string path, List<string> problems, out ClimateInput climate,
            out List<MaterialLambda> lambdas, out List<JunctionPsi> psis)
        {
            var result = new List<UValue>();
            climate = new ClimateInput();
            lambdas = new List<MaterialLambda>();
            psis = new List<JunctionPsi>();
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
                    decimal? g = Number(ws.Cell(r, GUserColumn), r, key, "g saisi", problems);
                    if (g > 1m || g == 0m) { problems?.Add("Ligne " + r + " (" + key + ") : g doit être entre 0 et 1, laissé vide."); g = null; }
                    result.Add(new UValue
                    {
                        Key = key, Kind = k, TypeName = type,
                        URevit = ws.Cell(r, 5).DataType == XLDataType.Number ? (decimal)ws.Cell(r, 5).GetDouble() : (decimal?)null,
                        UUser = user,
                        Source = ws.Cell(r, 7).GetString().Trim(),
                        Verified = YesNo(ws.Cell(r, 8).GetString()),
                        GUser = g
                    });
                }
                IXLWorksheet lw = wb.Worksheets.FirstOrDefault(w => w.Name == LambdaSheet);
                if (lw != null)
                {
                    int lastL = lw.LastRowUsed()?.RowNumber() ?? 3;
                    for (int r = 4; r <= lastL; r++)
                    {
                        string name = lw.Cell(r, 1).GetString().Trim();
                        if (name.Length == 0) continue;
                        decimal? lu = Number(lw.Cell(r, 6), r, name, "λ saisi", problems);
                        if (lu == 0m) { problems?.Add("Matériaux λ ligne " + r + " (" + name + ") : λ = 0 refusé, laissé vide."); lu = null; }
                        lambdas.Add(new MaterialLambda
                        {
                            Name = name, LambdaUser = lu, Source = lw.Cell(r, 7).GetString().Trim(), Verified = YesNo(lw.Cell(r, 8).GetString()),
                            LambdaRevit = lw.Cell(r, 2).DataType == XLDataType.Number ? (decimal)lw.Cell(r, 2).GetDouble() : (decimal?)null
                        });
                    }
                }
                IXLWorksheet pw = wb.Worksheets.FirstOrDefault(w => w.Name == PsiSheet);
                if (pw != null)
                {
                    for (int r = 4; r <= 12; r++)
                    {
                        if (!HeatLoss.TryParseJunction(pw.Cell(r, 1).GetString(), out JunctionKind k)) continue;
                        psis.Add(new JunctionPsi
                        {
                            Kind = k, PsiUser = Number(pw.Cell(r, 4), r, HeatLoss.JunctionLabel(k), "ψ saisi", problems),
                            Source = pw.Cell(r, 5).GetString().Trim(), Verified = YesNo(pw.Cell(r, 6).GetString())
                        });
                    }
                }
                IXLWorksheet c = wb.Worksheets.FirstOrDefault(w => w.Name == ClimateSheet);
                if (c != null)
                {
                    for (int r = 3; r <= 30; r++)
                    {
                        string label = c.Cell(r, 1).GetString().Trim();
                        if (label == ClimateLabels[0]) climate.Site = c.Cell(r, 2).GetString().Trim();
                        else if (label == ClimateLabels[1]) climate.DegreeDays = Positive(Number(c.Cell(r, 2), r, ClimateSheet, "degrés-jours", problems, true), r, problems);
                        else if (label == ClimateLabels[2]) climate.IndoorC = Number(c.Cell(r, 2), r, ClimateSheet, "température intérieure", problems, true);
                        else if (label == ClimateLabels[3]) climate.OutdoorBaseC = Number(c.Cell(r, 2), r, ClimateSheet, "température extérieure", problems, true);
                        else if (label == ClimateLabels[4]) climate.Cooling = c.Cell(r, 2).GetString().Trim().StartsWith("clim", StringComparison.OrdinalIgnoreCase)
                                                                            || c.Cell(r, 2).GetString().Trim().StartsWith("cool", StringComparison.OrdinalIgnoreCase);
                        else if (label == ClimateLabels[5]) climate.AirChangesPerHour = Number(c.Cell(r, 2), r, ClimateSheet, "renouvellement d'air", problems);
                        else if (label == ClimateLabels[6])
                        {
                            decimal? f = Number(c.Cell(r, 2), r, ClimateSheet, "facteur d'ombrage", problems);
                            if (f > 1m) { problems?.Add("Climat ligne " + r + " : facteur d'ombrage > 1 refusé, laissé vide."); f = null; }
                            climate.ShadingFactor = f;
                        }
                        else if (label == ClimateLabels[7]) climate.InternalGainsWPerM2 = Number(c.Cell(r, 2), r, ClimateSheet, "apports internes", problems);
                        else if (label == ClimateLabels[8]) climate.SeasonDays = Number(c.Cell(r, 2), r, ClimateSheet, "durée de la période", problems);
                        else if (label == ClimateLabels[9])
                        {
                            string k = c.Cell(r, 2).GetString().Trim();
                            if (k.Length > 0 && !HeatLoss.InertiaCmOf(k).HasValue) problems?.Add("Climat ligne " + r + " : inertie « " + k + " » inconnue, laissée vide.");
                            else climate.InertiaClass = k;
                        }
                        else if (label.StartsWith(IrradiationPrefix, StringComparison.Ordinal))
                        {
                            string o = label.Substring(IrradiationPrefix.Length).Replace(IrradiationSuffix, string.Empty).Trim();
                            if (HeatLoss.Orientations.Contains(o)) climate.Irradiation[o] = Number(c.Cell(r, 2), r, ClimateSheet, "ensoleillement " + o, problems);
                        }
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
                BridgesAndAir(wb.AddWorksheet(ReportSheets[5]), h, projectTitle);
                SolarSheet(wb.AddWorksheet(ReportSheets[6]), h, projectTitle);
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
            Line("Coefficient H total", h.TotalWPerK.ToString("#,##0.0", Fr) + " W/K", true);
            Line("   dont parois (U × surface)", h.TransmissionWPerK.ToString("#,##0.0", Fr) + " W/K");
            Line("   dont ponts thermiques (ψ × longueur)", h.Junctions.Count == 0 ? "aucune liaison mesurée"
                : h.BridgesWPerK.ToString("#,##0.0", Fr) + " W/K" + (h.MissingPsi > 0 ? " (" + h.MissingPsi + " liaison(s) sans ψ, non comptée(s))" : string.Empty));
            Line("   dont renouvellement d'air", h.AirWPerK.HasValue
                ? h.AirWPerK.Value.ToString("#,##0.0", Fr) + " W/K (0,34 × " + h.Climate.AirChangesPerHour.Value.ToString("0.##", Fr) + " vol/h × " + h.VolumeM3.Value.ToString("#,##0", Fr) + " m³)"
                : "non compté : " + (h.VolumeM3 > 0 ? "taux de renouvellement d'air non saisi (feuille « Climat »)" : "volume des pièces inconnu"));
            Line("Énergie annuelle", h.KWhPerYear.HasValue
                ? h.KWhPerYear.Value.ToString("#,##0", Fr) + " kWh/an (" + h.Climate.DegreeDays.Value.ToString("#,##0", Fr) + " degrés-jours" + (string.IsNullOrWhiteSpace(h.Climate.Site) ? "" : ", " + h.Climate.Site) + ")"
                : "non calculée : degrés-jours du site non saisis (feuille « Climat » du modèle des U)");
            Line("Apports solaires (vitrages)", h.SolarKWh.HasValue
                ? h.SolarKWh.Value.ToString("#,##0", Fr) + " kWh sur la période" + (h.Climate.ShadingFactor.HasValue ? string.Empty : " (aucun masque : facteur d'ombrage vide = 1)")
                : "non calculés : ensoleillement par orientation non saisi (feuille « Climat ») ou facteur g manquant");
            Line("Apports internes", h.InternalKWh.HasValue
                ? h.InternalKWh.Value.ToString("#,##0", Fr) + " kWh sur la période (" + h.Climate.InternalGainsWPerM2.Value.ToString("0.#", Fr) + " W/m² × " +
                  h.FloorAreaM2.Value.ToString("#,##0", Fr) + " m² × " + h.Climate.SeasonDays.Value.ToString("0", Fr) + " jours)"
                : "non comptés : " + h.InternalMissing);
            Line("Taux d'utilisation des apports η", h.Climate.Cooling ? "sans objet en climatisation"
                : h.Utilization.HasValue ? h.Utilization.Value.ToString("0.00", Fr) + " (inertie « " + h.Climate.InertiaClass + " », constante de temps " + h.TimeConstantH.Value.ToString("#,##0", Fr) + " h)"
                : "non appliqué (η = 1) : " + (string.IsNullOrWhiteSpace(h.Climate.InertiaClass) ? "inertie non choisie (feuille « Climat »)" : !h.TimeConstantH.HasValue ? "surface des pièces ou H inconnu" : "aucun apport ou aucune perte"));
            Line(h.Climate.Cooling ? "Besoin de climatisation estimé" : "Besoin de chauffage estimé", h.NeedKWh.HasValue
                ? h.NeedKWh.Value.ToString("#,##0", Fr) + " kWh/an (" + (h.Climate.Cooling ? "échanges + apports" : h.Utilization.HasValue ? "pertes − η × apports" : "pertes − apports") + ", méthode simplifiée)"
                : "non calculé : degrés-jours non saisis", true);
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
                "Méthode : H = Σ U × A (parois) + Σ ψ × L (ponts thermiques) + 0,34 × n × V (air). Parois lues dans la maquette : murs de fonction « Extérieur », murs-rideaux extérieurs, toitures, planchers du niveau le plus bas, fenêtres et portes posées dans un mur extérieur.",
                "U = valeur saisie par vous (prioritaire), sinon U du type Revit, sinon U calculé par DanCI à partir des couches du type : 1 / (Rsi + Σ épaisseur/λ + Rse), EN ISO 6946. λ : saisi, sinon celui du matériau Revit, sinon valeur normalisée de départ À VÉRIFIER. Sans U, la paroi n'est pas comptée.",
                "Ponts thermiques : longueurs mesurées dans la maquette × ψ saisi par vous. Air : taux saisi × volume des pièces placées. Apports solaires : surface × g × facteur d'ombrage × ensoleillement saisi pour l'orientation de la fenêtre (nord géographique du projet).",
                "Énergie annuelle = H × degrés-jours × 24 / 1000. Apports = solaires + internes (W/m² saisi × m² de pièces × jours × 24 / 1000). Besoin = pertes − η × apports (chauffage) ou échanges + apports (climatisation). η (EN ISO 13790) : a = 1 + τ/15 h, τ = Cm × m² / 3600 / H, γ = apports / pertes, η = (1 − γ^a) / (1 − γ^(a+1)) ; Cm normalisé de la classe d'inertie choisie. Puissance de pointe = H × (température intérieure − température extérieure de base).",
                "Non compris : rendement des équipements, calcul mois par mois (η est appliqué à la période entière). Méthode simplifiée, proche d'un calcul mensuel EN ISO 13790 sans en être un : ordre de grandeur et comparaison de variantes, pas un justificatif réglementaire (qui exige le logiciel et la méthode officiels de votre pays).",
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
            string[] head = { "Id Revit", "Paroi", "Type Revit", "Niveau", "Surface (m²)", "Surface obtenue par", "U (W/m².K)", "H (W/K)", "État", "Calcul du U" };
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
                ws.Cell(r, 10).SetValue(l.UDetail ?? string.Empty);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            Num(ws.Cell(r, 8), h.TotalWPerK, "#,##0.00");
            Fill(ws, r, head.Length, TotalFill, true);
            ws.Column(2).Width = 18; ws.Column(3).Width = 44; ws.Column(4).Width = 16; ws.Column(6).Width = 30; ws.Column(9).Width = 22; ws.Column(10).Width = 90;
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

        private static void BridgesAndAir(IXLWorksheet ws, HeatLossResult h, string project)
        {
            string[] head = { "Liaison", "Longueur (m)", "ψ (W/m.K)", "H (W/K)", "Mesure", "État" };
            Title(ws, "Ponts thermiques et renouvellement d'air — " + project, head.Length);
            int r = Header(ws, 3, head);
            if (h.Junctions.Count == 0) ws.Cell(++r, 1).SetValue("Aucune liaison mesurée dans la maquette.");
            foreach (JunctionLine j in h.Junctions)
            {
                r++;
                ws.Cell(r, 1).SetValue(HeatLoss.JunctionLabel(j.Kind));
                Num(ws.Cell(r, 2), j.LengthM, "#,##0.0");
                if (j.Psi.HasValue) Num(ws.Cell(r, 3), j.Psi.Value, "0.000");
                if (j.WPerK.HasValue) Num(ws.Cell(r, 4), j.WPerK.Value, "#,##0.0");
                ws.Cell(r, 5).SetValue(j.Source);
                ws.Cell(r, 6).SetValue(j.WPerK.HasValue ? (j.Verified ? "ψ saisi, vérifié" : "ψ saisi, à vérifier") : "Sans ψ : non compté");
                if (!j.WPerK.HasValue) ws.Cell(r, 6).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total ponts thermiques");
            Num(ws.Cell(r, 4), h.BridgesWPerK, "#,##0.0");
            Fill(ws, r, head.Length, TotalFill, true);
            r += 2;
            ws.Cell(r, 1).SetValue("Renouvellement d'air");
            ws.Cell(r, 1).Style.Font.Bold = true;
            ws.Cell(++r, 1).SetValue("Volume");
            ws.Cell(r, 2).SetValue(h.VolumeM3 > 0 ? h.VolumeM3.Value.ToString("#,##0.0", Fr) + " m³ (" + h.VolumeSource + ")" : "inconnu (aucune pièce placée)");
            ws.Cell(++r, 1).SetValue("Taux saisi");
            ws.Cell(r, 2).SetValue(h.Climate.AirChangesPerHour.HasValue ? h.Climate.AirChangesPerHour.Value.ToString("0.##", Fr) + " vol/h" : "non saisi");
            ws.Cell(++r, 1).SetValue("H air = 0,34 × n × V");
            ws.Cell(r, 2).SetValue(h.AirWPerK.HasValue ? h.AirWPerK.Value.ToString("#,##0.0", Fr) + " W/K" : "non compté");
            ws.Column(1).Width = 42; ws.Column(2).Width = 40; ws.Column(5).Width = 60; ws.Column(6).Width = 24;
        }

        private static void SolarSheet(IXLWorksheet ws, HeatLossResult h, string project)
        {
            string[] head = { "Id Revit", "Fenêtre", "Niveau", "Orientation", "Surface (m²)", "g", "Origine de g", "Ensoleillement (kWh/m²)", "Apports (kWh)", "Manque" };
            Title(ws, "Apports solaires par les fenêtres — " + project, head.Length);
            ws.Cell(2, 1).SetValue("Apports = surface × g × facteur d'ombrage (" + (h.Climate.ShadingFactor.HasValue ? h.Climate.ShadingFactor.Value.ToString("0.##", Fr) : "vide = 1") +
                                   ") × ensoleillement de l'orientation. Orientation : face extérieure du mur hôte, par rapport au nord géographique du projet (Gérer > Emplacement).");
            ws.Range(2, 1, 2, head.Length).Merge().Style.Alignment.WrapText = true;
            ws.Row(2).Height = 28;
            int r = Header(ws, 3, head);
            if (h.Solar.Count == 0) ws.Cell(++r, 1).SetValue("Aucune fenêtre dans un mur extérieur.");
            foreach (SolarLine sl in h.Solar)
            {
                r++;
                ws.Cell(r, 1).SetValue(sl.Item.ElementId);
                ws.Cell(r, 2).SetValue(sl.Item.TypeName);
                ws.Cell(r, 3).SetValue(sl.Item.Level);
                ws.Cell(r, 4).SetValue(sl.Orientation.Length > 0 ? sl.Orientation + " (" + sl.Item.AzimuthDeg.Value.ToString("0", Fr) + "°)" : "—");
                Num(ws.Cell(r, 5), sl.AreaM2, "#,##0.00");
                if (sl.G.HasValue) Num(ws.Cell(r, 6), sl.G.Value, "0.00");
                ws.Cell(r, 7).SetValue(sl.GOrigin);
                if (sl.Irradiation.HasValue) Num(ws.Cell(r, 8), sl.Irradiation.Value, "#,##0");
                if (sl.KWh.HasValue) Num(ws.Cell(r, 9), sl.KWh.Value, "#,##0.0");
                ws.Cell(r, 10).SetValue(sl.Missing);
                if (sl.Missing.Length > 0) ws.Cell(r, 10).Style.Font.FontColor = XLColor.FromHtml(Warn);
            }
            r++;
            ws.Cell(r, 1).SetValue("Total");
            if (h.SolarKWh.HasValue) Num(ws.Cell(r, 9), h.SolarKWh.Value, "#,##0");
            Fill(ws, r, head.Length, TotalFill, true);
            ws.Column(2).Width = 40; ws.Column(3).Width = 14; ws.Column(4).Width = 18; ws.Column(7).Width = 12; ws.Column(10).Width = 30;
            ws.SheetView.FreezeRows(3);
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
