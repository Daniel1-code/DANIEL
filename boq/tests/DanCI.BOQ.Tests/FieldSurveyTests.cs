using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Planning;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>0.234.0 : suivi terrain mobile (page du telephone, fichier de retour, import).</summary>
    public class FieldSurveyTests
    {
        private static (WorkPlan plan, BoqResult boq) Sample()
        {
            var boq = new BoqResult();
            var lot = new BoqLotResult { Code = "03", Designation = "Superstructure" };
            var line = new BoqLine { Code = "03.01", LotCode = "03", Designation = "Poteaux", Unit = BoqUnit.CubicMeter, NetQuantity = 4m, Quantity = 4m, UnitPrice = 100m, Amount = 400m };
            for (int i = 1; i <= 4; i++)
                line.Contributions.Add(new LineContribution(new ElementQuantity { ElementId = i, Category = "OST_StructuralColumns", CategoryLabel = "Poteaux", TypeName = "Poteau 30x30",
                                                                                  Kind = QuantityKinds.ConcreteVolume, Level = "RDC", Value = 1, Unit = BoqUnit.CubicMeter }, "R"));
            lot.Lines.Add(line);
            lot.Total = 400m;
            boq.Lots.Add(lot);
            var plan = new WorkPlan { StartDate = new DateTime(2027, 1, 4), WorkingDaysPerWeek = 5, TotalDays = 10, FinishDate = new DateTime(2027, 1, 15) };
            var t = new PlanTask { Id = "03@RDC", Lot = "03", LotDesignation = "Superstructure", Level = "RDC", Name = "RDC · Superstructure", StartDay = 0, DurationDays = 10, Amount = 400m,
                                   Start = new DateTime(2027, 1, 4), Finish = new DateTime(2027, 1, 15) };
            for (int i = 1; i <= 4; i++) t.Elements.Add(new ElementRef(i));
            var sub = new PlanSubTask { Name = "Béton des poteaux", Phase = 3 };
            sub.Elements.Add(new ElementRef(1));
            sub.Elements.Add(new ElementRef(2));
            t.SubTasks.Add(sub);
            plan.Tasks.Add(t);
            plan.Tasks.Add(new PlanTask { Id = "00", Lot = "00", Name = "Installation de chantier", StartDay = 0, DurationDays = 2, Start = new DateTime(2027, 1, 4), Finish = new DateTime(2027, 1, 5) });
            plan.Levels.Add("RDC");
            return (plan, boq);
        }

        [Fact]
        public void Page_reprend_les_taches_les_ouvrages_les_elements_et_les_releves_deja_faits()
        {
            var (plan, boq) = Sample();
            var data = new SiteProgressData();
            data.Mark(new[] { new ElementRef(1) }, ElementProgressState.Done, new DateTime(2027, 1, 5));
            FieldPackage p = FieldSurvey.Build(plan, boq, data, new DateTime(2027, 1, 8), "Immeuble Test", null, new Dictionary<string, double> { ["00"] = 100 });
            Assert.Equal(FieldSurvey.ProjectKey("immeuble test"), p.ProjectKey);
            Assert.Equal(2, p.Tasks.Count);
            Assert.Equal("00", p.Tasks[0].Id);           // installation d'abord
            Assert.Equal(-1, p.Tasks[0].Level);
            Assert.Equal(100, p.Tasks[0].Percent);
            FieldTask t = p.Tasks[1];
            Assert.Equal(0, t.Level);
            Assert.Equal(new[] { "Béton des poteaux", "Autres éléments" }, t.Groups.Select(g => g.Name));
            Assert.Equal(4, t.Groups.Sum(g => g.Elements.Count));
            Assert.Equal(4, p.Elements.Count);
            Assert.Equal("Poteaux — Poteau 30x30 — n° 1", p.Elements[0].Label);
            Assert.Equal(50, t.Planned);
            Assert.Equal("R", p.Marks["1"].State);
            Assert.Equal("2027-01-05", p.Marks["1"].Date);
        }

        [Fact]
        public void Page_html_autonome_avec_les_donnees()
        {
            var (plan, boq) = Sample();
            plan.Tasks[1].Name = "Installation </script><b>";
            FieldPackage p = FieldSurvey.Build(plan, boq, new SiteProgressData(), new DateTime(2027, 1, 8), "Immeuble Test");
            string html = FieldSurveyPage.Build(p);
            Assert.Contains("\"format\":\"danci-releve-terrain-page\"", html);
            Assert.DoesNotContain("/*__DANCI_DATA__*/null", html);
            Assert.DoesNotContain("Installation </script>", html);
            Assert.DoesNotContain("http://", html.Replace("http://www.w3.org", string.Empty));
            Assert.DoesNotContain("https://", html);
        }

        private const string Return = @"{""format"":""danci-releve-terrain"",""version"":1,""projet"":""Immeuble Test"",""cle"":""KEY"",""releveur"":""Jean"",""date"":""2027-01-08"",
            ""elements"":{""1"":{""e"":""R""},""2"":{""e"":""C"",""p"":40},""3"":{""e"":""N""},""99"":{""e"":""R""}},
            ""taches"":{""00"":{""pct"":100,""note"":""Clôture posée""},""03@RDC"":{""note"":""Manque d'acier HA12""},""XX"":{""note"":""?""}},
            ""photos"":[{""tache"":""03@RDC"",""nom"":""p1.jpg"",""data"":""data:image/jpeg;base64,/9j/4AAQ""}]}";

        [Fact]
        public void Import_applique_les_etats_ignore_l_inconnu_et_garde_le_plus_recent()
        {
            var (plan, boq) = Sample();
            var data = new SiteProgressData();
            data.Mark(new[] { new ElementRef(3) }, ElementProgressState.Done, new DateTime(2027, 1, 6));
            data.Mark(new[] { new ElementRef(4) }, ElementProgressState.Done, new DateTime(2027, 1, 6));
            data.Mark(new[] { new ElementRef(1) }, ElementProgressState.InProgress, new DateTime(2027, 1, 10)); // plus recent que le releve
            var progress = new Dictionary<string, double>();
            var problems = new List<string>();
            FieldReturn r = FieldSurvey.Read(Return.Replace("KEY", FieldSurvey.ProjectKey("Immeuble Test")), problems);
            Assert.NotNull(r);
            Assert.Equal(new DateTime(2027, 1, 8), r.SurveyDate);
            FieldImportResult res = FieldSurvey.Apply(r, plan, data, progress, "Immeuble Test");
            Assert.Equal(0, res.Done);            // element 1 : releve plus recent dans DanCI
            Assert.Equal(1, res.Older);
            Assert.Equal(1, res.InProgress);
            Assert.Equal(40, data.Elements["2"].Percent);
            Assert.Equal(new DateTime(2027, 1, 8), data.Elements["2"].Date);
            Assert.Equal(1, res.Cleared);
            Assert.False(data.Elements.ContainsKey("3"));
            Assert.True(data.Elements.ContainsKey("4"));      // non cite : inchange
            Assert.Equal("C", data.Elements["1"].State);
            Assert.Equal(1, res.Unknown);
            Assert.Equal(1, res.UnknownTasks);
            Assert.Equal(100, progress["00"]);
            Assert.Equal(2, res.Notes.Count);
            Assert.Empty(res.Warnings.Where(w => w.Contains("préparé pour le projet")));
            Assert.Equal(new DateTime(2027, 1, 8), data.StatusDate);
            Assert.NotNull(FieldSurvey.PhotoBytes(r.Photos[0]));
        }

        [Fact]
        public void Autre_projet_signale_et_fichier_etranger_refuse()
        {
            var (plan, _) = Sample();
            var problems = new List<string>();
            FieldReturn r = FieldSurvey.Read(Return.Replace("KEY", "autre"), problems);
            FieldImportResult res = FieldSurvey.Apply(r, plan, new SiteProgressData(), new Dictionary<string, double>(), "Immeuble Test");
            Assert.Contains(res.Warnings, w => w.Contains("préparé pour le projet"));
            Assert.Null(FieldSurvey.Read("{\"format\":\"autre\"}", problems));
            Assert.Null(FieldSurvey.Read("pas du json", problems));
            Assert.Null(FieldSurvey.PhotoBytes(new FieldPhoto { Data = "data:image/jpeg;base64,QUJD" })); // pas une image
            Assert.Equal("Chantier_A_B", FieldSurvey.SafeName("Chantier:A/B"));
        }
    }
}
