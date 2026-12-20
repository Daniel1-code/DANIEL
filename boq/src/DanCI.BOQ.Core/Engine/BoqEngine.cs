using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Core.Rules;

namespace DanCI.BOQ.Core.Engine
{
    /// <summary>
    /// Moteur du BOQ : quantites d'elements -&gt; classement -&gt; coefficients -&gt; valorisation
    /// -&gt; pied de devis. Aucune dependance Revit, aucun etat : memes entrees, meme BOQ, au
    /// centime pres, quel que soit l'ordre des entrees.
    ///
    /// Ce que le moteur NE fait JAMAIS :
    ///  - inventer une quantite ou un prix ;
    ///  - convertir une quantite d'une unite a une autre ;
    ///  - ecarter un element sans le dire (tout element ecarte figure dans Excluded ou Issues).
    /// </summary>
    public sealed class BoqEngine
    {
        public BoqResult Build(
            IEnumerable<ElementQuantity> quantities,
            BoqConfiguration configuration,
            IEnumerable<ManualLine> manualLines = null)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }
            List<BoqIssue> configIssues = ConfigurationValidator.Validate(configuration);
            CheckCurrencies(configuration, configIssues);
            if (configIssues.Any(i => i.Severity == IssueSeverity.Error))
            {
                throw new BoqConfigurationException(configIssues);
            }

            MappingCatalog catalog = configuration.Mapping;
            EstimateSettings settings = configuration.Settings ?? new EstimateSettings();
            var result = new BoqResult
            {
                ModelDesignations = settings.ModelDesignations,
                Currency = settings.Currency,
                PricedQuantity = settings.PricedQuantity,
                VatPercent = settings.VatPercent,
                SecondaryCurrency = settings.SecondaryCurrency
            };
            result.Issues.AddRange(configIssues);

