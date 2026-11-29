using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Rules;

namespace DanCI.BOQ.Core.Pricing
{
    /// <summary>Article du BOQ descriptif : designation, prescriptions, composition reelle du modele, mode de metre.</summary>
    public sealed class DescriptiveRow
    {
        public string Code { get; set; }
        public string LotCode { get; set; }
        public string LotDesignation { get; set; }
        public string Designation { get; set; }
        public BoqUnit Unit { get; set; }
        public decimal Quantity { get; set; }
        public decimal? UnitPrice { get; set; }
        public decimal? Amount { get; set; }
        /// <summary>Description tiree du MODELE (types Revit) ; a defaut, invitation a la renseigner.</summary>
        public string Prescription { get; set; }
        /// <summary>Vrai si la prescription vient du catalogue (regles_mapping.json) ; faux = texte type.</summary>
        /// <summary>Vrai si la description vient du modele (nom historique de la propriete).</summary>
        public bool PrescriptionFromCatalog { get; set; }
        /// <summary>Composition reelle (types Revit et nombres, materiaux, niveaux).</summary>
        public string Composition { get; set; }
        /// <summary>Mode de metre, coefficients, quantite valorisee, fiabilite.</summary>
        public string Measurement { get; set; }
        /// <summary>Quantites derivees (informatives).</summary>
        public string Derived { get; set; }
        public int ElementCount { get; set; }
        /// <summary>Corps d'etat du lot (Gros œuvre, Second œuvre, Lots techniques…).</summary>
        public string Trade { get; set; }
        /// <summary>Categorie Revit ou nature du travail (intertitre sous le lot).</summary>
        public string Group { get; set; }
        /// <summary>Niveau (presentation niveau par niveau) ; null dans la presentation par lot.</summary>
        public string Level { get; set; }
        /// <summary>En-tete du niveau : « NIVEAU 1 — RDC (± 0,00 m) » ; null par lot.</summary>
        public string LevelHeader { get; set; }
        /// <summary>Part de l'article sur ce niveau (1 = tout l'article).</summary>
        public decimal Share { get; set; } = 1m;
        public string LotHeader => "LOT " + LotCode + " — " + LotDesignation;
        public string TradeHeader => (Trade ?? Trades.Of(LotCode)).ToUpperInvariant();
        public string GroupHeader => string.IsNullOrWhiteSpace(Group) ? "Autres ouvrages" : Group;
    }

    /// <summary>
    /// BOQ DESCRIPTIF : chaque article du devis avec un texte de prescription et, a partir du modele
    /// Revit, sa composition reelle (familles et types avec leur nombre, materiaux, niveaux), son mode de
    /// metre et ses quantites derivees. Les textes types sont generiques (a completer dans le CCTP) et
    /// signales comme tels ; tout le reste est tire du metre.
    /// </summary>
    /// <summary>Textes descriptifs lus dans le modele Revit.</summary>
    public static class ModelText
    {
        public const string TypeDescription = "DescriptionType";
        public const string TypeComments = "CommentairesType";
        public const string Keynote = "NoteIdentification";
        public const string InstanceComments = "CommentairesInstance";

        /// <summary>Description d'un groupe d'elements : textes distincts du modele, null si aucun.</summary>
        public static string Describe(IEnumerable<ElementQuantity> elements, int max = 4)
        {
            var list = elements?.ToList() ?? new List<ElementQuantity>();
            string Values(string key) => string.Join(" ; ", list.Select(e => e.Parameters != null && e.Parameters.TryGetValue(key, out string v) ? v : null)
                .Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(max));
            var parts = new List<string>();
            string d = Values(TypeDescription), c = Values(TypeComments), k = Values(Keynote), i = Values(InstanceComments);
            if (d.Length > 0) parts.Add(d);
            if (c.Length > 0) parts.Add(c);
            if (k.Length > 0) parts.Add("Note d'identification : " + k);
            if (i.Length > 0) parts.Add("Commentaires : " + i);
            return parts.Count == 0 ? null : string.Join(". ", parts.Select(p => p.TrimEnd('.'))) + ".";
        }
    }

    public static class DescriptiveBoq
    {
        private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

