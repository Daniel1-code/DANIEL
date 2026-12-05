using System;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Planning;
using DanCI.BOQ.Core.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class AssumptionRegisterTests
    {
        [Fact]
        public void Registre_rassemble_rendements_delais_dosages_sous_detail_et_prix_manquants()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            var boq = WorkPlanTests.RealisticBoqPublic();
            WorkPlan plan = WorkPlanner.Build(boq, WorkPlanTests.LevelsPublic, "RDC", c.Planning, new DateTime(2027, 1, 4));
            var items = AssumptionRegister.Build(boq, c, plan);
            Assert.NotEmpty(items);
            Assert.Equal(Enumerable.Range(1, items.Count), items.Select(i => i.Number));
            Assert.Contains(items, i => i.Domain == "Planning" && i.Subject.StartsWith("Rendement — lot 03"));
            Assert.Contains(items, i => i.Subject == "Durées et délais forfaitaires" && i.Value.Contains("séchage entre niveaux " + c.Planning.LevelLagDays + " j"));
            Assert.Contains(items, i => i.Domain == "Matériaux" && i.Subject.StartsWith("Dosage du béton"));
            // Aucun prix d'achat ni taux livre : a renseigner, jamais invente.
            Assert.Contains(items, i => i.Subject.StartsWith("Taux horaire") && i.Status == AssumptionRegister.ToFill);
            Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.Source)));
            Assert.All(items, i => Assert.Contains(i.Status, new[] { AssumptionRegister.ToValidate, AssumptionRegister.ToFill, AssumptionRegister.Validated }));
            // Les rendements listes sont ceux des articles presents, pas tout le fichier.
            var lots = boq.Lots.Select(l => l.Code).ToHashSet();
            Assert.All(items.Where(i => i.Subject.StartsWith("Rendement — lot ")), i => Assert.Contains(i.Subject.Substring(16, 2), lots));
        }
    }
}