            // 1. Classement des quantites, dans un ordre deterministe.
            var byArticle = new Dictionary<string, List<LineContribution>>(StringComparer.Ordinal);
            var unclassified = new List<ElementQuantity>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (ElementQuantity q in (quantities ?? Enumerable.Empty<ElementQuantity>())
                         .Where(q => q != null)
                         .OrderBy(q => q.SortKey, StringComparer.Ordinal)
                         .ThenBy(q => q.Value))
            {
                if (!IsUsable(q, result))
                {
                    continue;
                }

                string identity = q.SourceDocument + "|" + q.ElementId + "|" + q.Kind + "|" + q.Material + "|" + q.Unit;
                if (!seen.Add(identity))
                {
                    result.Excluded.Add(new ExcludedQuantity(q, "Quantité fournie deux fois pour le même élément (double comptage évité).", null));
                    result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "DOUBLON_QUANTITE",
                        "L'élément " + q.ElementId + " fournit deux fois la même quantité (" + q.Kind + ", " + q.Material +
                        ") : la seconde est écartée. Corriger l'extraction."), q));
                    continue;
                }

                if (q.ExcludedByUser)
                {
                    result.Excluded.Add(new ExcludedQuantity(q, "Paramètre DanCI_BOQ_Exclure = Oui.", null));
                    continue;
                }

                MappingRule rule = catalog.Match(q);
                if (rule == null)
                {
                    unclassified.Add(q);
                    continue;
                }
                if (rule.Exclude)
                {
                    result.Excluded.Add(new ExcludedQuantity(q, rule.Reason, rule.Id));
                    continue;
                }

                Article article = catalog.FindArticle(rule.Article);
                if (article.Unit != q.Unit)
                {
                    result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "UNITE_INCOMPATIBLE",
                        "La règle " + rule.Id + " rattache une quantité en " + q.Unit.Symbol() + " à l'article " +
                        article.Code + " en " + article.Unit.Symbol() + ". Quantité laissée en non classés.")
                    { ArticleCode = article.Code }, q));
                    unclassified.Add(q);
                    continue;
                }

                if (!byArticle.TryGetValue(article.Code, out List<LineContribution> list))
                {
                    byArticle[article.Code] = list = new List<LineContribution>();
                }
                list.Add(new LineContribution(q, rule.Id));
            }

            // 2. Lignes metrees, dans l'ordre du catalogue.
            var lotLines = new Dictionary<string, List<BoqLine>>(StringComparer.Ordinal);
            var coefficientUse = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (Article article in catalog.Articles.Where(a => byArticle.ContainsKey(a.Code)))
            {
                List<LineContribution> contributions = byArticle[article.Code];
                if (article.SplitBy == ArticleSplit.Parametre && !string.IsNullOrWhiteSpace(article.SplitParameter))
                {
                    // Une sous-ligne par valeur du parametre, triee numeriquement si possible (Ø 20 avant Ø 110).
                    var byValue = contributions
                        .GroupBy(c => ParamValue(c.Element, article.SplitParameter))
                        .OrderBy(g => NumericKey(g.Key))
                        .ThenBy(g => g.Key, StringComparer.Ordinal);
                    int n = 0;
                    foreach (var g in byValue)
                    {
                        n++;
                        var split = new SplitKey
                        {
                            Code = article.Code + "." + n.ToString("D2", CultureInfo.InvariantCulture),
                            Value = g.Key,
                            Label = string.IsNullOrEmpty(g.Key) ? article.SplitParameter + " non renseigné"
                                  : string.Format(CultureInfo.InvariantCulture, article.SplitLabel ?? (article.SplitParameter + " {0}"), g.Key)
                        };
                        Add(lotLines, article.Lot, BuildMeasuredLine(article, g.ToList(), split, configuration, settings, result, coefficientUse));
                    }
                    continue;
                }
                // Quantites estimees a partir des PIECES (revetements de sol, plafonds, faience, plinthes) : une ligne
                // par article comme avant (pas une ligne par piece), meme avec les noms du modele.
                bool fromRooms = contributions.All(c => c.Element.Category == "OST_Rooms");
                if (article.SplitBy != ArticleSplit.Type && (!settings.ModelDesignations || fromRooms))
                {
                    Add(lotLines, article.Lot, BuildMeasuredLine(article, contributions, null, configuration, settings, result, coefficientUse));
                    continue;
                }

                // Une sous-ligne par famille et type, dans un ordre stable (alphabetique).
                // Les codes 07.01.01, 07.01.02... dependent des types presents : les prix se
                // rattachent donc par NOM de type, jamais par ce code.
                var groups = contributions
                    .GroupBy(c => new { Family = c.Element.Family ?? string.Empty, Type = c.Element.TypeName ?? string.Empty })
                    .OrderBy(g => g.Key.Family, StringComparer.Ordinal)
                    .ThenBy(g => g.Key.Type, StringComparer.Ordinal)
                    .ToList();
                // Article ventile seulement pour avoir les noms du modele : un seul type = le code de l'article reste simple.
                bool keepCode = article.SplitBy != ArticleSplit.Type && groups.Count == 1;
                int sub = 0;
                foreach (var g in groups)
                {
                    sub++;
                    var split = new SplitKey
                    {
                        Code = keepCode ? article.Code : article.Code + "." + sub.ToString("D2", CultureInfo.InvariantCulture),
                        Family = g.Key.Family,
                        TypeName = g.Key.Type
                    };
                    Add(lotLines, article.Lot, BuildMeasuredLine(article, g.ToList(), split, configuration, settings, result, coefficientUse));
                }
            }

            // 3. Forfaits saisis.
            int manualIndex = 0;
            foreach (ManualLine manual in manualLines ?? Enumerable.Empty<ManualLine>())
            {
                manualIndex++;
                BoqLine line = BuildManualLine(manual, manualIndex, catalog, configuration, settings, result);
                Add(lotLines, line.LotCode, line);
            }

            // 4. Non classes : visibles, jamais valorises.
            List<BoqLine> ncLines = BuildUnclassifiedLines(unclassified, settings, result);
            foreach (BoqLine line in ncLines)
            {
                Add(lotLines, MappingCatalog.UnclassifiedLotCode, line);
            }

            // 5. Lots et totaux.
            IEnumerable<Lot> lots = catalog.Lots.Concat(new[]
            {
                new Lot { Code = MappingCatalog.UnclassifiedLotCode, Designation = "Non classés (aucune règle de mapping)" }
            });
            foreach (Lot lot in lots)
            {
                if (!lotLines.TryGetValue(lot.Code, out List<BoqLine> lines))
                {
                    continue;
                }
                // Lots : termes de metier du catalogue (Terrassement, Gros oeuvre, Plomberie...) ; le DETAIL vient du modele (lignes).
                string lotName = lot.Designation;
                var lotResult = new BoqLotResult { Code = lot.Code, Designation = lotName, Trade = Trades.Of(lot) };
                lotResult.Lines.AddRange(GroupLines(lines));
                lotResult.Total = lines.Where(l => l.Amount.HasValue).Sum(l => l.Amount.Value);
                lotResult.IsComplete = lines.All(l => l.Amount.HasValue);
                result.Lots.Add(lotResult);
            }

            // Lots ranges par corps d'etat (Demolitions, Gros oeuvre, Second oeuvre, Lots techniques, VRD), ordre du catalogue ensuite.
            var orderedLots = result.Lots.Select((l, i) => (l, i)).OrderBy(x => Trades.Order(x.l.Trade)).ThenBy(x => x.i).Select(x => x.l).ToList();
            result.Lots.Clear();
            result.Lots.AddRange(orderedLots);

            foreach (KeyValuePair<string, List<string>> use in coefficientUse)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Warning, "COEF_A_VALIDER",
                    "Le coefficient " + use.Key + " est marqué « à valider » et s'applique aux articles " +
                    string.Join(", ", use.Value) + ". Valider sa valeur pour le projet."));
            }

            ComputeFooter(result, settings);
            ComputeReliability(result);

            if (result.Excluded.Count > 0)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Info, "ELEMENTS_EXCLUS",
                    result.Excluded.Count + " quantité(s) écartée(s) du métré (détail dans la liste des exclusions)."));
            }
            return result;
        }

        private static bool IsUsable(ElementQuantity q, BoqResult result)
        {
            if (double.IsNaN(q.Value) || double.IsInfinity(q.Value))
            {
                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "QUANTITE_INVALIDE",
                    "Quantité non numérique pour l'élément " + q.ElementId + " (" + q.Kind + ") : élément non compté."), q));
                return false;
            }
            if (q.Value < 0)
            {
                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "QUANTITE_NEGATIVE",
                    "Quantité négative (" + q.Value.ToString(CultureInfo.InvariantCulture) + ") pour l'élément " +
                    q.ElementId + " : élément non compté."), q));
                return false;
            }
            if (Math.Abs(q.Value) > 1e15)
            {
                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "QUANTITE_ABERRANTE",
                    "Quantité aberrante pour l'élément " + q.ElementId + " : élément non compté."), q));
                return false;
            }
            if (q.Reliability == Reliability.Estimated && string.IsNullOrWhiteSpace(q.Assumption))
            {
                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "ESTIMATION_SANS_HYPOTHESE",
                    "Quantité estimée sans hypothèse pour l'élément " + q.ElementId + " : une estimation doit dire sur quoi elle repose."), q));
            }
            return true;
        }

        public sealed class SplitKey
        {
            public string Code;
            public string Family;
            public string TypeName;
            /// <summary>Ventilation par parametre : valeur et libelle.</summary>
            public string Value;
            public string Label;
        }

        private static string ParamValue(ElementQuantity q, string name) =>
            q.Parameters != null && q.Parameters.TryGetValue(name, out string v) && v != null ? v.Trim() : string.Empty;

        /// <summary>Premier nombre de la valeur (« Ø 110 » -&gt; 110) : Ø 20 se range avant Ø 110.</summary>
        private static double NumericKey(string s)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(s ?? string.Empty, @"\d+(\.\d+)?");
            return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.MaxValue;
        }

        private static string SplitDesignation(Article article, SplitKey split, List<LineContribution> contributions)
        {
            if (split.Label != null)
            {
                return article.Designation + " — " + split.Label;
            }
            string label = string.IsNullOrEmpty(split.Family) ? split.TypeName : split.Family + " : " + split.TypeName;
            var dims = contributions
                .Select(c => Dimension(c.Element, "LargeurMm") + " × " + Dimension(c.Element, "HauteurMm"))
                .Distinct()
                .ToList();
            string suffix = dims.Count == 1 && !dims[0].Contains("?") ? " — " + dims[0] + " mm"
                          : dims.Count > 1 ? " — dimensions variables" : string.Empty;
            return article.Designation + " — " + (string.IsNullOrEmpty(label) ? "type inconnu" : label) + suffix;
        }

        /// <summary>
        /// Designation tiree du MODELE : famille : type de Revit et materiau, precedes de la nature du travail
        /// seulement quand elle n'est pas un element du modele (coffrage, armatures, fouille, propreté).
        /// </summary>
        public static string ModelDesignation(SplitKey split, List<LineContribution> contributions)
        {
            string label = string.IsNullOrEmpty(split.Family) ? split.TypeName : string.IsNullOrEmpty(split.TypeName) ? split.Family : split.Family + " : " + split.TypeName;
            if (string.IsNullOrWhiteSpace(label))
                label = contributions.Select(c => c.Element.CategoryLabel).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "élément sans type";
            string kind = contributions.GroupBy(c => c.Element.Kind).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
            var materials = contributions.Select(c => c.Element.Material).Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()).Distinct().ToList();
            string material = materials.Count == 1 && label.IndexOf(materials[0], StringComparison.OrdinalIgnoreCase) < 0 ? " — " + materials[0]
                            : materials.Count > 1 ? " — " + string.Join(" / ", materials.Take(3)) + (materials.Count > 3 ? "…" : string.Empty) : string.Empty;
            string prefix;
            switch (kind)
            {
                case QuantityKinds.Formwork: prefix = "Coffrage — "; material = string.Empty; break;
                case QuantityKinds.Reinforcement: prefix = "Armatures — "; material = string.Empty; break;
                case QuantityKinds.BlindingConcrete: prefix = "Béton de propreté — "; material = string.Empty; break;
                case QuantityKinds.Hardcore: prefix = "Hérisson sous dallage — "; material = string.Empty; break;
                case QuantityKinds.Polythene: prefix = "Polyane sous dallage — "; material = string.Empty; break;
                case QuantityKinds.Plaster:
                case QuantityKinds.Paint:
                case QuantityKinds.FloorFinish:
                    // Finitions (souvent estimees) : la nature d'abord (« Enduit intérieur (estimé) — Mur de base : Mur 20 »).
                    if (materials.Count == 1) { prefix = materials[0] + " — "; material = string.Empty; }
                    else prefix = kind == QuantityKinds.Plaster ? "Enduit — " : kind == QuantityKinds.Paint ? "Peinture — " : "Revêtement — ";
                    break;
                case QuantityKinds.Excavation:
                {
                    // Terrassement precise : fouille sous mur, sous poteau, ou volume enterre d'un element.
                    string fk = contributions.Select(c => c.Element.Parameters != null && c.Element.Parameters.TryGetValue(ExcavationKinds.Parameter, out string v) ? v : null)
                        .GroupBy(v => v).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
                    prefix = ExcavationKinds.Label(fk) + " — "; material = string.Empty; break;
                }
                case QuantityKinds.BulkExcavation: prefix = "Fouille en pleine masse — "; material = string.Empty; break;
                case QuantityKinds.Backfill: prefix = "Remblai — "; material = string.Empty; break;
                case QuantityKinds.SpoilRemoval: prefix = "Évacuation des terres — "; material = string.Empty; break;
                default: prefix = string.Empty; break;
            }
            // Gros oeuvre et maconnerie : detail du modele (nombre, section, hauteur, longueur totale, epaisseur, surface).
            if (kind == QuantityKinds.ConcreteVolume || kind == QuantityKinds.Masonry)
            {
                string detail = StructuralDetail(contributions);
                if (!string.IsNullOrEmpty(detail)) return prefix + label + material + " — " + detail;
            }
            var dims = contributions.Select(c => Dimension(c.Element, "LargeurMm") + " × " + Dimension(c.Element, "HauteurMm")).Distinct().ToList();
            string suffix = dims.Count == 1 && !dims[0].Contains("?") && label.IndexOf(dims[0].Replace(" × ", "x"), StringComparison.OrdinalIgnoreCase) < 0 ? " (" + dims[0] + " mm)"
                          : dims.Count > 1 && dims.Any(d => !d.Contains("?")) ? " (dimensions variables)" : string.Empty;
            return prefix + label + material + suffix;
        }

        /// <summary>
        /// Detail d'une ligne de gros oeuvre d'apres les dimensions lues dans Revit : poteaux (section, hauteur,
        /// nombre), poutres (section, longueur totale, nombre), murs (epaisseur, longueur totale, hauteur), sols
        /// (epaisseur, surface), fondations (dimensions, nombre). Un element compte une fois, meme s'il a plusieurs materiaux.
        /// </summary>
        public static string StructuralDetail(List<LineContribution> contributions)
        {
            var fr = CultureInfo.GetCultureInfo("fr-FR");
            var elements = contributions.Select(c => c.Element)
                .GroupBy(e => (e.SourceDocument ?? string.Empty) + "|" + e.ElementId).Select(g => g.First()).ToList();
            if (elements.Count == 0) return null;
            string cat = elements.GroupBy(e => e.Category).OrderByDescending(g => g.Count()).First().Key ?? string.Empty;
            double? Num(ElementQuantity e, string key) =>
                e.Parameters != null && e.Parameters.TryGetValue(key, out string v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : (double?)null;
            string Range(string key, string unit, string fmt)
            {
                var vals = elements.Select(e => Num(e, key)).Where(v => v.HasValue).Select(v => Math.Round(v.Value, 2)).Distinct().OrderBy(v => v).ToList();
                if (vals.Count == 0) return null;
                return vals.Count == 1 ? vals[0].ToString(fmt, fr) + " " + unit : vals.First().ToString(fmt, fr) + " à " + vals.Last().ToString(fmt, fr) + " " + unit;
            }
            string Sum(string key, string unit, string fmt)
            {
                var vals = elements.Select(e => Num(e, key)).Where(v => v.HasValue).ToList();
                return vals.Count == 0 ? null : vals.Sum(v => v.Value).ToString(fmt, fr) + " " + unit;
            }
            string Sections()
            {
                var vals = elements.Select(e => e.Parameters != null && e.Parameters.TryGetValue(StructuralDims.SectionCm, out string v) ? v : null)
                    .Where(v => !string.IsNullOrWhiteSpace(v)).Distinct().ToList();
                return vals.Count == 0 ? null : string.Join(" / ", vals.Take(3)) + (vals.Count > 3 ? "…" : string.Empty) + " cm";
            }
            var parts = new List<string>();
            void P(string prefix, string value) { if (value != null) parts.Add(prefix + value); }
            string count = elements.Count + " U";
            switch (cat)
            {
                case "OST_StructuralColumns":
                case "OST_Columns":
                    P("section ", Sections()); P("hauteur ", Range(StructuralDims.HeightM, "m", "0.00")); parts.Add(count); break;
                case "OST_StructuralFraming":
                    P("section ", Sections()); P("longueur totale ", Sum(StructuralDims.LengthM, "ml", "N2")); parts.Add(count); break;
                case "OST_Walls":
                    P("ép. ", Range(StructuralDims.ThicknessCm, "cm", "0.#")); P("longueur totale ", Sum(StructuralDims.LengthM, "ml", "N2"));
                    P("hauteur ", Range(StructuralDims.HeightM, "m", "0.00")); break;
                case "OST_Floors":
                case "OST_Roofs":
                    P("ép. ", Range(StructuralDims.ThicknessCm, "cm", "0.#")); P("surface ", Sum(StructuralDims.AreaM2, "m²", "N2")); break;
                case "OST_StructuralFoundation":
                    P("dimensions ", Sections()); P("hauteur ", Range(StructuralDims.HeightM, "m", "0.00")); parts.Add(count); break;
                default:
                    return null;
            }
            return parts.Count == 0 ? null : string.Join(", ", parts);
        }

        /// <summary>« Tuyau : PVC, Tuyau : Cuivre » : familles et types du modele d'une ligne (3 au plus).</summary>
        public static string ModelTypes(List<LineContribution> contributions)
        {
            var names = contributions.Select(c => c.Element)
                .Select(e => string.IsNullOrEmpty(e.Family) ? e.TypeName : string.IsNullOrEmpty(e.TypeName) ? e.Family : e.Family + " : " + e.TypeName)
                .Where(n => !string.IsNullOrWhiteSpace(n)).GroupBy(n => n).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
            if (names.Count == 0) return contributions.Select(c => c.Element.CategoryLabel).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? "élément sans type";
            return string.Join(", ", names.Take(3)) + (names.Count > 3 ? "…" : string.Empty);
        }

        /// <summary>
        /// Range les lignes d'un lot par groupe (categorie Revit ou nature du travail) : les groupes gardent l'ordre
        /// de leur premiere ligne (ordre du catalogue), les lignes gardent leur ordre dans le groupe.
        /// </summary>
        public static List<BoqLine> GroupLines(List<BoqLine> lines)
        {
            foreach (BoqLine l in lines)
            {
                if (string.IsNullOrWhiteSpace(l.Group)) l.Group = LineGroup(l);
            }
            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (BoqLine l in lines)
            {
                if (!order.ContainsKey(l.Group)) order[l.Group] = order.Count;
            }
            return lines.Select((l, i) => (l, i)).OrderBy(x => order[x.l.Group]).ThenBy(x => x.i).Select(x => x.l).ToList();
        }

        /// <summary>Intertitre d'une ligne : nature pour les travaux derives, sinon categorie Revit des elements.</summary>
        public static string LineGroup(BoqLine line)
        {
            if (line.IsManual) return "Forfaits saisis";
            var elements = line.Contributions.Select(c => c.Element).ToList();
            if (elements.Count == 0) return "Autres ouvrages";
            string kind = elements.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()).First().Key;
            switch (kind)
            {
                case QuantityKinds.Formwork: return "Coffrages";
                case QuantityKinds.Reinforcement: return "Armatures";
                case QuantityKinds.BlindingConcrete: return "Béton de propreté";
                case QuantityKinds.Hardcore:
                case QuantityKinds.Polythene: return "Préparation sous dallage";
                case QuantityKinds.Excavation:
                case QuantityKinds.BulkExcavation:
                case QuantityKinds.Stripping: return "Fouilles";
                case QuantityKinds.Backfill:
                case QuantityKinds.SpoilRemoval: return "Remblais et évacuation des terres";
                case QuantityKinds.Plaster: return "Enduits";
                case QuantityKinds.Paint: return "Peintures";
                case QuantityKinds.FloorFinish: return "Revêtements de sol";
                case QuantityKinds.SteelConnections: return "Assemblages";
            }
            if (elements.All(e => e.Category == "OST_Rooms"))
                return line.Designation != null && line.Designation.IndexOf("plinthe", StringComparison.OrdinalIgnoreCase) >= 0 ? "Plinthes" : "Finitions des pièces";
            return CategoryNames(elements, 1)?.TrimEnd('…') ?? "Autres ouvrages";
        }

        /// <summary>Categories Revit (libelle de la langue de Revit) d'un ensemble d'elements, les plus nombreuses d'abord.</summary>
        public static string CategoryNames(IEnumerable<ElementQuantity> elements, int max = 4)
        {
            var names = (elements ?? Enumerable.Empty<ElementQuantity>())
                .Select(e => !string.IsNullOrWhiteSpace(e.CategoryLabel) ? e.CategoryLabel.Trim() : null)
                .Where(n => n != null)
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCulture)
                .Select(g => g.Key).ToList();
            if (names.Count == 0) return null;
            return string.Join(", ", names.Take(max)) + (names.Count > max ? "…" : string.Empty);
        }

        private static string Dimension(ElementQuantity q, string key) =>
            q.Parameters != null && q.Parameters.TryGetValue(key, out string v) && !string.IsNullOrWhiteSpace(v) ? v : "?";

        private static BoqLine BuildMeasuredLine(
            Article article,
            List<LineContribution> contributions,
            SplitKey split,
            BoqConfiguration configuration,
            EstimateSettings settings,
            BoqResult result,
            Dictionary<string, List<string>> coefficientUse)
        {
            var line = new BoqLine
            {
                Code = split?.Code ?? article.Code,
                ArticleCode = article.Code,
                LotCode = article.Lot,
                Designation = split == null ? article.Designation
                    : settings.ModelDesignations && split.Label == null ? ModelDesignation(split, contributions)
                    : settings.ModelDesignations ? ModelTypes(contributions) + " — " + split.Label
                    : SplitDesignation(article, split, contributions),
                Description = article.Description,
                Unit = article.Unit,
                Reliability = Reliability.Measured
            };
            line.Contributions.AddRange(contributions);

            foreach (LineContribution c in contributions)
            {
                decimal value = (decimal)c.Element.Value;
                line.NetQuantity += value;
                if (c.Element.Reliability == Reliability.Measured)
                {
                    line.MeasuredNetQuantity += value;
                }
                else
                {
                    line.EstimatedNetQuantity += value;
                }
                line.Reliability = Reliabilities.Worst(line.Reliability, c.Element.Reliability);
            }

            IReadOnlyList<Coefficient> coefficients = configuration.Coefficients?.For(article.Code) ?? new Coefficient[0];
            line.Coefficients = coefficients.Select(c => new AppliedCoefficient
            {
                Code = c.Code,
                Designation = c.Designation,
                Value = c.Value,
                NeedsValidation = c.NeedsValidation
            }).ToArray();
            line.CoefficientFactor = coefficients.Aggregate(1m, (f, c) => f * (1m + c.Value));
            line.GrossQuantity = line.NetQuantity * line.CoefficientFactor;
            foreach (Coefficient c in coefficients.Where(c => c.NeedsValidation))
            {
                if (!coefficientUse.TryGetValue(c.Code, out List<string> codes))
                {
                    coefficientUse[c.Code] = codes = new List<string>();
                }
                if (!codes.Contains(article.Code))
                {
                    codes.Add(article.Code);
                }
            }

            decimal priced = settings.PricedQuantity == PricedQuantity.Brute ? line.GrossQuantity : line.NetQuantity;
            line.Quantity = Round(priced, settings.DecimalsFor(article.Unit));
            foreach (DerivedQuantityRule d in article.Derived ?? new List<DerivedQuantityRule>())
            {
                // Arrondi au superieur : on ne commande pas 0,3 bloc.
                decimal raw = line.GrossQuantity * d.PerUnit;
                line.Derived.Add(new DerivedQuantity
                {
                    Designation = d.Designation,
                    Unit = d.Unit,
                    PerUnit = d.PerUnit,
                    Value = d.Unit == BoqUnit.Each ? Math.Ceiling(raw) : Round(raw, settings.DecimalsFor(d.Unit)),
                    Source = d.Source
                });
            }

            if (line.Reliability == Reliability.Missing)
            {
                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Error, "QUANTITE_MANQUANTE",
                    "L'article " + line.Code + " contient des quantités manquantes : sa quantité est incomplète.")
                { ArticleCode = line.Code }, contributions.Where(c => c.Element.Reliability == Reliability.Missing).Select(c => c.Element)));
            }

            // Prix selon les familles, types et materiaux REELLEMENT presents dans le modele (bordereau dynamique).
            if (configuration.Prices != null && configuration.Prices.HasSpecific(article.Code) && contributions.Count > 0)
            {
                PriceByVariant(line, article, split, contributions, configuration, settings, result);
                return line;
            }

            PriceEntry price = split == null
                ? configuration.Prices?.Find(article.Code)
                : split.Label != null
                    ? configuration.Prices?.Find(article.Code, null, null, split.Value)
                    : configuration.Prices?.Find(article.Code, split.Family, split.TypeName);
            if (price == null)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Warning, "PRIX_ABSENT",
                    "Aucun prix unitaire pour l'article " + line.Code + " « " + line.Designation + " » : montant laissé vide.")
                { ArticleCode = line.Code });
                return line;
            }

            ApplyPrice(line, price.UnitPrice, price.Currency, settings, result);
            line.PriceSource = price.Source;
            return line;
        }

        /// <summary>
        /// PU d'une ligne dont l'article a des prix par famille / type / materiau : chaque variante
        /// presente dans le modele prend SON prix (a defaut le prix general de l'article) ; PU de la
        /// ligne = moyenne ponderee par les quantites nettes. Une variante sans prix : ligne sans
        /// montant (rien n'est invente), signalee.
        /// </summary>
        private static void PriceByVariant(BoqLine line, Article article, SplitKey split, List<LineContribution> contributions,
            BoqConfiguration configuration, EstimateSettings settings, BoqResult result)
        {
            string splitValue = split?.Label != null ? split.Value : null;
            var parts = new List<PricePart>();
            var missing = new List<string>();
            foreach (var g in contributions.GroupBy(c => (F: c.Element.Family ?? string.Empty, T: c.Element.TypeName ?? string.Empty, M: c.Element.Material ?? string.Empty))
                                           .OrderBy(g => g.Key.F, StringComparer.Ordinal).ThenBy(g => g.Key.T, StringComparer.Ordinal).ThenBy(g => g.Key.M, StringComparer.Ordinal))
            {
                PriceEntry e = configuration.Prices.Find(article.Code, g.Key.F, g.Key.T, splitValue, g.Key.M);
                var part = new PricePart
                {
                    Family = g.Key.F,
                    TypeName = g.Key.T,
                    Material = g.Key.M,
                    Quantity = g.Sum(c => (decimal)c.Element.Value),
                    IsSpecific = e?.IsTypeSpecific ?? false,
                    Source = e?.Source
                };
                if (e != null)
                {
                    if (e.Currency == settings.Currency) part.UnitPrice = e.UnitPrice;
                    else if (settings.ExchangeRate != null && settings.ExchangeRate.CanConvert(e.Currency, settings.Currency)) part.UnitPrice = settings.ExchangeRate.Convert(e.UnitPrice, e.Currency, settings.Currency);
                }
                if (!part.UnitPrice.HasValue) missing.Add(part.Label);
                parts.Add(part);
            }
            line.PriceParts = parts;
            if (missing.Count > 0)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Warning, "PRIX_ABSENT",
                    "Article " + line.Code + " « " + line.Designation + " » : pas de prix pour " + string.Join(", ", missing.Take(4)) +
                    (missing.Count > 4 ? " …" : string.Empty) + " (ni prix de cette variante, ni prix général) : montant laissé vide.")
                { ArticleCode = line.Code });
                return;
            }
            decimal q = parts.Sum(p => p.Quantity);
            decimal pu = parts.Select(p => p.UnitPrice.Value).Distinct().Count() == 1 || q == 0m
                ? parts[0].UnitPrice.Value
                : parts.Sum(p => p.Quantity * p.UnitPrice.Value) / q;
            ApplyPrice(line, pu, settings.Currency, settings, result);
            line.PriceSource = parts.Count == 1
                ? parts[0].Source + (parts[0].IsSpecific ? " (prix de « " + parts[0].Label + " »)" : string.Empty)
                : "PU pondéré selon " + parts.Count + " variantes du modèle : " +
                  string.Join(" ; ", parts.Select(p => p.Label + " " + p.Quantity.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR")) + " à " +
                                                       p.UnitPrice.Value.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"))));
        }

        private static BoqLine BuildManualLine(
            ManualLine manual, int index, MappingCatalog catalog, BoqConfiguration configuration,
            EstimateSettings settings, BoqResult result)
        {
            string lotCode = manual.Lot;
            if (lotCode == null || catalog.Lots.All(l => l.Code != lotCode))
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Error, "FORFAIT_LOT_INCONNU",
                    "Forfait « " + manual.Designation + " » : lot « " + manual.Lot + " » inconnu, placé en non classés."));
                lotCode = MappingCatalog.UnclassifiedLotCode;
            }

            string code = string.IsNullOrWhiteSpace(manual.Code)
                ? lotCode + ".F" + index.ToString("D2", CultureInfo.InvariantCulture)
                : manual.Code;
            if (catalog.FindArticle(code) != null)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Error, "FORFAIT_CODE_PRIS",
                    "Forfait « " + manual.Designation + " » : le code " + code + " est déjà celui d'un article.") { ArticleCode = code });
            }

            var line = new BoqLine
            {
                Code = code,
                ArticleCode = code,
                LotCode = lotCode,
                Designation = manual.Designation,
                Description = manual.Justification,
                Unit = manual.Unit,
                NetQuantity = manual.Quantity,
                GrossQuantity = manual.Quantity,
                Quantity = Round(manual.Quantity, settings.DecimalsFor(manual.Unit)),
                Reliability = Reliability.Manual,
                IsManual = true
            };

            if (manual.Quantity < 0m)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Error, "FORFAIT_QUANTITE", "Forfait « " + manual.Designation + " » : quantité négative.") { ArticleCode = code });
            }

            if (manual.UnitPrice == null)
            {
                result.Issues.Add(new BoqIssue(IssueSeverity.Warning, "PRIX_ABSENT",
                    "Forfait « " + manual.Designation + " » sans prix : montant laissé vide.") { ArticleCode = code });
                return line;
            }
            ApplyPrice(line, manual.UnitPrice.Value, manual.Currency, settings, result);
            line.PriceSource = "Saisie manuelle";
            return line;
        }

        private static List<BoqLine> BuildUnclassifiedLines(List<ElementQuantity> unclassified, EstimateSettings settings, BoqResult result)
        {
            var lines = new List<BoqLine>();
            var groups = unclassified
                .GroupBy(q => new { q.Kind, q.Category, q.TypeName, q.Unit })
                .OrderBy(g => g.Key.Kind ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Category ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(g => g.Key.TypeName ?? string.Empty, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Unit);

            int index = 0;
            foreach (var g in groups)
            {
                index++;
                ElementQuantity first = g.First();
                var line = new BoqLine
                {
                    Code = MappingCatalog.UnclassifiedLotCode + "." + index.ToString("D3", CultureInfo.InvariantCulture),
                    ArticleCode = null,
                    LotCode = MappingCatalog.UnclassifiedLotCode,
                    Designation = "Non classé — " + (first.CategoryLabel ?? first.Category ?? "?") + " / " +
                                  (first.TypeName ?? "?") + " (" + (first.Kind ?? "?") + ")",
                    Unit = g.Key.Unit,
                    Reliability = Reliability.Measured,
                    IsUnclassified = true
                };
                foreach (ElementQuantity q in g)
                {
                    line.Contributions.Add(new LineContribution(q, null));
                    decimal v = (decimal)q.Value;
                    line.NetQuantity += v;
                    if (q.Reliability == Reliability.Measured) line.MeasuredNetQuantity += v; else line.EstimatedNetQuantity += v;
                    line.Reliability = Reliabilities.Worst(line.Reliability, q.Reliability);
                }
                line.GrossQuantity = line.NetQuantity;
                line.Quantity = Round(line.NetQuantity, settings.DecimalsFor(line.Unit));
                lines.Add(line);

                result.Issues.Add(WithElements(new BoqIssue(IssueSeverity.Warning, "NON_CLASSE",
                    g.Count() + " quantité(s) sans règle de mapping (" + line.Designation + ") : non valorisées.")
                { ArticleCode = line.Code }, g));
            }
            return lines;
        }

        private static void ApplyPrice(BoqLine line, decimal unitPrice, Currency currency, EstimateSettings settings, BoqResult result)
        {
            decimal pu = unitPrice;
            if (currency != settings.Currency)
            {
                if (settings.ExchangeRate == null || !settings.ExchangeRate.CanConvert(currency, settings.Currency))
                {
                    result.Issues.Add(new BoqIssue(IssueSeverity.Error, "TAUX_ABSENT",
                        "Prix de " + line.Code + " en " + currency + ", devis en " + settings.Currency + ", sans taux de change " + currency + "/" + settings.Currency + " : montant laissé vide.")
                    { ArticleCode = line.Code });
                    return;
                }
                pu = settings.ExchangeRate.Convert(unitPrice, currency, settings.Currency);
                line.OriginalUnitPrice = unitPrice;
                line.OriginalCurrency = currency;
            }
            line.UnitPrice = Round(pu, settings.AmountDecimals);
            line.Amount = Round(line.Quantity * line.UnitPrice.Value, settings.AmountDecimals);
        }

        private static void ComputeFooter(BoqResult result, EstimateSettings settings)
        {
            int d = settings.AmountDecimals;
            result.WorksTotal = result.Lots.Sum(l => l.Total);
            decimal running = result.WorksTotal;
            foreach (Markup mk in settings.Markups ?? new List<Markup>())
            {
                decimal baseAmount = mk.Base == MarkupBase.Travaux ? result.WorksTotal : running;
                decimal amount = Round(baseAmount * mk.Percent / 100m, d);
                result.Markups.Add(new MarkupLine
                {
                    Code = mk.Code,
                    Designation = mk.Designation,
                    Percent = mk.Percent,
                    Base = mk.Base,
                    BaseAmount = baseAmount,
                    Amount = amount
                });
                running += amount;
            }
            result.TotalExcludingVat = running;
            result.Vat = Round(running * settings.VatPercent / 100m, d);
            result.TotalIncludingVat = result.TotalExcludingVat + result.Vat;

            if (settings.SecondaryCurrency.HasValue && settings.SecondaryCurrency != settings.Currency && settings.ExchangeRate != null &&
                settings.ExchangeRate.CanConvert(settings.Currency, settings.SecondaryCurrency.Value))
            {
                result.TotalIncludingVatSecondary = Round(
                    settings.ExchangeRate.Convert(result.TotalIncludingVat, settings.Currency, settings.SecondaryCurrency.Value), d);
            }

            result.IsComplete = result.Lots.All(l => l.IsComplete);
            if (!result.IsComplete)
            {
                int missing = result.AllLines.Count(l => !l.Amount.HasValue);
                result.Issues.Add(new BoqIssue(IssueSeverity.Warning, "TOTAUX_INCOMPLETS",
                    missing + " ligne(s) sans montant : les totaux sont des MINORANTS du coût réel."));
            }
        }

        private static void ComputeReliability(BoqResult result)
        {
            foreach (BoqLine line in result.AllLines.Where(l => l.Amount.HasValue))
            {
                if (line.IsManual)
                {
                    result.ManualAmount += line.Amount.Value;
                    continue;
                }
                decimal measuredShare = line.NetQuantity > 0m ? line.MeasuredNetQuantity / line.NetQuantity : 1m;
                decimal measured = line.Amount.Value * measuredShare;
                result.MeasuredAmount += measured;
                result.EstimatedAmount += line.Amount.Value - measured;
            }
            decimal metered = result.MeasuredAmount + result.EstimatedAmount;
            result.ReliabilityIndex = metered > 0m ? result.MeasuredAmount / metered : (decimal?)null;
        }

        /// <summary>Si un prix ou un forfait est dans une autre devise que le devis, un taux est obligatoire.</summary>
        private static void CheckCurrencies(BoqConfiguration configuration, List<BoqIssue> issues)
        {
            EstimateSettings s = configuration.Settings ?? new EstimateSettings();
            if (configuration.Prices == null)
            {
                return;
            }
            foreach (PriceEntry p in configuration.Prices.Prices.Where(p => p.Currency != s.Currency &&
                                                                           (s.ExchangeRate == null || (s.ExchangeRate.CdfPerUsd > 0m && !s.ExchangeRate.CanConvert(p.Currency, s.Currency)))))
            {
                issues.Add(new BoqIssue(IssueSeverity.Error, "TAUX_ABSENT",
                    "Prix " + p.Code + " en " + p.Currency + " alors que le devis est en " + s.Currency +
                    (s.ExchangeRate == null ? " et qu'aucun taux de change n'est saisi." : " et que le taux saisi (1 " + s.ExchangeRate.Base + " = … " + s.ExchangeRate.Quote + ") ne relie pas ces deux devises."))
                { File = BoqConfiguration.PricesFileName, ArticleCode = p.Code });
            }
        }

        internal static decimal Round(decimal value, int decimals) =>
            Math.Round(value, decimals, MidpointRounding.AwayFromZero);

        private static void Add(Dictionary<string, List<BoqLine>> lotLines, string lot, BoqLine line)
        {
            if (!lotLines.TryGetValue(lot, out List<BoqLine> list))
            {
                lotLines[lot] = list = new List<BoqLine>();
            }
            list.Add(line);
        }

        private static BoqIssue WithElements(BoqIssue issue, ElementQuantity q)
        {
            issue.ElementIds.Add(q.ElementId);
            return issue;
        }

        private static BoqIssue WithElements(BoqIssue issue, IEnumerable<ElementQuantity> qs)
        {
            issue.ElementIds.AddRange(qs.Select(q => q.ElementId).Distinct());
            return issue;
        }
    }
}
