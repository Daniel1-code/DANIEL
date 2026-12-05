using System;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Extraction;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class ModelNamesTests
    {
        private static ElementQuantity Q(long id, string cat, string label, string family, string type, double v, string level) => new ElementQuantity
        {
            ElementId = id, Category = cat, CategoryLabel = label, Kind = QuantityKinds.ConcreteVolume, Unit = BoqUnit.CubicMeter, Value = v,
            Material = "Béton C25/30", Family = family, TypeName = type, Level = level, MethodCode = "T"
        };

        [Fact]
        public void Lignes_lots_et_taches_portent_les_noms_du_modele()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            Assert.True(c.Settings.ModelDesignations);
            BoqResult boq = new BoqEngine().Build(new[]
            {
                Q(1, "OST_StructuralColumns", "Poteaux porteurs", "Poteau béton", "30x30", 4, "RDC"),
                Q(2, "OST_StructuralColumns", "Poteaux porteurs", "Poteau béton", "30x30", 4, "Étage 1"),
                Q(3, "OST_StructuralFraming", "Ossature", "Poutre béton", "20x40", 6, "RDC")
            }, c);
            Assert.True(boq.ModelDesignations);
            BoqLotResult lot = boq.Lots.Single(l => l.Code == "03");
            Assert.Equal("Gros œuvre / Superstructure béton armé", lot.Designation);      // terme de metier du catalogue
            Assert.Contains(lot.Lines, l => l.Designation.StartsWith("Poteau béton : 30x30 — Béton C25/30") && l.Designation.Contains("2 U"));
            Assert.Contains(lot.Lines, l => l.Designation.StartsWith("Coffrage — ") || l.Designation.StartsWith("Poutre béton : 20x40"));

            WorkPlan plan = WorkPlanner.Build(boq, new[] { "RDC", "Étage 1" }, "RDC", c.Planning, new DateTime(2027, 1, 4));
            PlanTask rdc = plan.Tasks.Single(t => t.Lot == "03" && t.Level == "RDC");
            Assert.Equal("RDC · Gros œuvre / Superstructure béton armé (Ossature, Poteaux porteurs)", rdc.Name); // a egalite : ordre alphabetique
            PlanTask e1 = plan.Tasks.Single(t => t.Lot == "03" && t.Level == "Étage 1");
            Assert.Equal("Étage 1 · Gros œuvre / Superstructure béton armé (Poteaux porteurs)", e1.Name);
            Assert.DoesNotContain(plan.Tasks, t => t.Name.Contains("Installation de chantier"));
            // Jalons nommes d'apres le modele : fin de la tache qui les determine.
            Assert.Contains(plan.Milestones, m => m.Name == "Fin — RDC · Gros œuvre / Superstructure béton armé (Ossature, Poteaux porteurs)" && m.Level == "RDC");
            Assert.Contains(plan.Milestones, m => m.Name == "Fin — Étage 1 · Gros œuvre / Superstructure béton armé (Poteaux porteurs)");
            Assert.Contains(plan.Milestones, m => m.Name.EndsWith("(dernière tâche du modèle)") && m.Date == plan.FinishDate);
            Assert.DoesNotContain(plan.Milestones, m => m.Name.Contains("gros œuvre") || m.Name.Contains("Réception"));
        }

        private static ElementQuantity D(long id, string cat, string family, string type, double v, string level, params (string, string)[] p)
        {
            var q = Q(id, cat, null, family, type, v, level);
            foreach (var (k, val) in p) q.Parameters[k] = val;
            return q;
        }

        [Fact]
        public void Gros_oeuvre_detaille_et_terrassement_precise()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            var quantities = new System.Collections.Generic.List<ElementQuantity>
            {
                // Poteaux : section et hauteur lues dans Revit, nombre ; un poteau a deux materiaux compte une fois.
                D(1, "OST_StructuralColumns", "Poteau béton", "30x30", 0.27, "RDC", (StructuralDims.SectionCm, "30 × 30"), (StructuralDims.HeightM, "3")),
                D(2, "OST_StructuralColumns", "Poteau béton", "30x30", 0.27, "RDC", (StructuralDims.SectionCm, "30 × 30"), (StructuralDims.HeightM, "3")),
                // Poutres : section et longueur totale.
                D(3, "OST_StructuralFraming", "Poutre béton", "20x40", 0.4, "RDC", (StructuralDims.SectionCm, "20 × 40"), (StructuralDims.LengthM, "5")),
                D(4, "OST_StructuralFraming", "Poutre béton", "20x40", 0.32, "RDC", (StructuralDims.SectionCm, "20 × 40"), (StructuralDims.LengthM, "4")),
            };
            // Fouilles : sous poteau, sous mur, volume enterre.
            ElementQuantity Fouille(long id, string kind) => new ElementQuantity
            {
                ElementId = id, Category = "OST_StructuralFoundation", Kind = QuantityKinds.Excavation, Unit = BoqUnit.CubicMeter, Value = 1.5,
                Family = "Semelle", TypeName = "S1", Level = "Fondation", MethodCode = "T", Reliability = Reliability.Estimated, Assumption = "test",
                Parameters = new System.Collections.Generic.Dictionary<string, string> { [ExcavationKinds.Parameter] = kind }
            };
            quantities.Add(Fouille(10, ExcavationKinds.UnderColumn));
            quantities.Add(Fouille(11, ExcavationKinds.Buried));
            BoqResult boq = new BoqEngine().Build(quantities, c);
            var lines = boq.AllLines.ToList();
            Assert.Contains(lines, l => l.Designation == "Poteau béton : 30x30 — Béton C25/30 — section 30 × 30 cm, hauteur 3,00 m, 2 U");
            Assert.Contains(lines, l => l.Designation == "Poutre béton : 20x40 — Béton C25/30 — section 20 × 40 cm, longueur totale 9,00 ml, 2 U");
            Assert.Contains(lines, l => l.ArticleCode == "01.07" && l.Designation.StartsWith("Fouille sous poteau — Semelle : S1"));
            Assert.Contains(lines, l => l.ArticleCode == "01.08" && l.Designation.StartsWith("Excavation du volume enterré — Semelle : S1"));
            Assert.Equal("Terrassements", boq.Lots.Single(l => l.Code == "01").Designation.Split(' ')[0].TrimEnd(','));
        }

        [Fact]
        public void Finitions_et_dallage_estimes_gardent_leur_nature()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            Assert.False(c.Extraction.EstimatedFinishes.Enabled);
            Assert.False(c.Extraction.SecondWork.Skirtings);
            ElementQuantity Room(long id, string name, double m2) => new ElementQuantity
            {
                ElementId = id, Category = "OST_Rooms", CategoryLabel = "Pièces", Kind = QuantityKinds.FloorFinish, Unit = BoqUnit.SquareMeter, Value = m2,
                Material = "Carrelage de sol (estimé)", TypeName = name, Level = "RDC", MethodCode = "ROOM_AREA", Reliability = Reliability.Estimated, Assumption = "test",
                Parameters = new System.Collections.Generic.Dictionary<string, string> { [EstimatedFinishes.Parameter] = EstimatedFinishes.Floor, ["FinitionEstimee"] = "Sol" }
            };
            var wall = new ElementQuantity
            {
                ElementId = 9, Category = "OST_Walls", CategoryLabel = "Murs", Kind = QuantityKinds.Plaster, Unit = BoqUnit.SquareMeter, Value = 30,
                Material = "Enduit intérieur (estimé)", Family = "Mur de base", TypeName = "Mur 20", Level = "RDC", MethodCode = "T", Reliability = Reliability.Estimated, Assumption = "test",
                Parameters = new System.Collections.Generic.Dictionary<string, string> { [EstimatedFinishes.Parameter] = EstimatedFinishes.Interior, ["FinitionEstimee"] = "Interieur" }
            };
            BoqResult boq = new BoqEngine().Build(new[] { Room(1, "Salon", 20), Room(2, "Chambre", 12), wall }, c);
            var lines = boq.AllLines.ToList();
            // Pieces : une seule ligne par article, comme avant (pas une ligne par piece).
            Assert.Single(lines, l => l.ArticleCode == "08.14");
            Assert.Equal(32m, lines.Single(l => l.ArticleCode == "08.14").NetQuantity);
            Assert.Contains(lines, l => l.Designation.StartsWith("Enduit intérieur (estimé) — Mur de base : Mur 20"));
        }

        [Fact]
        public void Remblai_des_fouilles_mais_pas_des_volumes_enterres()
        {
            ElementQuantity Exc(long id, string kind) => new ElementQuantity
            {
                ElementId = id, Category = "OST_Walls", Kind = QuantityKinds.Excavation, Unit = BoqUnit.CubicMeter, Value = 2, Reliability = Reliability.Estimated, Assumption = "t",
                Parameters = new System.Collections.Generic.Dictionary<string, string> { [ExcavationKinds.Parameter] = kind }
            };
            var list = new System.Collections.Generic.List<ElementQuantity> { Exc(1, ExcavationKinds.UnderColumn), Exc(2, ExcavationKinds.Buried) };
            EarthworkBalance.Apply(list, new GeneralEarthworkSettings { Backfill = true, SpoilRemoval = true, BulkingFactor = 1.25 }, new System.Collections.Generic.List<BoqIssue>());
            Assert.Contains(list, q => q.Kind == QuantityKinds.Backfill && q.ElementId == 1);
            Assert.DoesNotContain(list, q => q.Kind == QuantityKinds.Backfill && q.ElementId == 2);
            Assert.Contains(list, q => q.Kind == QuantityKinds.SpoilRemoval && q.ElementId == 2 && System.Math.Abs(q.Value - 2.5) < 1e-9);
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            Assert.False(c.Extraction.GeneralEarthworks.Backfill);   // rien d'estime par defaut hors coffrage et armatures
            Assert.True(c.Extraction.Excavation.IncludeBlinding);
        }
    }
}