        public static List<DescriptiveRow> Build(BoqResult boq, MappingCatalog catalog = null, int maxTypes = 8)
        {
            var rows = new List<DescriptiveRow>();
            if (boq == null) return rows;
            foreach (BoqLotResult lot in boq.Lots)
            {
                foreach (BoqLine line in lot.Lines.Where(l => l.Quantity != 0m))
                {
                    var elements = line.Contributions.Select(c => c.Element).ToList();
                    // Description du MODELE uniquement (aucun texte de catalogue) : description, commentaires et note
                    // d'identification des types Revit, commentaires des elements ; forfait : sa justification.
                    string modelText = line.IsManual ? (string.IsNullOrWhiteSpace(line.Description) ? null : line.Description.Trim()) : ModelText.Describe(elements);
                    int count = elements.Select(ElementRef.Of).Distinct().Count();
                    rows.Add(new DescriptiveRow
                    {
                        Code = line.Code, LotCode = lot.Code, LotDesignation = lot.Designation, Designation = line.Designation, Unit = line.Unit,
                        Trade = lot.Trade ?? Trades.Of(lot.Code), Group = line.Group,
                        Quantity = line.Quantity, UnitPrice = line.UnitPrice, Amount = line.Amount, ElementCount = count,
                        Prescription = modelText ?? (line.IsManual ? "Forfait saisi sans justification."
                            : "Aucune description dans le modèle : renseignez « Description » (ou « Commentaires du type ») dans les propriétés du type Revit."),
                        PrescriptionFromCatalog = modelText != null,
                        Composition = line.IsManual ? "Forfait saisi (pas d'éléments Revit)." : Composition(elements, maxTypes),
                        Measurement = Measurement(line, boq.PricedQuantity),
                        Derived = line.Derived.Count == 0 ? null : string.Join(" ; ", line.Derived.Select(d => d.Designation + " : " + d.Value.ToString("N2", Fr) + " " + d.Unit.Symbol()))
                    });
                }
            }
            return rows;
        }

        /// <summary>BOQ descriptif dans la presentation choisie : niveau par niveau ou par lot.</summary>
        public static List<DescriptiveRow> Build(BoqResult boq, MappingCatalog catalog, bool byLevel, IEnumerable<string> levelOrder,
            string groundLevel, IReadOnlyDictionary<string, double> elevationsM) =>
            byLevel ? BuildByLevel(boq, catalog, levelOrder, groundLevel, elevationsM) : Build(boq, catalog);

        /// <summary>
        /// BOQ descriptif NIVEAU PAR NIVEAU : pour chaque niveau (du plus bas au plus haut), ses lots par corps
        /// d'etat, puis ses articles avec la description du modele, la composition des seuls elements du niveau,
        /// la quantite et le montant de ce niveau.
        /// </summary>
        public static List<DescriptiveRow> BuildByLevel(BoqResult boq, MappingCatalog catalog = null, IEnumerable<string> levelOrder = null,
            string groundLevel = null, IReadOnlyDictionary<string, double> elevationsM = null, int maxTypes = 8)
        {
            var rows = new List<DescriptiveRow>();
            if (boq == null) return rows;
            int chapter = 0;
            foreach (var b in Engine.LevelBreakdown.Build(boq, levelOrder, null, null, null, groundLevel))
            {
                chapter++;
                string label = Engine.LevelBreakdown.Label(b.IsWithoutLevel ? null : b.Level, elevationsM);
                string header = "NIVEAU " + chapter + " — " + label;
                foreach (var lot in b.Lots)
                {
                    foreach (var a in lot.Articles.Where(x => x.Quantity != 0m))
                    {
                        BoqLine line = a.Line;
                        var elements = a.Elements.ToList();
                        string modelText = line.IsManual ? (string.IsNullOrWhiteSpace(line.Description) ? null : line.Description.Trim()) : ModelText.Describe(elements);
                        rows.Add(new DescriptiveRow
                        {
                            Code = a.Code, LotCode = lot.Code, LotDesignation = lot.Designation, Designation = line.Designation, Unit = a.Unit,
                            Trade = lot.Trade ?? Trades.Of(lot.Code), Group = line.Group, Level = b.IsWithoutLevel ? null : b.Level, LevelHeader = header, Share = a.Share,
                            Quantity = a.Quantity, UnitPrice = a.UnitPrice, Amount = a.Amount, ElementCount = elements.Select(ElementRef.Of).Distinct().Count(),
                            Prescription = modelText ?? (line.IsManual ? "Forfait saisi sans justification."
                                : "Aucune description dans le modèle : renseignez « Description » (ou « Commentaires du type ») dans les propriétés du type Revit."),
                            PrescriptionFromCatalog = modelText != null,
                            Composition = line.IsManual ? "Forfait saisi (pas d'éléments Revit)." : Composition(elements, maxTypes),
                            Measurement = Measurement(line, boq.PricedQuantity) +
                                          (a.Share < 1m ? " Part de l'article sur ce niveau : " + (a.Share * 100m).ToString("0.#", Fr) + " %." : string.Empty),
                            Derived = a.Share < 1m || line.Derived.Count == 0 ? null
                                : string.Join(" ; ", line.Derived.Select(d => d.Designation + " : " + d.Value.ToString("N2", Fr) + " " + d.Unit.Symbol()))
                        });
                    }
                }
            }
            return rows;
        }

