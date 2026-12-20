using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using DanCI.BOQ.Core.Dashboard;
using DanCI.BOQ.Core.Diagnostics;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Addin.Analysis
{
    /// <summary>
    /// Ecrit DanCI_BOQ_Code, DanCI_BOQ_Lot et (0.230.0) le prix : PU, unite, montant, statut du prix et detail,
    /// sur les elements metres. SEULE operation de
    /// l'extension qui modifie le modele : un groupe de transactions nomme, assimile en UNE
    /// annulation (Ctrl+Z), et lance uniquement a la demande explicite de l'utilisateur.
    ///
    /// Parametres partages a GUID FIXES (memes parametres dans tous les projets DanCI) :
    ///  - DanCI_BOQ_Code, DanCI_BOQ_Lot (texte, instance) : ecrits ici ;
    ///  - DanCI_BOQ_PU, DanCI_BOQ_Montant (devise, instance), DanCI_BOQ_Unite, DanCI_BOQ_Prix
    ///    (« Renseigné » / « Manquant »), DanCI_BOQ_Detail (texte, instance) : ecrits ici. Le montant est la
    ///    part de l'element dans chaque ligne, au prorata de sa quantite : la somme des elements d'une ligne
    ///    redonne le montant de la ligne. Sans prix : PU et montant vides, jamais inventes ;
    ///  - DanCI_BOQ_Exclure (Oui/Non, instance) : a cocher par l'utilisateur pour exclure un element ;
    ///  - DanCI_BOQ_Revision (texte, Informations sur le projet) : indice de revision du devis.
    /// Le fichier de parametres partages de l'utilisateur est restaure apres l'operation.
    /// </summary>
    internal static class ModelParameterWriter
    {
        public const string GroupName = "DanCI BOQ";

        private sealed class ParamDef
        {
            public string Name;
            public Guid Guid;
            public ForgeTypeId Spec;
            public string Description;
            public bool ProjectInfo;
        }

        private static readonly ParamDef Code = new ParamDef
        {
            Name = "DanCI_BOQ_Code", Guid = new Guid("cc3d0b30-b46b-47b9-80c8-41bb646cf62a"), Spec = SpecTypeId.String.Text,
            Description = "Code(s) des articles du BOQ DanCI auxquels l'élément contribue (écrit par l'extension)."
        };

        private static readonly ParamDef Lot = new ParamDef
        {
            Name = "DanCI_BOQ_Lot", Guid = new Guid("a7338b6b-11a8-48ef-9046-b2c346da5d33"), Spec = SpecTypeId.String.Text,
            Description = "Lot(s) du BOQ DanCI de l'élément (écrit par l'extension)."
        };

        private static readonly ParamDef UnitPrice = new ParamDef
        {
            Name = "DanCI_BOQ_PU", Guid = new Guid("5cee830f-284b-4bb5-813f-410ef8e67cfb"), Spec = SpecTypeId.Currency,
            Description = "Prix unitaire de l'article principal de l'élément dans le BOQ DanCI (vide si sans prix)."
        };

        private static readonly ParamDef Amount = new ParamDef
        {
            Name = "DanCI_BOQ_Montant", Guid = new Guid("9d0c65d9-fe01-49b4-9ac8-b885d0260b27"), Spec = SpecTypeId.Currency,
            Description = "Part du montant du BOQ DanCI portée par l'élément (prorata de sa quantité ; lignes chiffrées seulement)."
        };

        private static readonly ParamDef Unit = new ParamDef
        {
            Name = "DanCI_BOQ_Unite", Guid = new Guid("a2098e9e-e825-4c00-87c1-213076c3420f"), Spec = SpecTypeId.String.Text,
            Description = "Unité de l'article principal de l'élément (m³, m², ml, U…)."
        };

        private static readonly ParamDef PriceState = new ParamDef
        {
            Name = "DanCI_BOQ_Prix", Guid = new Guid("f602b11f-9370-439c-916a-e39abfbc7e4f"), Spec = SpecTypeId.String.Text,
            Description = "« Renseigné » si toutes les lignes de l'élément ont un prix, « Manquant » sinon."
        };

        private static readonly ParamDef Detail = new ParamDef
        {
            Name = "DanCI_BOQ_Detail", Guid = new Guid("2e90b570-53ec-4534-97ff-2511ca30ab27"), Spec = SpecTypeId.String.Text,
            Description = "Détail par article : quantité × PU = montant (ou « sans prix »)."
        };

        private static readonly ParamDef Carbon = new ParamDef
        {
            Name = "DanCI_BOQ_CO2", Guid = new Guid("0c6b3666-e4f8-4e69-8d56-c94899064ed2"), Spec = SpecTypeId.Number,
            Description = "kg CO2e des matériaux de l'élément (bilan carbone DanCI, A1-A3 ; vide si un de ses ouvrages n'a pas de facteur)."
        };

        public const string PriceKnown = "Renseigné";
        public const string PriceMissing = "Manquant";
        public const string NoPriceFilterName = "DanCI — Sans prix";

        private static readonly ParamDef Exclude = new ParamDef
        {
            Name = "DanCI_BOQ_Exclure", Guid = new Guid("e88fc127-a3db-4bb0-8ac3-d6ffe9fc3aa2"), Spec = SpecTypeId.Boolean.YesNo,
            Description = "Cocher pour exclure l'élément du métré DanCI."
        };

        private static readonly ParamDef Revision = new ParamDef
        {
            Name = "DanCI_BOQ_Revision", Guid = new Guid("743b4982-19ea-4079-a89a-9b07fdd65818"), Spec = SpecTypeId.String.Text,
            Description = "Indice de révision du BOQ DanCI (page de garde).", ProjectInfo = true
        };

        /// <summary>Categories auxquelles DanCI_BOQ_Exclure est toujours lie.</summary>
        private static readonly BuiltInCategory[] ModelCategories =
        {
            BuiltInCategory.OST_StructuralFoundation, BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming,
            BuiltInCategory.OST_Floors, BuiltInCategory.OST_Walls, BuiltInCategory.OST_Stairs, BuiltInCategory.OST_StairsRuns,
            BuiltInCategory.OST_StairsLandings, BuiltInCategory.OST_Roofs, BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows,
            BuiltInCategory.OST_Rebar, BuiltInCategory.OST_GenericModel, BuiltInCategory.OST_Parts
        };

        public sealed class WriteResult
        {
            public int Written;
            public int Unchanged;
            public int SkippedLinked;
            public int SkippedOwnedByOthers;
            public int Failed;
            public int Priced;
            public int Unpriced;
            public bool FilterCreated;
            public bool ScheduleWritten;
            public string ScheduleWarning;
            public string Error;
        }

        /// <summary>Elements du modele hote a ecrire : ElementId -&gt; cout (codes, lots, parts chiffrees).</summary>
        public static Dictionary<long, ElementCost> Plan(BoqResult boq, out int linked)
        {
            var plan = new Dictionary<long, ElementCost>();
            linked = 0;
            foreach (ElementCost c in ElementCosts.Build(boq))
            {
                if (c.Ref.IsLinked)
                {
                    linked += c.Parts.Count;
                    continue;
                }
                plan[c.Ref.ElementId] = c;
            }
            return plan;
        }

        public static WriteResult Write(Application app, Document doc, BoqResult boq, DanCI.BOQ.Core.Carbon.CarbonResult carbon = null)
        {
            var result = new WriteResult();
            var plan = Plan(boq, out result.SkippedLinked);

            string conflict = NameConflict(doc);
            if (conflict != null)
            {
                result.Error = conflict;
                return result;
            }

            var elements = plan.Keys.Select(id => doc.GetElement(new ElementId(id))).Where(e => e != null).ToList();
            var categories = new HashSet<long>(elements.Where(e => e.Category != null).Select(e => e.Category.Id.Value));

            using (var group = new TransactionGroup(doc, "DanCI BOQ — écriture des codes BOQ"))
            {
                group.Start();

                using (var t = new Transaction(doc, "DanCI BOQ — paramètres partagés"))
                {
                    t.Start();
                    EnsureParameters(app, doc, categories);
                    t.Commit();
                }

                using (var t = new Transaction(doc, "DanCI BOQ — codes et lots"))
                {
                    t.Start();
                    foreach (Element e in elements)
                    {
                        if (doc.IsWorkshared && WorksharingUtils.GetCheckoutStatus(doc, e.Id) == CheckoutStatus.OwnedByOtherUser)
                        {
                            result.SkippedOwnedByOthers++;
                            continue;
                        }
                        ElementCost cost = plan[e.Id.Value];
                        decimal? co2 = null;
                        if (carbon != null && !carbon.NoFactorElements.Contains(cost.Ref) && carbon.PerElement.TryGetValue(cost.Ref, out decimal kg)) co2 = kg;
                        switch (WriteOne(e, cost, carbon != null, co2))
                        {
                            case 0: result.Unchanged++; break;
                            case 1: result.Written++; break;
                            default: result.Failed++; continue;
                        }
                        if (cost.MissingPrice) result.Unpriced++;
                        else result.Priced++;
                    }
                    t.Commit();
                }

                using (var t = new Transaction(doc, "DanCI BOQ — filtre sans prix"))
                {
                    t.Start();
                    try
                    {
                        result.FilterCreated = EnsureNoPriceFilter(doc);
                        t.Commit();
                    }
                    catch (Exception ex)
                    {
                        t.RollBack(); // le filtre est un plus : son echec n'annule pas l'ecriture des prix
                        BoqLog.Warn("Filtre « " + NoPriceFilterName + " » non créé : " + ex.Message);
                    }
                }

                using (var t = new Transaction(doc, "DanCI BOQ — nomenclature des coûts"))
                {
                    t.Start();
                    try
                    {
                        result.ScheduleWarning = CostScheduleWriter.Write(doc);
                        t.Commit();
                        result.ScheduleWritten = true;
                    }
                    catch (Exception ex)
                    {
                        t.RollBack(); // la nomenclature est un plus : son echec n'annule pas l'ecriture des prix
                        result.ScheduleWarning = ex.Message;
                        BoqLog.Warn("Nomenclature « " + CostScheduleWriter.Name + " » non créée : " + ex.Message);
                    }
                }

                group.Assimilate();
            }
            BoqLog.Info("Codes et prix BOQ écrits : " + result.Written + " élément(s), " + result.Unchanged + " inchangé(s), " +
                        result.Failed + " échec(s), " + result.SkippedOwnedByOthers + " emprunté(s) par d'autres, " +
                        result.SkippedLinked + " contribution(s) de liens non modifiables ; " + result.Priced + " chiffré(s), " +
                        result.Unpriced + " sans prix.");
            return result;
        }

        /// <summary>Ecrit les 7 (ou 8 avec le carbone) valeurs d'un element : 0 inchange, 1 ecrit, -1 echec (parametre absent ou en lecture seule).</summary>
        private static int WriteOne(Element e, ElementCost cost, bool withCarbon, decimal? co2)
        {
            ElementCostPart main = cost.Main;
            bool priced = !cost.MissingPrice;
            var texts = new (ParamDef Def, string Value)[]
            {
                (Code, string.Join("; ", cost.Codes)),
                (Lot, string.Join("; ", cost.Lots)),
                (Unit, main == null ? string.Empty : main.Unit.Symbol()),
                (PriceState, priced ? PriceKnown : PriceMissing),
                (Detail, cost.Detail)
            };
            // PU de l'article principal s'il a un prix ; montant seulement si TOUTES les lignes sont chiffrees
            // (sinon ce ne serait qu'un minorant, trompeur dans une nomenclature).
            var numbers = new (ParamDef Def, double? Value)[]
            {
                (UnitPrice, main?.UnitPrice.HasValue == true ? (double)main.UnitPrice.Value : (double?)null),
                (Amount, priced ? (double)cost.Amount : (double?)null)
            };
            if (withCarbon)
            {
                numbers = numbers.Concat(new[] { (Carbon, co2.HasValue ? (double)co2.Value : (double?)null) }).ToArray();
            }
            var parameters = new List<Parameter>();
            foreach (ParamDef d in texts.Select(x => x.Def).Concat(numbers.Select(x => x.Def)))
            {
                Parameter p = e.get_Parameter(d.Guid);
                if (p == null || p.IsReadOnly) return -1;
                parameters.Add(p);
            }
            bool changed = false;
            for (int i = 0; i < texts.Length; i++)
            {
                Parameter p = parameters[i];
                if ((p.AsString() ?? string.Empty) == texts[i].Value) continue;
                if (!p.Set(texts[i].Value)) return -1;
                changed = true;
            }
            for (int i = 0; i < numbers.Length; i++)
            {
                Parameter p = parameters[texts.Length + i];
                double? v = numbers[i].Value;
                if (v.HasValue)
                {
                    if (p.HasValue && Math.Abs(p.AsDouble() - v.Value) < 0.005) continue;
                    if (!p.Set(v.Value)) return -1;
                    changed = true;
                }
                else if (p.HasValue)
                {
                    try
                    {
                        p.ClearValue(); // plus de prix : on vide, on ne laisse pas un ancien PU
                    }
                    catch (Autodesk.Revit.Exceptions.ApplicationException)
                    {
                        if (!p.Set(0.0)) return -1;
                    }
                    changed = true;
                }
            }
            return changed ? 1 : 0;
        }

        /// <summary>
        /// Filtre de vue « DanCI — Sans prix » (DanCI_BOQ_Prix = « Manquant ») sur les categories ou le
        /// parametre est lie : a ajouter a n'importe quelle vue (Visibilite/Graphismes → Filtres) pour colorer,
        /// masquer ou isoler les elements sans prix. Cree, ou mis a jour s'il existe deja.
        /// </summary>
        private static bool EnsureNoPriceFilter(Document doc)
        {
            SharedParameterElement spe = SharedParameterElement.Lookup(doc, PriceState.Guid);
            if (spe == null) return false;
            var binding = doc.ParameterBindings.get_Item(spe.GetDefinition()) as ElementBinding;
            if (binding?.Categories == null) return false;
            var filterable = new HashSet<ElementId>(ParameterFilterUtilities.GetAllFilterableCategories());
            var categories = new List<ElementId>();
            foreach (Category c in binding.Categories)
            {
                if (filterable.Contains(c.Id)) categories.Add(c.Id);
            }
            if (categories.Count == 0) return false;
            var rule = new ElementParameterFilter(ParameterFilterRuleFactory.CreateEqualsRule(spe.Id, PriceMissing));
            ParameterFilterElement existing = new FilteredElementCollector(doc).OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>().FirstOrDefault(f => f.Name == NoPriceFilterName);
            if (existing == null)
            {
                ParameterFilterElement.Create(doc, NoPriceFilterName, categories, rule);
            }
            else
            {
                existing.SetCategories(categories);
                existing.SetElementFilter(rule);
            }
            return true;
        }

        /// <summary>Un parametre de projet NON partage du meme nom empecherait la liaison : refus explicite.</summary>
        private static string NameConflict(Document doc)
        {
            var ours = new[] { Code, Lot, UnitPrice, Amount, Unit, PriceState, Detail, Carbon, Exclude, Revision };
            DefinitionBindingMapIterator it = doc.ParameterBindings.ForwardIterator();
            while (it.MoveNext())
            {
                Definition d = it.Key;
                ParamDef match = ours.FirstOrDefault(o => o.Name == d.Name);
                if (match == null)
                {
                    continue;
                }
                bool sameShared = d is InternalDefinition internalDef &&
                                  doc.GetElement(internalDef.Id) is SharedParameterElement spe && spe.GuidValue == match.Guid;
                if (!sameShared)
                {
                    return "Un paramètre de projet « " + d.Name + " » existe déjà mais n'est pas le paramètre partagé DanCI " +
                           "(GUID différent). Supprimez-le ou renommez-le (Gérer → Paramètres du projet), puis recommencez. Rien n'a été modifié.";
                }
            }
            return null;
        }

        private static void EnsureParameters(Application app, Document doc, HashSet<long> usedCategories)
        {
            string original = app.SharedParametersFilename;
            string ours = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DanCI", "BOQ", "DanCI_BOQ_parametres_partages.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(ours));
            if (!File.Exists(ours))
            {
                File.WriteAllText(ours, string.Empty);
            }
            try
            {
                app.SharedParametersFilename = ours;
                DefinitionFile file = app.OpenSharedParameterFile();
                if (file == null)
                {
                    throw new InvalidOperationException("Fichier de paramètres partagés DanCI illisible : " + ours);
                }
                DefinitionGroup group = file.Groups.get_Item(GroupName) ?? file.Groups.Create(GroupName);

                var model = new HashSet<long>(usedCategories);
                foreach (BuiltInCategory bic in ModelCategories)
                {
                    model.Add((long)bic);
                }

                Bind(app, doc, group, Code, usedCategories);
                Bind(app, doc, group, Lot, usedCategories);
                Bind(app, doc, group, UnitPrice, usedCategories);
                Bind(app, doc, group, Amount, usedCategories);
                Bind(app, doc, group, Unit, usedCategories);
                Bind(app, doc, group, PriceState, usedCategories);
                Bind(app, doc, group, Detail, usedCategories);
                Bind(app, doc, group, Carbon, usedCategories);
                Bind(app, doc, group, Exclude, model);
                Bind(app, doc, group, Revision, new HashSet<long> { (long)BuiltInCategory.OST_ProjectInformation });
            }
            finally
            {
                try
                {
                    app.SharedParametersFilename = original ?? string.Empty;
                }
                catch (Exception ex)
                {
                    BoqLog.Warn("Fichier de paramètres partagés de l'utilisateur non restauré : " + ex.Message);
                }
            }
        }

        private static void Bind(Application app, Document doc, DefinitionGroup group, ParamDef p, HashSet<long> categoryIds)
        {
            Definition def = group.Definitions.get_Item(p.Name) ?? group.Definitions.Create(
                new ExternalDefinitionCreationOptions(p.Name, p.Spec) { GUID = p.Guid, Description = p.Description, UserModifiable = true });
            if (def is ExternalDefinition ext && ext.GUID != p.Guid)
            {
                throw new InvalidOperationException("Le fichier de paramètres partagés DanCI contient « " + p.Name +
                                                    " » avec un autre GUID : supprimez " + "%AppData%\\DanCI\\BOQ\\DanCI_BOQ_parametres_partages.txt et recommencez.");
            }

            CategorySet set = app.Create.NewCategorySet();
            var existing = (SharedParameterElement.Lookup(doc, p.Guid) != null)
                ? doc.ParameterBindings.get_Item(def) as InstanceBinding
                : null;
            if (existing?.Categories != null)
            {
                foreach (Category c in existing.Categories)
                {
                    set.Insert(c);
                }
            }
            foreach (long id in categoryIds)
            {
                Category c = Category.GetCategory(doc, new ElementId(id));
                if (c != null && c.AllowsBoundParameters && !set.Contains(c))
                {
                    set.Insert(c);
                }
            }
            InstanceBinding binding = app.Create.NewInstanceBinding(set);
            if (existing == null)
            {
                doc.ParameterBindings.Insert(def, binding, GroupTypeId.Data);
            }
            else
            {
                doc.ParameterBindings.ReInsert(def, binding, GroupTypeId.Data);
            }
        }
    }
}
