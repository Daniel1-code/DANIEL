using System;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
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
            Assert.Equal("Poteaux porteurs, Ossature", lot.Designation);                 // categories Revit, les plus nombreuses d'abord
            Assert.Contains(lot.Lines, l => l.Designation.StartsWith("Poteau béton : 30x30 — Béton C25/30"));
            Assert.Contains(lot.Lines, l => l.Designation.StartsWith("Coffrage — ") || l.Designation.StartsWith("Poutre béton : 20x40"));

            WorkPlan plan = WorkPlanner.Build(boq, new[] { "RDC", "Étage 1" }, "RDC", c.Planning, new DateTime(2027, 1, 4));
            PlanTask rdc = plan.Tasks.Single(t => t.Lot == "03" && t.Level == "RDC");
            Assert.Equal("RDC · Ossature, Poteaux porteurs", rdc.Name);                     // a egalite : ordre alphabetique
            PlanTask e1 = plan.Tasks.Single(t => t.Lot == "03" && t.Level == "Étage 1");
            Assert.Equal("Étage 1 · Poteaux porteurs", e1.Name);
            Assert.DoesNotContain(plan.Tasks, t => t.Name.Contains("Installation de chantier"));
            // Jalons nommes d'apres le modele : fin de la tache qui les determine.
            Assert.Contains(plan.Milestones, m => m.Name == "Fin — RDC · Ossature, Poteaux porteurs" && m.Level == "RDC");
            Assert.Contains(plan.Milestones, m => m.Name == "Fin — Étage 1 · Poteaux porteurs");
            Assert.Contains(plan.Milestones, m => m.Name.EndsWith("(dernière tâche du modèle)") && m.Date == plan.FinishDate);
            Assert.DoesNotContain(plan.Milestones, m => m.Name.Contains("gros œuvre") || m.Name.Contains("Réception"));
        }
    }
}