        /// <summary>Types Revit (famille : type x nombre), materiaux et niveaux reellement presents.</summary>
        public static string Composition(IReadOnlyList<ElementQuantity> elements, int maxTypes = 8)
        {
            if (elements == null || elements.Count == 0) return "Aucun élément Revit.";
            var parts = new List<string>();
            var types = elements.GroupBy(e => PriceVariants.Label(e.Family, e.TypeName, null))
                .Select(g => (Name: g.Key, Count: g.Select(ElementRef.Of).Distinct().Count()))
                .OrderByDescending(t => t.Count).ThenBy(t => t.Name, StringComparer.CurrentCulture).ToList();
            string typeText = string.Join(", ", types.Take(maxTypes).Select(t => t.Name + " (" + t.Count + ")"));
            if (types.Count > maxTypes) typeText += " et " + (types.Count - maxTypes) + " autre(s) type(s)";
            parts.Add("Types du modèle : " + typeText + ".");
            var materials = elements.Select(e => e.Material).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().OrderBy(m => m, StringComparer.CurrentCulture).ToList();
            if (materials.Count > 0) parts.Add("Matériaux : " + string.Join(", ", materials.Take(6)) + (materials.Count > 6 ? "…" : string.Empty) + ".");
            var levels = elements.Select(e => e.Level).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct().ToList();
            if (levels.Count > 0) parts.Add("Niveaux : " + string.Join(", ", levels.Take(8)) + (levels.Count > 8 ? "…" : string.Empty) + ".");
            return string.Join(" ", parts);
        }

        /// <summary>Mode de metre : unite, origine de la mesure, coefficients, quantite valorisee, fiabilite.</summary>
        public static string Measurement(BoqLine line, PricedQuantity priced)
        {
            string how;
            switch (line.Unit)
            {
                case BoqUnit.CubicMeter: how = "Volume (m³) mesuré sur la géométrie des éléments Revit"; break;
                case BoqUnit.SquareMeter: how = "Surface (m²) mesurée sur les éléments Revit"; break;
                case BoqUnit.LinearMeter: how = "Longueur (ml) mesurée sur les éléments Revit"; break;
                case BoqUnit.Kilogram: how = "Masse (kg) calculée à partir du modèle (ratio ou profils)"; break;
                case BoqUnit.Each: how = "Nombre d'unités (U) compté dans le modèle"; break;
                default: how = "Quantité (" + line.Unit.Symbol() + ") tirée du modèle"; break;
            }
            if (line.IsManual) how = "Forfait saisi dans l'extension";
            var s = new List<string> { how + "." };
            if (line.EstimatedNetQuantity > 0m && line.NetQuantity > 0m)
                s.Add("Dont " + (line.EstimatedNetQuantity / line.NetQuantity * 100m).ToString("0", Fr) + " % estimés (signalés comme tels).");
            if (line.Coefficients.Count > 0)
                s.Add("Coefficients : " + string.Join(", ", line.Coefficients.Select(c => c.Designation + " ×" + c.Value.ToString("0.###", Fr))) + ".");
            s.Add("Quantité valorisée : " + (priced == PricedQuantity.Nette ? "nette en place (pertes incluses dans le prix)" : "brute (coefficients appliqués)") + ".");
            s.Add("Fiabilité : " + ReliabilityText(line.Reliability) + ".");
            return string.Join(" ", s);
        }

        private static string ReliabilityText(Reliability r) =>
            r == Reliability.Measured ? "mesuré" : r == Reliability.Manual ? "forfait saisi" : r == Reliability.Estimated ? "estimé" : "manquant";

