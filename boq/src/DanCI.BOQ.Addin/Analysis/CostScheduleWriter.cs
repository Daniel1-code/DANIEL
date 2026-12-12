using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// 0.232.0 : nomenclature Revit « DanCI — Coût par élément », toutes catégories, construite sur les
    /// parametres DanCI ecrits sur les elements : categorie, famille et type, lot, code, unite, PU, montant,
    /// prix renseigne ou manquant, CO2. Seuls les elements portant un code DanCI sont listes ; groupes par
    /// lot avec sous-total, total general. Une nomenclature existante du meme nom est MISE A JOUR (elle reste
    /// posee sur ses feuilles). A appeler dans une transaction, apres la liaison des parametres.
    /// </summary>
    internal static class CostScheduleWriter
    {
        public const string Name = "DanCI — Coût par élément";

        /// <summary>(nom du parametre partage DanCI, en-tete de colonne, total ?) dans l'ordre des colonnes.</summary>
        private static readonly (string Param, string Heading, bool Total)[] Shared =
        {
            ("DanCI_BOQ_Lot", "Lot", false),
            ("DanCI_BOQ_Code", "Code BOQ", false),
            ("DanCI_BOQ_Unite", "Unité", false),
            ("DanCI_BOQ_PU", "PU", false),
            ("DanCI_BOQ_Montant", "Montant", true),
            ("DanCI_BOQ_Prix", "Prix", false),
            ("DanCI_BOQ_CO2", "kg CO2e", true),
            ("DanCI_BOQ_Detail", "Détail", false)
        };

        /// <summary>Cree ou met a jour la nomenclature ; renvoie un message d'avertissement, ou null si tout va bien.</summary>
        public static string Write(Document doc)
        {
            ViewSchedule vs = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                .FirstOrDefault(v => !v.IsTemplate && v.Name == Name);
            if (vs == null)
            {
                vs = ViewSchedule.CreateSchedule(doc, ElementId.InvalidElementId); // toutes categories
                vs.Name = Name;
            }
            if (vs.ViewTemplateId != ElementId.InvalidElementId)
            {
                vs.ViewTemplateId = ElementId.InvalidElementId;
            }
            ScheduleDefinition def = vs.Definition;
            def.ClearFilters();
            def.ClearSortGroupFields();
            while (def.GetFieldCount() > 0)
            {
                def.RemoveField(0);
            }

            IList<SchedulableField> available = def.GetSchedulableFields();
            var missing = new List<string>();
            AddBuiltIn(def, available, BuiltInParameter.ELEM_CATEGORY_PARAM, "Catégorie");
            AddBuiltIn(def, available, BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM, "Famille et type");
            var fields = new Dictionary<string, ScheduleField>(StringComparer.Ordinal);
            foreach (var (param, heading, total) in Shared)
            {
                SharedParameterElement spe = new FilteredElementCollector(doc).OfClass(typeof(SharedParameterElement))
                    .Cast<SharedParameterElement>().FirstOrDefault(p => p.Name == param);
                SchedulableField sf = spe == null ? null : available.FirstOrDefault(f => f.ParameterId == spe.Id);
                if (sf == null)
                {
                    missing.Add(param);
                    continue;
                }
                ScheduleField field = def.AddField(sf);
                field.ColumnHeading = heading;
                if (total)
                {
                    try
                    {
                        if (field.CanTotal()) field.DisplayType = ScheduleFieldDisplayType.Totals;
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        // colonne sans total : le reste de la nomenclature reste utile
                    }
                }
                fields[param] = field;
            }
            if (!fields.TryGetValue("DanCI_BOQ_Code", out ScheduleField code))
            {
                return "Nomenclature « " + Name + " » sans colonne de code : paramètre DanCI_BOQ_Code introuvable.";
            }

            // Seulement les elements metres par DanCI.
            def.AddFilter(new ScheduleFilter(code.FieldId, ScheduleFilterType.HasValue));
            if (fields.TryGetValue("DanCI_BOQ_Lot", out ScheduleField lot))
            {
                def.AddSortGroupField(new ScheduleSortGroupField(lot.FieldId, ScheduleSortOrder.Ascending)
                {
                    ShowHeader = true, ShowFooter = true, ShowFooterTitle = true, ShowFooterCount = true, ShowBlankLine = true
                });
            }
            def.AddSortGroupField(new ScheduleSortGroupField(code.FieldId, ScheduleSortOrder.Ascending));
            def.IsItemized = true;
            def.ShowGrandTotal = true;
            def.ShowGrandTotalTitle = true;
            def.ShowGrandTotalCount = true;
            return missing.Count == 0 ? null : "colonnes absentes : " + string.Join(", ", missing);
        }

        private static void AddBuiltIn(ScheduleDefinition def, IList<SchedulableField> available, BuiltInParameter bip, string heading)
        {
            SchedulableField sf = available.FirstOrDefault(f => f.ParameterId == new ElementId(bip));
            if (sf == null) return;
            def.AddField(sf).ColumnHeading = heading;
        }
    }
}
