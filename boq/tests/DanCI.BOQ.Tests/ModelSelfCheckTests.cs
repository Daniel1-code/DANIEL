using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.236.0 : auto-controle du metre sur des batiments d'essai (attentes calculees a la main).</summary>
    public class ModelSelfCheckTests
    {
        private static SelfCheckExpectation Find(List<SelfCheckExpectation> list, string subject) => list.Single(e => e.Subject == subject);

        [Fact]
        public void Maison_quantites_attendues_calculees_a_la_main()
        {
            TestBuilding house = ModelSelfCheck.Buildings().Single(b => b.Key == "maison");
            var e = ModelSelfCheck.Expectations(house, (0.6, 0.3));
            // 36 m d'axe × 0,20 × 2,80 = 20,16 ; fenetre 1,20 × 1,00 × 0,20 = 0,24.
            Assert.Equal(19.92, Find(e, "Béton des murs").Expected, 6);
            Assert.Equal(4, Find(e, "Nombre de murs en béton").Expected);
            // Cloison 6 × 2,80 = 16,80 − porte 1,80 ; le petit jour de 0,30 m² n'est pas deduit.
            Assert.Equal(15.0, Find(e, "Surface de maçonnerie").Expected, 6);
            Assert.Equal(10.2 * 8.2 * 0.2, Find(e, "Béton des dalles").Expected, 6);
            Assert.Equal(36 * 0.6 * 0.3, Find(e, "Béton des semelles filantes").Expected, 6);
            Assert.All(e, x => Assert.False(string.IsNullOrEmpty(x.Formula)));
        }

        [Fact]
        public void Immeuble_controle_niveau_par_niveau_et_semelles_seulement_si_relues()
        {
            TestBuilding block = ModelSelfCheck.Buildings().Single(b => b.Key == "immeuble");
            var e = ModelSelfCheck.Expectations(block, null);
            Assert.DoesNotContain(e, x => x.Category == "OST_StructuralFoundation");
            string n1 = ModelSelfCheck.Prefix + "Immeuble niveau 1";
            Assert.Equal(64 * 0.2 * 2.8, e.Single(x => x.Level == n1 && x.Subject.StartsWith("Béton des murs")).Expected, 6);
            Assert.Equal(20.2 * 12.2 * 0.2, e.Single(x => x.Level == n1 && x.Subject.StartsWith("Béton des dalles")).Expected, 6);
            Assert.Equal(12 * 2.8, e.Single(x => x.Level == n1 && x.Kind == QuantityKinds.Masonry).Expected, 6);
            // Niveau 0 : murs sans dalle ; niveau 3 : dalle de toiture seulement.
            Assert.DoesNotContain(e, x => x.Level == ModelSelfCheck.Prefix + "Immeuble niveau 0" && x.Category == "OST_Floors");
            Assert.Single(e, x => x.Level == ModelSelfCheck.Prefix + "Immeuble niveau 3");
        }

        [Fact]
        public void Comparaison_conforme_ecart_et_non_mesure()
        {
            TestBuilding house = ModelSelfCheck.Buildings().Single(b => b.Key == "maison");
            var e = ModelSelfCheck.Expectations(house, (0.6, 0.3));
            var q = new List<ElementQuantity>();
            // 4 murs : volumes exacts (dont l'ouverture deduite sur le premier).
            for (int i = 1; i <= 4; i++)
                q.Add(new ElementQuantity { ElementId = i, Category = "OST_Walls", Kind = QuantityKinds.ConcreteVolume, Value = i == 1 ? 10 * 0.2 * 2.8 - 0.24 : (i == 3 ? 10 : 8) * 0.2 * 2.8, Unit = BoqUnit.CubicMeter, Level = house.Levels[0].Name });
            q.Add(new ElementQuantity { ElementId = 9, Category = "OST_Walls", Kind = QuantityKinds.Masonry, Value = 15.3, Unit = BoqUnit.SquareMeter }); // petit jour deduit a tort
            q.Add(new ElementQuantity { ElementId = 9, Category = "OST_Walls", Kind = QuantityKinds.Masonry, Value = 99, Unit = BoqUnit.SquareMeter, SourceDocument = "Lien.rvt" }); // lien : ignore
            var lines = ModelSelfCheck.Compare(e, q);
            Assert.Equal(ModelSelfCheck.Ok, lines.Single(l => l.Expectation.Subject == "Béton des murs").Status);
            Assert.Equal(ModelSelfCheck.Ok, lines.Single(l => l.Expectation.Subject == "Nombre de murs en béton").Status);
            SelfCheckLine masonry = lines.Single(l => l.Expectation.Subject == "Surface de maçonnerie");
            Assert.Equal(ModelSelfCheck.Gap, masonry.Status);
            Assert.Equal(2.0, masonry.GapPct.Value, 6);
            Assert.Equal(ModelSelfCheck.Missing, lines.Single(l => l.Expectation.Subject == "Béton des dalles").Status);
        }

        [Fact]
        public void Rapport_verdict_et_page_html()
        {
            var r = new SelfCheckReport { Software = "DanCI", RevitVersion = "2026" };
            var b = new SelfCheckBuildingResult { Name = "Maison", Purpose = "Essai <b>" };
            var exp = new SelfCheckExpectation { Building = "Maison", Subject = "Béton des murs", Unit = "m³", Expected = 19.92, Formula = "36 m par 0,2 par 2,8" };
            b.Lines.Add(new SelfCheckLine { Expectation = exp, Measured = 19.92, Status = ModelSelfCheck.Ok });
            r.Buildings.Add(b);
            r.Buildings.Add(new SelfCheckBuildingResult { Name = "Parking", NotRun = "pas de profilé" });
            Assert.False(r.AllPassed);
            Assert.Contains("pas pu", r.Verdict);
            string html = SelfCheckReportPage.Build(r);
            Assert.Contains("Essai &lt;b&gt;", html);
            Assert.Contains("36 m par 0,2 par 2,8", html);
            Assert.Contains("Non fait : pas de profilé", html);
            Assert.Contains("Parking : non fait", ModelSelfCheck.Summary(r));
            r.Buildings.RemoveAt(1);
            Assert.True(r.AllPassed);
            Assert.Equal("DanCI retrouve toutes les quantités attendues", r.Verdict);
        }

        [Fact]
        public void Ossature_acier_attentes()
        {
            TestBuilding parking = ModelSelfCheck.Buildings().Single(b => b.Key == "parking");
            Assert.Equal(6, parking.Steel.ColumnCount);
            Assert.Equal(7, parking.Steel.BeamCount);
            var e = ModelSelfCheck.SteelExpectations(parking, 6, 7, 0.1, "HEA", "IPE");
            Assert.Equal(785.0, e.Single(x => x.Unit == "kg").Expected, 6);
            Assert.Null(e.Single(x => x.Unit == "kg").Category);
        }
    }
}
