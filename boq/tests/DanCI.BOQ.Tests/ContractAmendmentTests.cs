using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Contract;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Revisions;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>Avenants (0.132.0) : marche de reference fige et ecarts chiffres aux PU du marche.</summary>
    public class ContractAmendmentTests
    {
        private static SnapshotLine Line(string code, string lot, decimal qty, decimal? pu) =>
            new SnapshotLine { Code = code, Lot = lot, Designation = "Article " + code, Unit = "m3", Quantity = qty, UnitPrice = pu, Amount = pu.HasValue ? qty * pu.Value : (decimal?)null };

        private static BoqSnapshot Snap(string fp, params SnapshotLine[] lines) => new BoqSnapshot
        {
            Date = new DateTime(2026, 12, 1), Currency = "XAF", Fingerprint = fp,
            Lots = lines.Select(l => l.Lot).Distinct().Select(c => new SnapshotLot { Code = c, Designation = "Lot " + c }).ToList(),
            Lines = lines.ToList()
        };

        private static ContractElement El(string uid, string line, double v, string level = "RDC") =>
            new ContractElement { UniqueId = uid, ElementId = 1, Category = "Murs", Level = level, LineCode = line, Unit = "m3", Value = v };

        private static ContractBaseline Baseline(BoqSnapshot s, params ContractElement[] els) =>
            new ContractBaseline { Label = "Marché signé", Date = s.Date, Scope = "Modèle entier", Snapshot = s, Elements = els.ToList() };

        [Fact]
        public void Ecart_de_quantite_chiffre_au_prix_du_marche_pas_au_prix_actuel()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)));
            var now = Snap("F2", Line("03.01", "03", 12.5m, 150m));   // le PU actuel a change : ignore
            AmendmentComparison c = AmendmentComparer.Compare(b, now, new List<ContractElement>());
            AmendmentLine l = c.Lines.Single();
            Assert.Equal(2.5m, l.DeltaQuantity);
            Assert.Equal(250m, l.Amount);
            Assert.Equal(250m, c.PricedDelta);
            Assert.Equal(0, c.LinesToPrice);
        }

        [Fact]
        public void Article_nouveau_jamais_chiffre_prix_a_saisir()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)));
            var now = Snap("F2", Line("03.01", "03", 10m, 100m), Line("05.02", "05", 4m, 80m));
            AmendmentComparison c = AmendmentComparer.Compare(b, now, null);
            AmendmentLine added = c.Lines.Single(l => l.Code == "05.02");
            Assert.Equal(ChangeKind.Added, added.Kind);
            Assert.Null(added.Amount);                 // pas de prix invente, meme si le devis actuel en a un
            Assert.True(added.NeedsPrice);
            Assert.Equal(80m, added.CurrentUnitPrice);  // affiche a titre indicatif seulement
            Assert.Equal(1, c.LinesToPrice);
            Assert.Equal(0m, c.PricedDelta);
        }

        [Fact]
        public void Article_supprime_deduit_au_prix_du_marche()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m), Line("03.02", "03", 2m, 50m)));
            var now = Snap("F2", Line("03.01", "03", 10m, 100m));
            AmendmentComparison c = AmendmentComparer.Compare(b, now, null);
            AmendmentLine removed = c.Lines.Single(l => l.Code == "03.02");
            Assert.Equal(ChangeKind.Removed, removed.Kind);
            Assert.Equal(-100m, removed.Amount);
            Assert.Equal(-100m, c.PricedDecrease);
            Assert.Equal(-100m, c.Lots.Single().PricedAmount);
        }

        [Fact]
        public void Article_du_marche_sans_prix_reste_a_saisir()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, null)));
            var now = Snap("F2", Line("03.01", "03", 11m, 100m));
            AmendmentComparison c = AmendmentComparer.Compare(b, now, null);
            Assert.True(c.Lines.Single().NeedsPrice);
            Assert.Null(c.Lines.Single().Amount);
        }

        [Fact]
        public void Seul_le_prix_change_hors_avenant()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)));
            var now = Snap("F1", Line("03.01", "03", 10m, 120m));
            AmendmentComparison c = AmendmentComparer.Compare(b, now, null);
            Assert.False(c.HasChanges);
            Assert.Equal(0m, c.PricedDelta);
            Assert.Equal(1, c.PriceOnlyChanges);
            Assert.True(c.SameModel);
        }

        [Fact]
        public void Elements_ajoutes_supprimes_modifies_par_niveau()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)),
                El("A", "03.01", 4), El("B", "03.01", 6, "R+1"), El("C", "03.01", 1));
            var now = Snap("F2", Line("03.01", "03", 11m, 100m));
            var current = new List<ContractElement> { El("A", "03.01", 4.0001), El("B", "03.01", 7, "R+1"), El("D", "03.01", 0.5, "R+1") };
            AmendmentComparison c = AmendmentComparer.Compare(b, now, current);
            Assert.Equal(3, c.Elements.Count);   // A identique a la tolerance pres
            Assert.Equal(ChangeKind.Modified, c.Elements.Single(e => e.UniqueId == "B").Kind);
            Assert.Equal(1d, c.Elements.Single(e => e.UniqueId == "B").Delta, 6);
            Assert.Equal(ChangeKind.Removed, c.Elements.Single(e => e.UniqueId == "C").Kind);
            Assert.Equal(ChangeKind.Added, c.Elements.Single(e => e.UniqueId == "D").Kind);
            AmendmentLevel r1 = c.Levels.Single(l => l.Level == "R+1");
            Assert.Equal(1, r1.Added);
            Assert.Equal(1, r1.Modified);
            Assert.Equal(1, c.Levels.Single(l => l.Level == "RDC").Removed);
        }

        [Fact]
        public void Meme_element_sur_un_meme_article_additionne()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)), El("A", "03.01", 2), El("A", "03.01", 3));
            var now = Snap("F1", Line("03.01", "03", 10m, 100m));
            AmendmentComparison c = AmendmentComparer.Compare(b, now, new List<ContractElement> { El("A", "03.01", 5) });
            Assert.Empty(c.Elements);
        }

        [Fact]
        public void Perimetre_different_signale()
        {
            var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)));
            AmendmentComparison c = AmendmentComparer.Compare(b, Snap("F1", Line("03.01", "03", 10m, 100m)), null, "Vue active : Niveau 1");
            Assert.True(c.ScopeDiffers);
        }

        [Fact]
        public void Enregistrer_puis_relire_le_marche()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-marche-" + Guid.NewGuid().ToString("N"));
            try
            {
                string project = Path.Combine(dir, "Immeuble" + ProjectFile.Extension);
                string path = ContractBaselineStore.PathFor(project);
                Assert.EndsWith("Immeuble_DanCI_marche.json", path);
                var b = Baseline(Snap("F1", Line("03.01", "03", 10m, 100m)), El("A", "03.01", 2));
                ContractBaselineStore.Save(path, b);
                ContractBaselineStore.Save(path, b);   // remplacement d'un fichier existant
                var issues = new List<BoqIssue>();
                ContractBaseline back = ContractBaselineStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal("Marché signé", back.Label);
                Assert.Equal(100m, back.Snapshot.Lines.Single().UnitPrice);
                Assert.Equal("A", back.Elements.Single().UniqueId);
                Assert.Null(ContractBaselineStore.Load(Path.Combine(dir, "absent.json"), issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void Fichier_illisible_signale_sans_planter()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-marche-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "x_DanCI_marche.json");
                File.WriteAllText(path, "{ pas du json");
                var issues = new List<BoqIssue>();
                Assert.Null(ContractBaselineStore.Load(path, issues));
                Assert.NotEmpty(issues);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
