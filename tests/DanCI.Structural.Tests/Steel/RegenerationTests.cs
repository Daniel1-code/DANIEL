using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Steel.Configuration;
using DanCI.Structural.Steel.Generation;
using DanCI.Structural.Steel.Model;
using DanCI.Structural.Steel.Synchronisation;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Mise a jour parametrique, cote moteur : ce que la couche Revit devra creer, modifier,
    /// garder ou supprimer quand l'utilisateur change une dimension. Fiche STEEL-01, §4.
    /// </summary>
    public class RegenerationTests
    {
        private static SteelStructureModel Generate(SteelProjectConfig c)
        {
            GenerationResult r = SteelStructureGenerator.Generate(c);
            Assert.True(r.Success, string.Join("\n", r.Messages));
            return r.Model;
        }

        /// <summary>Simule le modele Revit tel que la generation precedente l'a laisse.</summary>
        private static List<ExistingElement> AsWritten(SteelStructureModel model)
        {
            long id = 100000;
            return model.Members.Select(m => new ExistingElement(m.Key, m.Signature, id++)).ToList();
        }

        /// <summary>Applique un plan au modele simule, comme le fera la transaction Revit.</summary>
        private static List<ExistingElement> Apply(SyncPlan plan)
        {
            long id = 900000;
            var after = new List<ExistingElement>();
            foreach (SyncItem item in plan.Items)
            {
                switch (item.Action)
                {
                    case SyncAction.Create:
                        after.Add(new ExistingElement(item.Key, item.Member.Signature, id++));
                        break;
                    case SyncAction.Update:
                    case SyncAction.Keep:
                        after.Add(new ExistingElement(item.Key, item.Member.Signature, item.Existing.ElementId));
                        break;
                }
            }
            return after;
        }

        [Fact]
        public void Regenerer_Sans_Rien_Changer_Ne_Touche_A_Rien()
        {
            SteelStructureModel model = Generate(SteelProjectConfig.CreateDemoHangar());
            SyncPlan plan = SyncPlan.Build(Generate(SteelProjectConfig.CreateDemoHangar()), AsWritten(model));

            Assert.True(plan.IsEmpty);
            Assert.Equal(426, plan.Count(SyncAction.Keep));
            Assert.False(plan.RequiresConfirmation);
        }

        [Fact]
        public void Premiere_Generation_Tout_Est_A_Creer()
        {
            SyncPlan plan = SyncPlan.Build(Generate(SteelProjectConfig.CreateDemoHangar()), new ExistingElement[0]);
            Assert.Equal(426, plan.Count(SyncAction.Create));
            Assert.False(plan.RequiresConfirmation);
        }

        [Fact]
        public void Porter_La_Portee_De_20_A_25_M_Recalcule_Sans_Dupliquer()
        {
            SteelProjectConfig before = SteelProjectConfig.CreateDemoHangar();
            SteelStructureModel old = Generate(before);
            List<ExistingElement> revit = AsWritten(old);

            SteelProjectConfig after = SteelProjectConfig.CreateDemoHangar();
            after.Project.Span = 25.0;
            SteelStructureModel target = Generate(after);
            SyncPlan plan = SyncPlan.Build(target, revit);

            // Rampant de 12,85 m : 7 panneaux au lieu de 6.
            Assert.Equal(7, target.Geometry.PanelsPerHalf);

            // Le poteau gauche ne bouge pas ; le poteau droit est repositionne, en place.
            Assert.Equal(SyncAction.Keep, plan.Items.Single(i => i.Key == "COL/F04/L").Action);
            SyncItem right = plan.Items.Single(i => i.Key == "COL/F04/R");
            Assert.Equal(SyncAction.Update, right.Action);
            Assert.Equal(25000.0, right.Member.Start.Y, 6);

            // Fermes, pannes et contreventements de toiture sont recalcules, pas deplaces :
            // les nouveaux panneaux creent des barres, aucune cle n'est supprimee.
            Assert.All(plan.Items.Where(i => i.Key.StartsWith("TCHORD/")), i => Assert.Equal(SyncAction.Update, i.Action));
            Assert.Contains(plan.Items, i => i.Key == "VERT/F00/L/06" && i.Action == SyncAction.Create);
            Assert.Contains(plan.Items, i => i.Key == "PURLIN/R/06/B03" && i.Action == SyncAction.Create);
            Assert.Equal(0, plan.Count(SyncAction.Delete));
            Assert.True(plan.RequiresConfirmation); // la majorite des barres change

            // Apres application : exactement la nouvelle structure, sans doublon, et les
            // elements conserves gardent leur identifiant Revit.
            List<ExistingElement> updated = Apply(plan);
            Assert.Equal(target.Members.Count, updated.Count);
            Assert.Equal(updated.Count, updated.Select(e => e.Key).Distinct().Count());
            Assert.Equal(revit.Single(e => e.Key == "COL/F04/R").ElementId, updated.Single(e => e.Key == "COL/F04/R").ElementId);

            // Et une nouvelle actualisation ne trouve plus rien a faire.
            Assert.True(SyncPlan.Build(target, updated).IsEmpty);
        }

        [Fact]
        public void Revenir_A_20_M_Supprime_Les_Barres_Devenues_Inutiles()
        {
            SteelProjectConfig wide = SteelProjectConfig.CreateDemoHangar();
            wide.Project.Span = 25.0;
            List<ExistingElement> revit = AsWritten(Generate(wide));

            SyncPlan plan = SyncPlan.Build(Generate(SteelProjectConfig.CreateDemoHangar()), revit);

            Assert.Contains(plan.Items, i => i.Key == "VERT/F00/L/06" && i.Action == SyncAction.Delete);
            Assert.True(plan.RequiresConfirmation);
            List<ExistingElement> updated = Apply(plan);
            Assert.Equal(426, updated.Count);
        }

        [Fact]
        public void Allonger_Le_Batiment_Deplace_Le_Contreventement_De_Rive()
        {
            SteelProjectConfig longer = SteelProjectConfig.CreateDemoHangar();
            longer.Project.Length = 49.5; // 9 travees de 5,5 m
            SyncPlan plan = SyncPlan.Build(Generate(longer), AsWritten(Generate(SteelProjectConfig.CreateDemoHangar())));

            Assert.All(plan.Items.Where(i => i.Key.StartsWith("WBRACE/L/B07/")), i => Assert.Equal(SyncAction.Delete, i.Action));
            Assert.All(plan.Items.Where(i => i.Key.StartsWith("WBRACE/L/B08/")), i => Assert.Equal(SyncAction.Create, i.Action));
            Assert.Contains(plan.Items, i => i.Key == "COL/F09/L" && i.Action == SyncAction.Create);
        }

        [Fact]
        public void Changer_Un_Profil_Modifie_Le_Type_Sans_Toucher_Au_Reste()
        {
            SteelProjectConfig heavier = SteelProjectConfig.CreateDemoHangar();
            heavier.Structure.ColumnProfile = "HEB 320";
            SyncPlan plan = SyncPlan.Build(Generate(heavier), AsWritten(Generate(SteelProjectConfig.CreateDemoHangar())));

            Assert.Equal(18, plan.Count(SyncAction.Update));
            Assert.All(plan.Of(SyncAction.Update), i => Assert.Equal(MemberRole.Column, i.Member.Role));
            Assert.Equal(426 - 18, plan.Count(SyncAction.Keep));
        }

        [Fact]
        public void Un_Element_Copie_A_La_Main_Est_Signale_Comme_Doublon()
        {
            SteelStructureModel model = Generate(SteelProjectConfig.CreateDemoHangar());
            List<ExistingElement> revit = AsWritten(model);
            ExistingElement original = revit.Single(e => e.Key == "COL/F00/L");
            revit.Add(new ExistingElement(original.Key, original.Signature, 555));

            SyncPlan plan = SyncPlan.Build(model, revit);

            Assert.Single(plan.Duplicates);
            Assert.Equal(555, plan.Duplicates[0].ElementId);
            Assert.Equal(original.ElementId, plan.Items.Single(i => i.Key == "COL/F00/L").Existing.ElementId);
            Assert.True(plan.RequiresConfirmation);
        }
    }
}
