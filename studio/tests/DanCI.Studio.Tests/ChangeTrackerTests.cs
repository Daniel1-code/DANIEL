using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ClosedXML.Excel;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Pricing;
using DanCI.BOQ.Core.Rules;
using DanCI.ChangeTracker.Core;
using DanCI.ChangeTracker.Export;
using DanCI.Studio.Common;
using Xunit;

namespace DanCI.Studio.Tests
{
    internal static class Ct
    {
        public static TrackedElement Wall(string uid, long id, string type = "Parpaing 20", string level = "RDC", double x = 0, double len = 5000,
            Dictionary<string, string> p = null) => new TrackedElement
        {
            UniqueId = uid, Id = id, Category = "Murs", CategoryCode = "OST_Walls", Family = "Mur de base", Type = type, Level = level,
            Location = new[] { x, 0, 0, x + len, 0, 0 }, Box = new[] { x, -100, 0, x + len, 100, 3000 },
            Parameters = p ?? new Dictionary<string, string> { ["Longueur"] = len.ToString("0"), ["Commentaires"] = "" }
        };

        public static ModelSnapshot Snap(DateTime at, string label, params TrackedElement[] e) => new ModelSnapshot
        {
            CreatedAt = at, Label = label, DocumentTitle = "Immeuble", ProjectUniqueId = "PRJ-1", Elements = e.ToList()
        };

        public static ElementQuantity Concrete(string uid, long id, double m3, string category = "OST_StructuralColumns") => new ElementQuantity
        {
            UniqueId = uid, ElementId = id, Category = category, CategoryLabel = "Poteaux", Family = "Poteau", TypeName = "30x30",
            Level = "RDC", Kind = "VolumeBeton", Value = m3, Unit = BoqUnit.CubicMeter, Reliability = Reliability.Measured, MethodCode = "TEST"
        };

        public static BoqConfiguration Config(decimal? columnPrice)
        {
            var c = new BoqConfiguration
            {
                Mapping = new MappingCatalog
                {
                    SchemaVersion = 1,
                    Lots = { new Lot { Code = "03", Designation = "Gros œuvre" } },
                    Articles =
                    {
                        new Article { Code = "03.01", Lot = "03", Unit = BoqUnit.CubicMeter, Designation = "Béton poteaux" },
                        new Article { Code = "03.02", Lot = "03", Unit = BoqUnit.CubicMeter, Designation = "Béton poutres" }
                    },
                    Rules =
                    {
                        new MappingRule { Id = "POT", Order = 10, Article = "03.01", When = new RuleCriteria { Kind = new PatternList(new[] { "VolumeBeton" }), Category = new PatternList(new[] { "OST_StructuralColumns" }) } },
                        new MappingRule { Id = "POU", Order = 20, Article = "03.02", When = new RuleCriteria { Kind = new PatternList(new[] { "VolumeBeton" }), Category = new PatternList(new[] { "OST_StructuralFraming" }) } }
                    }
                },
                Coefficients = new CoefficientSet { SchemaVersion = 1 },
                Prices = new PriceLibrary { SchemaVersion = 1 },
                Settings = new EstimateSettings { SchemaVersion = 1, Currency = Currency.USD, VatPercent = 16m, PricedQuantity = PricedQuantity.Brute }
            };
            if (columnPrice.HasValue)
                c.Prices.Prices.Add(new PriceEntry { Code = "03.01", Unit = BoqUnit.CubicMeter, UnitPrice = columnPrice.Value, Currency = Currency.USD, Date = new DateTime(2026, 11, 1), Source = "test" });
            return c;
        }
    }

