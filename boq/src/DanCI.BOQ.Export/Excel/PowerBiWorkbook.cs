using System;
using System.Collections.Generic;
using System.Linq;
using ClosedXML.Excel;
using DanCI.BOQ.Core;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Export.Excel
{
    /// <summary>
    /// Classeur pour Power BI (et tout outil d'analyse) : une feuille = un tableau Excel nomme, sans
    /// mise en page, sans formule, une ligne d'en-tete, des nombres en nombres. Power BI Desktop le lit
    /// par « Obtenir les donnees > Classeur Excel » et relie les tableaux par leurs colonnes communes.
    ///
    /// AUCUN chiffre nouveau : tout vient du BOQ calcule. Le tableau des montants par niveau reprend la
    /// repartition de la feuille « BOQ par niveau » (LevelBreakdown) : sa somme redonne exactement le
    /// total des travaux.
    ///
    /// Schema en etoile, sans chemin ambigu :
    ///   T_Lots (Code lot) 1 — n T_Articles (Cle ligne) 1 — n T_Montants_niveau  n — 1 T_Niveaux (Niveau)
    ///                                                  1 — n T_Elements         n — 1 T_Niveaux (Niveau)
    /// </summary>
    public static class PowerBiWorkbook
    {
        public static readonly string[] TableNames =
            { "T_Projet", "T_Lots", "T_Articles", "T_Niveaux", "T_Montants_niveau", "T_Elements", "T_Pied_devis", "T_Anomalies" };

        public static void Write(ExportContext ctx, string path)
        {
            if (ctx?.Boq == null) throw new ArgumentException("Aucun BOQ calculé.");
            BoqResult boq = ctx.Boq;
            string currency = boq.Currency.ToString();
            List<LevelBlock> blocks = LevelBreakdown.Build(boq, ctx.LevelOrder, null, null, null,
                LevelBreakdown.GroundLevel(ctx.LevelOrder, ctx.Configuration?.Extraction));

            // Cle numerique stable de chaque ligne du BOQ (ordre du devis).
            var keys = new Dictionary<BoqLine, int>();
            foreach (BoqLine l in boq.AllLines) if (!keys.ContainsKey(l)) keys[l] = keys.Count + 1;

            using (var wb = new XLWorkbook())
            {
                ReadMe(wb.AddWorksheet("Lisez-moi"), ctx);

                // Projet : une seule ligne, les totaux du devis.
                AddTable(wb, "Projet", "T_Projet",
                    new[] { "Projet", "Numéro", "Client", "Lieu", "Devise", "Date export", "Version DanCI", "Total travaux HT", "Total HT",
                            "TVA (%)", "TVA", "Total TTC", "Devise secondaire", "Total TTC devise secondaire", "Indice de fiabilité",
                            "Montant mesuré", "Montant estimé", "Montant forfaits", "Totaux complets", "Empreinte métré" },
                    new[]
                    {
                        new object[]
                        {
                            ctx.ProjectTitle, ctx.Project?.Number, ctx.Project?.Client, ctx.Project?.Location, currency, ctx.GeneratedAt,
                            ProductInfo.ApplicationVersion, boq.WorksTotal, boq.TotalExcludingVat, boq.VatPercent, boq.Vat, boq.TotalIncludingVat,
                            boq.SecondaryCurrency?.ToString(), boq.TotalIncludingVatSecondary, boq.ReliabilityIndex,
                            boq.MeasuredAmount, boq.EstimatedAmount, boq.ManualAmount, YesNo(boq.IsComplete), ctx.Fingerprint
                        }
                    });

                AddTable(wb, "Lots", "T_Lots",
                    new[] { "Code lot", "Ordre lot", "Lot", "Corps d'état", "Total lot", "Devise", "Lot complet", "Nb articles" },
                    boq.Lots.Select((lot, i) => new object[]
                    {
                        lot.Code, i + 1, lot.Designation, lot.Trade ?? Trades.Of(lot.Code), lot.Total, currency, YesNo(lot.IsComplete), lot.Lines.Count
                    }));

                AddTable(wb, "Articles", "T_Articles",
                    new[] { "Clé ligne", "Code lot", "Code", "Article", "Groupe", "Désignation", "Unité", "Quantité nette", "dont mesurée",
                            "dont estimée", "Coefficient", "Quantité brute", "Quantité", "PU", "Montant", "Devise", "Fiabilité", "Forfait",
                            "Non classé", "Source du prix", "Nb éléments" },
                    boq.Lots.SelectMany(lot => lot.Lines.Select(l => new object[]
                    {
                        keys[l], lot.Code, l.Code, l.ArticleCode, l.Group, l.Designation, l.Unit.Symbol(), l.NetQuantity, l.MeasuredNetQuantity,
                        l.EstimatedNetQuantity, l.CoefficientFactor, l.GrossQuantity, l.Quantity, l.UnitPrice, l.Amount, currency,
                        l.Reliability.Label(), YesNo(l.IsManual), YesNo(l.IsUnclassified), l.PriceSource, l.Contributions.Count
                    })));

                var elevations = ctx.LevelElevations ?? new Dictionary<string, double>();
                AddTable(wb, "Niveaux", "T_Niveaux",
                    new[] { "Niveau", "Ordre niveau", "Cote (m)", "Niveau et cote", "Total niveau", "Devise", "Niveau complet" },
                    blocks.Select((b, i) => new object[]
                    {
                        b.Level, i + 1, elevations.TryGetValue(b.Level, out double z) ? (object)Math.Round(z, 3) : null,
                        LevelBreakdown.Label(b.Level, elevations), b.Total, currency, YesNo(b.IsComplete)
                    }));

                AddTable(wb, "Montants par niveau", "T_Montants_niveau",
                    new[] { "Clé ligne", "Niveau", "Quantité nette", "Quantité", "Unité", "PU", "Montant", "Devise", "Part de la ligne", "Nb éléments", "Fiabilité" },
                    blocks.SelectMany(b => b.Lots.SelectMany(lot => lot.Articles.Select(a => new object[]
                    {
                        keys.TryGetValue(a.Line, out int k) ? k : 0, b.Level, a.NetQuantity, a.Quantity, a.Unit.Symbol(), a.UnitPrice, a.Amount,
                        currency, a.Share, a.ElementCount, a.Reliability.Label()
                    }))));

                AddTable(wb, "Éléments", "T_Elements",
                    new[] { "Clé ligne", "Niveau", "ElementId", "UniqueId", "Document", "Catégorie", "Famille", "Type", "Matériau", "Nature",
                            "Quantité élément", "Unité", "Fiabilité", "Méthode" },
                    blocks.SelectMany(b => b.Lots.SelectMany(lot => lot.Articles.SelectMany(a => a.Elements.Select(e => new object[]
                    {
                        keys.TryGetValue(a.Line, out int k) ? k : 0, b.Level, e.ElementId, e.UniqueId, e.SourceDocument,
                        string.IsNullOrWhiteSpace(e.CategoryLabel) ? e.Category : e.CategoryLabel, e.Family, e.TypeName, e.Material,
                        e.Kind, Clean(e.Value), e.Unit.Symbol(), e.Reliability.Label(), e.MethodCode
                    })))));

                var foot = new List<object[]> { new object[] { 1, "Total des travaux HT", null, boq.WorksTotal, currency } };
                foreach (MarkupLine m in boq.Markups)
                    foot.Add(new object[] { foot.Count + 1, m.Designation ?? m.Code, m.Percent, m.Amount, currency });
                foot.Add(new object[] { foot.Count + 1, "Total HT", null, boq.TotalExcludingVat, currency });
                foot.Add(new object[] { foot.Count + 1, "TVA", boq.VatPercent, boq.Vat, currency });
                foot.Add(new object[] { foot.Count + 1, "Total TTC", null, boq.TotalIncludingVat, currency });
                AddTable(wb, "Pied de devis", "T_Pied_devis", new[] { "Ordre", "Poste", "Taux (%)", "Montant", "Devise" }, foot);

                AddTable(wb, "Anomalies", "T_Anomalies",
                    new[] { "Gravité", "Code", "Fichier", "Article", "Message", "Nb éléments" },
                    boq.Issues.OrderByDescending(i => i.Severity).Select(i => new object[]
                    {
                        Csv.IssuesCsvWriter.Label(i.Severity), i.Code, i.File, i.ArticleCode, i.Message, i.ElementIds.Count()
                    }));

                wb.SaveAs(path);
            }
        }

        private static string YesNo(bool b) => b ? "Oui" : "Non";

        private static object Clean(double v) => double.IsNaN(v) || double.IsInfinity(v) ? null : (object)v;

        /// <summary>Feuille + tableau nomme. Un tableau vide garde son en-tete et une ligne vide (Excel l'exige).</summary>
        private static void AddTable(XLWorkbook wb, string sheet, string table, string[] head, IEnumerable<object[]> rows)
        {
            IXLWorksheet ws = wb.AddWorksheet(sheet);
            for (int c = 0; c < head.Length; c++) ws.Cell(1, c + 1).Value = head[c];
            int r = 1;
            foreach (object[] row in rows)
            {
                r++;
                for (int c = 0; c < head.Length && c < row.Length; c++) Set(ws.Cell(r, c + 1), row[c]);
            }
            int last = Math.Max(r, 2);
            IXLTable t = ws.Range(1, 1, last, head.Length).CreateTable(table);
            t.Theme = XLTableTheme.TableStyleMedium2;
            t.ShowAutoFilter = true;
            ws.SheetView.FreezeRows(1);
            ws.Columns(1, head.Length).AdjustToContents(1, Math.Min(last, 200), 8, 60);
        }

        private static void Set(IXLCell cell, object v)
        {
            switch (v)
            {
                case null: return;
                case string s:
                    // Texte toujours en texte (jamais interprete comme formule).
                    cell.SetValue(s);
                    break;
                case decimal d:
                    cell.Value = d;
                    cell.Style.NumberFormat.Format = "#,##0.00########";
                    break;
                case double x:
                    cell.Value = x;
                    cell.Style.NumberFormat.Format = "#,##0.00########";
                    break;
                case int i: cell.Value = i; break;
                case long l: cell.Value = l; break;
                case DateTime dt:
                    cell.Value = dt;
                    cell.Style.NumberFormat.Format = "dd/mm/yyyy hh:mm";
                    break;
                default: cell.SetValue(v.ToString()); break;
            }
        }

        private static void ReadMe(IXLWorksheet ws, ExportContext ctx)
        {
            string[] lines =
            {
                "DanCI — données du BOQ pour Power BI",
                "Projet : " + ctx.ProjectTitle + " — export du " + ctx.GeneratedAt.ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")),
                "",
                "Ouvrir dans Power BI Desktop :",
                "1. Accueil > Obtenir les données > Classeur Excel, puis choisissez ce fichier.",
                "2. Cochez les tableaux dont le nom commence par « T_ » (T_Lots, T_Articles, T_Niveaux, T_Montants_niveau…), puis Charger.",
                "3. Vue Modèle : vérifiez les liens (Power BI les crée en général seul) :",
                "     T_Lots[Code lot] → T_Articles[Code lot]",
                "     T_Articles[Clé ligne] → T_Montants_niveau[Clé ligne] et T_Elements[Clé ligne]",
                "     T_Niveaux[Niveau] → T_Montants_niveau[Niveau] et T_Elements[Niveau]",
                "4. Exemples : somme de T_Montants_niveau[Montant] par T_Lots[Lot] et par T_Niveaux[Niveau] ; triez les niveaux par « Ordre niveau ».",
                "",
                "Bon à savoir :",
                "• Les chiffres sont ceux du BOQ calculé par DanCI : rien n'est ajouté ni estimé ici.",
                "• T_Montants_niveau répartit chaque ligne entre les niveaux comme la feuille « BOQ par niveau » : la somme redonne le total des travaux HT.",
                "• Une case vide (PU, Montant) veut dire « sans prix » : ce n'est pas zéro.",
                "• Montants dans la devise du devis (colonne « Devise »). Les majorations et la TVA sont dans T_Pied_devis.",
                "• Pour mettre à jour : réexportez depuis DanCI en gardant le même nom de fichier, puis « Actualiser » dans Power BI.",
            };
            for (int i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).SetValue(lines[i]);
            ws.Cell(1, 1).Style.Font.Bold = true;
            ws.Cell(1, 1).Style.Font.FontSize = 14;
            ws.Column(1).Width = 120;
        }
    }
}