        /// <summary>
        /// Texte de prescription TYPE selon la nature de l'ouvrage (lot et mots de la designation), quand le
        /// catalogue n'en donne pas : formulation generique, a preciser dans le CCTP du projet.
        /// </summary>
        public static string DefaultPrescription(string lot, string designation, BoqUnit unit, bool manual = false)
        {
            string d = (designation ?? string.Empty).ToLowerInvariant().Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e').Replace('ç', 'c').Replace('à', 'a');
            bool Has(params string[] k) => k.Any(x => d.Contains(x));
            string t;
            if (manual) t = "Prestation au forfait, selon le descriptif établi par l'entreprise.";
            else if (Has("demolition", "depose")) t = "Démolition ou dépose soignée, y compris tri, chargement, évacuation des gravats en décharge agréée et protection des ouvrages conservés.";
            else if (Has("fouille", "terrass", "deblai")) t = "Exécution de fouilles en terrain de toute nature, y compris dressement des parois et du fond, étaiement si nécessaire, épuisement des eaux et jet sur berge ou chargement.";
            else if (Has("remblai")) t = "Remblai en matériaux sélectionnés, mis en œuvre par couches successives compactées, y compris réglage.";
            else if (Has("evacuation")) t = "Chargement, transport et mise en décharge agréée des terres excédentaires, foisonnement compris.";
            else if (Has("herisson", "proprete")) t = "Fourniture et mise en œuvre conformes au CCTP, y compris réglage et compactage du support.";
            else if (Has("coffrage")) t = "Coffrage ordinaire ou soigné selon parement, y compris étaiement, huile de décoffrage, décoffrage, nettoyage et toutes sujétions.";
            else if (Has("armature", "acier", "ferraill", "treillis")) t = "Fourniture, façonnage et pose d'aciers pour béton armé (HA / treillis soudés) selon plans d'exécution, y compris ligatures, cales, recouvrements et chutes.";
            else if (Has("beton", "voile", "dalle", "poteau", "poutre", "semelle", "longrine", "chainage", "linteau")) t = "Fourniture et mise en œuvre de béton de la classe prescrite au CCTP, y compris vibration, cure, réservations et toutes sujétions de mise en œuvre (coffrage et armatures en articles séparés si indiqués).";
            else if (Has("charpente", "profil", "assemblage", "boulon", "metallique")) t = "Fourniture, fabrication, protection anticorrosion et montage de charpente métallique, y compris assemblages, boulonnerie et réglages.";
            else if (Lot(lot, "05") || Has("maconnerie", "bloc", "agglo", "brique", "parpaing")) t = "Maçonnerie en éléments du type prescrit, hourdés au mortier de ciment, y compris joints, chaînages d'angle, coupes et toutes sujétions.";
            else if (Lot(lot, "06") || Has("toiture", "couverture", "etanch", "tole", "tuile")) t = "Fourniture et pose de couverture / étanchéité selon CCTP, y compris fixations, relevés, accessoires et raccords.";
            else if (Lot(lot, "07") || Has("porte", "fenetre", "menuiserie", "chassis", "baie")) t = "Fourniture et pose de menuiserie du type indiqué, y compris pré-cadre ou scellement, quincaillerie, joints, réglage et protection.";
            else if (Has("enduit", "crepi")) t = "Enduit au mortier de ciment en deux ou trois couches, dressé et taloché, y compris baguettes d'angle et protection.";
            else if (Has("chape")) t = "Chape au mortier de ciment dressée à la règle, y compris joints de fractionnement.";
            else if (Has("carrel", "faience", "revetement", "plinthe")) t = "Fourniture et pose de revêtement du type prescrit, collé ou scellé, y compris joints, coupes, plinthes si indiquées et nettoyage.";
            else if (Has("peinture")) t = "Peinture en deux couches minimum sur fond préparé (rebouchage, ponçage, impression), y compris protections.";
            else if (Has("faux plafond", "plafond")) t = "Faux-plafond du type prescrit, y compris ossature, suspentes et finitions.";
            else if (Lot(lot, "09") || Has("plomb", "sanitaire", "tuyau", "canalisation", "evier", "lavabo", "wc")) t = "Fourniture et pose d'installations de plomberie-sanitaire, y compris raccordements, essais d'étanchéité et mise en service.";
            else if (Lot(lot, "10") || Has("electr", "cable", "luminaire", "prise", "tableau")) t = "Fourniture et pose d'installations électriques conformes aux normes en vigueur, y compris raccordements, repérage, essais et mise en service.";
            else if (Lot(lot, "12") || Has("ventil", "climat", "gaine")) t = "Fourniture et pose d'équipements de ventilation / climatisation, y compris raccordements, réglages et mise en service.";
            else if (Lot(lot, "11") || Has("voirie", "vrd", "assainissement", "regard")) t = "Travaux de VRD selon CCTP, y compris terrassements, lits de pose, remblais et raccordements.";
            else t = "Fourniture et mise en œuvre conformes au CCTP et aux règles de l'art, y compris toutes sujétions.";
            return t + " (Texte type à préciser dans le CCTP du projet.)";
        }

        private static bool Lot(string lot, string code) => string.Equals(lot, code, StringComparison.Ordinal);
    }
}