    public class ComparerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 1, 9, 0, 0), T1 = new DateTime(2026, 12, 1, 9, 0, 0);

        [Fact]
        public void Ajouts_suppressions_modifications_par_identifiant_Revit()
        {
            ModelSnapshot a = Ct.Snap(T0, "Indice A", Ct.Wall("w1", 1), Ct.Wall("w2", 2), Ct.Wall("w3", 3), Ct.Wall("w4", 4));
            ModelSnapshot b = Ct.Snap(T1, "Indice B",
                Ct.Wall("w1", 1),                                   // inchange
                Ct.Wall("w2", 2, type: "Parpaing 15"),               // type remplace
                Ct.Wall("w3", 3, x: 600),                            // deplace de 600 mm
                Ct.Wall("w5", 9));                                   // ajoute ; w4 supprime
            ComparisonResult r = ModelComparer.Compare(a, b);
            Assert.Equal(1, r.Unchanged);
            Assert.Equal(2, r.Modified);
            Assert.Equal(1, r.Added);
            Assert.Equal(1, r.Removed);
            Assert.Empty(r.Warnings);
            // Ordre : modifies, ajoutes, supprimes.
            Assert.Equal(new[] { ChangeKind.Modified, ChangeKind.Modified, ChangeKind.Added, ChangeKind.Removed }, r.Changes.Select(c => c.Kind));

            ElementChange w2 = r.Changes.Single(c => c.UniqueId == "w2");
            Assert.Equal(ChangeAspects.Type, w2.Aspects);
            PropertyChange t = w2.Details.Single();
            Assert.True(t.BuiltIn);
            Assert.Equal("Parpaing 20", t.Before);
            Assert.Equal("Parpaing 15", t.After);
            Assert.Equal("Type", t.DisplayName(Localizer.Load(Paths.Languages, "fr")));

            ElementChange w3 = r.Changes.Single(c => c.UniqueId == "w3");
            Assert.Equal(ChangeAspects.Position, w3.Aspects);
            Assert.Equal("Position", w3.Details.Single().DisplayName(Localizer.Load(Paths.Languages, "en")));
            Assert.Equal(9, r.Changes.Single(c => c.Kind == ChangeKind.Added).IdAfter);
            Assert.Null(r.Changes.Single(c => c.Kind == ChangeKind.Added).IdBefore);
        }

        [Fact]
        public void Tolerance_parametres_ignores_et_dimensions()
        {
            var opt = CompareOptions.Default();
            TrackedElement a = Ct.Wall("w", 1);
            Assert.Null(ModelComparer.Diff(a, Ct.Wall("w", 1, x: 0.5), opt));          // 0,5 mm : sous la tolerance
            var edited = Ct.Wall("w", 1);
            edited.Parameters["Modifié par"] = "Paul";
            Assert.Null(ModelComparer.Diff(a, edited, opt));                            // parametre ignore

            ElementChange longer = ModelComparer.Diff(a, Ct.Wall("w", 1, len: 5600), opt);
            Assert.True(longer.Aspects.HasFlag(ChangeAspects.Geometry));
            Assert.False(longer.Aspects.HasFlag(ChangeAspects.Parameters));
            Assert.Contains(longer.Details, d => d.Name == "Longueur" && d.Before == "5000" && d.After == "5600");
            Assert.Contains(longer.Details, d => d.Name == "prop.size");

            var commented = Ct.Wall("w", 1);
            commented.Parameters["Commentaires"] = "à démolir";
            ElementChange c = ModelComparer.Diff(a, commented, opt);
            Assert.Equal(ChangeAspects.Parameters, c.Aspects);
            Assert.Equal("Paramètres", c.AspectsText(x => Localizer.Load(Paths.Languages, "fr").T("aspect." + x)));

            ElementChange moved = ModelComparer.Diff(a, Ct.Wall("w", 1, level: "R+1"), opt);
            Assert.Equal(ChangeAspects.Level, moved.Aspects);
        }

        [Fact]
        public void Maquettes_sans_parente_et_ordre_inverse_signales()
        {
            ModelSnapshot a = Ct.Snap(T1, "A", Ct.Wall("a1", 1), Ct.Wall("a2", 2), Ct.Wall("a3", 3), Ct.Wall("a4", 4), Ct.Wall("a5", 5), Ct.Wall("a6", 6));
            // 1 element commun sur 6 (17 %) : sous le seuil de 20 %.
            ModelSnapshot b = Ct.Snap(T0, "B", Ct.Wall("b1", 1), Ct.Wall("b2", 2), Ct.Wall("b3", 3), Ct.Wall("b4", 4), Ct.Wall("b5", 5), Ct.Wall("a6", 6));
            b.ProjectUniqueId = "PRJ-2";
            ComparisonResult r = ModelComparer.Compare(a, b);
            Assert.Contains(r.Warnings, w => w.Key == "compare.warn.order");
            Assert.Contains(r.Warnings, w => w.Key == "compare.warn.other_project");
            Assert.Contains(r.Warnings, w => w.Key == "compare.warn.few_shared");
        }

        [Fact]
        public void Categories_ignorees_et_doublons()
        {
            TrackedElement cam = Ct.Wall("cam", 50);
            cam.CategoryCode = "OST_Cameras";
            ModelSnapshot a = Ct.Snap(T0, "A", Ct.Wall("w1", 1), Ct.Wall("w1", 1));
            ModelSnapshot b = Ct.Snap(T1, "B", Ct.Wall("w1", 1), cam);
            ComparisonResult r = ModelComparer.Compare(a, b);
            Assert.Empty(r.Changes);
            Assert.Contains(r.Warnings, w => w.Key == "compare.warn.duplicates");
        }
    }

    public class SnapshotStoreTests
    {
        [Fact]
        public void Instantane_compresse_relu_a_l_identique_avec_le_metre()
        {
            string dir = Paths.Temp();
            ModelSnapshot s = Ct.Snap(new DateTime(2026, 12, 5, 14, 5, 0), "Indice B / DCE", Ct.Wall("w1", 1));
            s.Quantities = new List<ElementQuantity> { Ct.Concrete("p1", 10, 0.27) };
            s.Quantities[0].Parameters["SectionCm"] = "30x30";
            s.Notes.Add("Lecture partielle");
            string name = SnapshotStore.FileName(s);
            Assert.Equal("20261205-1405_Indice-B---DCE.dancisnap", name);
            string path = Path.Combine(dir, name);
            SnapshotStore.Save(path, s);
            byte[] head = File.ReadAllBytes(path).Take(2).ToArray();
            Assert.Equal(new byte[] { 0x1F, 0x8B }, head); // gzip

            ModelSnapshot back = SnapshotStore.Load(path);
            Assert.Equal("Indice B / DCE", back.Label);
            Assert.Equal(path, back.FilePath);
            Assert.Equal(s.Elements[0].Location, back.Elements[0].Location);
            Assert.Equal("5000", back.Elements[0].Parameters["Longueur"]);
            Assert.True(back.HasQuantities);
            Assert.Equal(BoqUnit.CubicMeter, back.Quantities[0].Unit);
            Assert.Equal(0.27, back.Quantities[0].Value);
            Assert.Equal("30x30", back.Quantities[0].Parameters["SectionCm"]);
            Assert.Single(back.Notes);
            Assert.Single(SnapshotStore.List(dir, new List<string>()));
        }

        [Fact]
        public void Fichier_abime_ou_trop_recent_message_clair()
        {
            string dir = Paths.Temp();
            string bad = Path.Combine(dir, "x.dancisnap");
            File.WriteAllText(bad, "{ pas du json");
            var ex = Assert.Throws<InvalidDataException>(() => SnapshotStore.Load(bad));
            Assert.Contains("illisible", ex.Message);
            File.WriteAllText(bad, "{ \"schemaVersion\": 99 }");
            Assert.Contains("plus récente", Assert.Throws<InvalidDataException>(() => SnapshotStore.Load(bad)).Message);
            var problems = new List<string>();
            Assert.Empty(SnapshotStore.List(dir, problems));
            Assert.Single(problems);
            string model = Path.Combine(dir, "Tour.rvt");
            Assert.Equal(Path.Combine(dir, "Tour_DanCI_instantanes"), SnapshotStore.FolderFor(model));
            Assert.Null(SnapshotStore.FolderFor("Tour.rvt"));
        }
    }

    public class CostTests
    {
        private static ComparisonResult Pair()
        {
            ModelSnapshot a = Ct.Snap(new DateTime(2026, 11, 1), "A", Ct.Wall("p1", 1), Ct.Wall("p2", 2), Ct.Wall("b1", 3));
            ModelSnapshot b = Ct.Snap(new DateTime(2026, 12, 1), "B", Ct.Wall("p1", 1, len: 6000), Ct.Wall("p3", 4), Ct.Wall("b1", 3, len: 9000));
            a.Quantities = new List<ElementQuantity>
            {
                Ct.Concrete("p1", 1, 0.30), Ct.Concrete("p2", 2, 0.20), Ct.Concrete("b1", 3, 0.50, "OST_StructuralFraming")
            };
            b.Quantities = new List<ElementQuantity>
            {
                Ct.Concrete("p1", 1, 0.40), Ct.Concrete("p3", 4, 0.25), Ct.Concrete("b1", 3, 0.80, "OST_StructuralFraming")
            };
            return ModelComparer.Compare(a, b);
        }

        [Fact]
        public void Ecart_chiffre_avec_les_prix_du_BOQ_et_article_sans_prix_mis_a_part()
        {
            ComparisonResult r = Pair();
            var cfg = new CostConfiguration { Configuration = Ct.Config(200m), PriceSource = "test" };
            CostImpact cost = ChangeCosting.Compute(r, cfg);
            Assert.True(cost.Available);
            Assert.Equal("USD", cost.Currency);

            CostLine columns = cost.Lines.Single(l => l.Code == "03.01");
            Assert.Equal(0.50m, columns.QuantityA);
            Assert.Equal(0.65m, columns.QuantityB);
            Assert.Equal(200m, columns.UnitPrice);
            Assert.Equal(30m, columns.Delta);           // 0,15 m3 x 200
            CostLine beams = cost.Lines.Single(l => l.Code == "03.02");
            Assert.False(beams.IsPriced);
            Assert.Null(beams.Delta);                   // jamais de prix invente
            Assert.Equal(0.30m, beams.QuantityDelta);
            Assert.Equal(30m, cost.PricedDelta);
            Assert.Equal(1, cost.UnpricedChanged);
            Assert.Contains(cost.Notes, n => n.Key == "cost.unpriced");

            // Repartition par element (prorata de la quantite dans l'article).
            Assert.Equal(20m, r.Changes.Single(c => c.UniqueId == "p1").CostDelta);   // 60 - 60*... : 0,40/0,65*130 - 0,30/0,50*100 = 80 - 60
            Assert.Equal(-40m, r.Changes.Single(c => c.UniqueId == "p2").CostDelta);  // supprime : 0,20/0,50*100
            Assert.Equal(50m, r.Changes.Single(c => c.UniqueId == "p3").CostDelta);   // ajoute : 0,25/0,65*130
            ElementChange beam = r.Changes.Single(c => c.UniqueId == "b1");
            Assert.True(beam.CostIncomplete);
            Assert.Equal(0m, beam.CostDelta);

            Assert.NotNull(ChangeCosting.CurrencyWarning(cost, "XAF"));
            Assert.Null(ChangeCosting.CurrencyWarning(cost, "USD"));
        }

        [Fact]
        public void Sans_prix_rien_n_est_chiffre()
        {
            ComparisonResult r = Pair();
            CostImpact cost = ChangeCosting.Compute(r, new CostConfiguration { Configuration = Ct.Config(null) });
            Assert.True(cost.Available);
            Assert.Equal(0m, cost.PricedDelta);
            Assert.Equal(2, cost.UnpricedChanged);
            Assert.All(cost.Lines, l => Assert.Null(l.Delta));
        }

        [Fact]
        public void Instantane_sans_metre_ou_configuration_invalide()
        {
            ComparisonResult r = Pair();
            r.A.Quantities = null;
            CostImpact cost = ChangeCosting.Compute(r, new CostConfiguration { Configuration = Ct.Config(100m) });
            Assert.False(cost.Available);
            Assert.Equal("cost.no_quantities", cost.Reason.Key);
            Assert.Equal("A", cost.Reason.Args[0]);

            CostImpact bad = ChangeCosting.Compute(Pair(), CostConfiguration.Load(Paths.Temp(), Path.Combine(Paths.Temp(), "absent.json"), false));
            Assert.False(bad.Available);
            Assert.Equal("cost.config_error", bad.Reason.Key);
        }

        [Fact]
        public void Configuration_livree_du_BOQ_lisible_sans_prix_inventes()
        {
            CostConfiguration c = CostConfiguration.Load(Paths.BoqConfig, null, useCompanyLibrary: false);
            Assert.False(c.HasErrors, string.Join("\n", c.Issues.Select(i => i.Message)));
            Assert.Equal("installation", c.PriceSource);
            Assert.Empty(c.Configuration.Prices.Prices.Where(p => p.UnitPrice > 0));
        }
    }

    public class ReportTests
    {
        [Fact]
        public void Classeur_Excel_et_CSV_en_francais_et_en_anglais()
        {
            ModelSnapshot a = Ct.Snap(new DateTime(2026, 11, 1), "A", Ct.Wall("p1", 1), Ct.Wall("p2", 2));
            ModelSnapshot b = Ct.Snap(new DateTime(2026, 12, 1), "B", Ct.Wall("p1", 1, type: "Béton 20"), Ct.Wall("p3", 3));
            a.Quantities = new List<ElementQuantity> { Ct.Concrete("p1", 1, 0.3), Ct.Concrete("p2", 2, 0.2) };
            b.Quantities = new List<ElementQuantity> { Ct.Concrete("p1", 1, 0.3), Ct.Concrete("p3", 3, 0.4) };
            ComparisonResult r = ModelComparer.Compare(a, b);
            r.Cost = ChangeCosting.Compute(r, new CostConfiguration { Configuration = Ct.Config(100m), PriceSource = "prix.json" });
            string dir = Paths.Temp();
            foreach (string lang in new[] { "fr", "en" })
            {
                var ctx = new ReportContext
                {
                    Tr = Localizer.Load(Paths.Languages, lang), LicenseNotice = "Version d'évaluation", ToolVersion = "0.1.0",
                    CountryName = "Cameroun", ProjectCurrency = "XAF", GeneratedAt = new DateTime(2026, 12, 5)
                };
                string xlsx = Path.Combine(dir, "rapport-" + lang + ".xlsx");
                ChangeReport.WriteExcel(xlsx, r, ctx);
                using (var wb = new XLWorkbook(xlsx))
                {
                    Assert.Equal(5, wb.Worksheets.Count);
                    IXLWorksheet changes = wb.Worksheet(2);
                    Assert.Equal(lang == "fr" ? "Modifications" : "Changes", changes.Name);
                    Assert.Equal(lang == "fr" ? "Modifié" : "Modified", changes.Cell(2, 1).GetString());
                    IXLWorksheet summary = wb.Worksheet(1);
                    string all = string.Join("\n", summary.CellsUsed().Select(c => c.GetString()));
                    Assert.Contains("Version d'évaluation", all);
                    Assert.Contains("XAF", all);    // monnaie du projet differente : avertissement, sans conversion
                    IXLWorksheet cost = wb.Worksheet(4);
                    Assert.Equal("03.01", cost.Cell(2, 1).GetString());
                    Assert.Equal(20d, cost.Cell(3, 11).GetDouble()); // total chiffre : (0,3+0,4 - 0,5) x 100
                }
                string csv = Path.Combine(dir, "rapport-" + lang + ".csv");
                ChangeReport.WriteCsv(csv, r, ctx.Tr);
                string[] lines = File.ReadAllLines(csv);
                Assert.Equal(1 + 3, lines.Length);
                Assert.Contains(lang == "fr" ? "Béton 20" : "Béton 20", lines[1]);
            }
        }
    }

    public class ArchitectureTests
    {
        [Theory]
        [InlineData(typeof(StudioCatalog))]
        [InlineData(typeof(ModelComparer))]
        [InlineData(typeof(ChangeReport))]
        [InlineData(typeof(DanCI.BimDoctor.Core.HealthChecker))]
        [InlineData(typeof(DanCI.BimDoctor.Export.HealthWorkbook))]
        [InlineData(typeof(DanCI.Planning.Core.Linker))]
        [InlineData(typeof(DanCI.Planning.Export.PlanningWorkbook))]
        public void Aucune_reference_a_l_API_Revit_hors_de_l_extension(Type t)
        {
            AssemblyName[] refs = t.Assembly.GetReferencedAssemblies();
            Assert.DoesNotContain(refs, r => r.Name.StartsWith("RevitAPI", StringComparison.OrdinalIgnoreCase) || r.Name.StartsWith("Autodesk", StringComparison.OrdinalIgnoreCase));
        }
    }
}

namespace DanCI.Studio.Tests
{
    public class CompareOptionsFileTests
    {
        [Fact]
        public void Fichier_livre_identique_aux_valeurs_par_defaut()
        {
            var problems = new System.Collections.Generic.List<string>();
            DanCI.ChangeTracker.Core.CompareOptions file = StudioJson.Read<DanCI.ChangeTracker.Core.CompareOptions>(System.IO.Path.Combine(Paths.Config, "change_tracker.json"), problems);
            Assert.Empty(problems);
            DanCI.ChangeTracker.Core.CompareOptions d = DanCI.ChangeTracker.Core.CompareOptions.Default();
            Assert.Equal(d.LengthToleranceMm, file.LengthToleranceMm);
            Assert.Equal(d.IgnoredParameters, file.IgnoredParameters);
            Assert.Equal(d.GeometryParameters, file.GeometryParameters);
            Assert.Equal(d.IgnoredCategories, file.IgnoredCategories);
            Assert.Equal(d.MinimumSharedRatio, file.MinimumSharedRatio);
        }
    }
}
