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
    /// <summary>Avenants numerotes (0.133.0) : ce qui reste a passer, creation, prix nouveaux, validation, refus.</summary>
    public class AmendmentRegisterTests
    {
        private static SnapshotLine Line(string code, decimal qty, decimal? pu) =>
            new SnapshotLine { Code = code, Lot = "03", Designation = "Article " + code, Unit = "m3", Quantity = qty, UnitPrice = pu };

        private static BoqSnapshot Snap(params SnapshotLine[] lines) => new BoqSnapshot
        {
            Date = new DateTime(2026, 12, 1), Currency = "XAF", Fingerprint = "F", WorksTotal = 1000m,
            Lots = new List<SnapshotLot> { new SnapshotLot { Code = "03", Designation = "Béton" } }, Lines = lines.ToList()
        };

        private static readonly ContractBaseline Marche = new ContractBaseline
        {
            Label = "Marché signé", Date = new DateTime(2026, 12, 1), Snapshot = Snap(Line("03.01", 10m, 100m))
        };

        private static AmendmentComparison Cmp(AmendmentRegister r, params SnapshotLine[] now) =>
            AmendmentComparer.Compare(Marche, Snap(now), null, null, r?.AgreedPriceMap());

        [Fact]
        public void Premier_avenant_reprend_tous_les_ecarts()
        {
            var r = new AmendmentRegister();
            AmendmentRecord a = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, DateTime.Today);
            Assert.Equal(1, a.Number);
            Assert.Equal("Avenant n° 1", a.Title);
            Assert.Equal(200m, a.Total);
            Assert.True(a.IsComplete);
            Assert.Equal(AmendmentStatus.Proposed, a.Status);
        }

        [Fact]
        public void Deuxieme_avenant_seulement_le_nouvel_ecart()
        {
            var r = new AmendmentRegister();
            AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, DateTime.Today);
            Assert.Null(AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, DateTime.Today)); // rien de neuf
            AmendmentRecord a2 = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 15m, 100m)), r, "Extension R+1", DateTime.Today);
            Assert.Equal(2, a2.Number);
            Assert.Equal(3m, a2.Lines.Single().DeltaQuantity);
            Assert.Equal(300m, a2.Total);
        }

        [Fact]
        public void Avenant_refuse_ne_couvre_rien()
        {
            var r = new AmendmentRegister();
            AmendmentRecord a1 = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, DateTime.Today);
            Assert.Null(AmendmentBook.Refuse(a1, "MOA", "Hors programme", DateTime.Today));
            List<AmendmentRecordLine> pending = AmendmentBook.Pending(Cmp(r, Line("03.01", 12m, 100m)), r);
            Assert.Equal(2m, pending.Single().DeltaQuantity);
        }

        [Fact]
        public void Prix_nouveau_obligatoire_avant_validation()
        {
            var r = new AmendmentRegister();
            AmendmentRecord a = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 10m, 100m), Line("05.01", 4m, 80m)), r, null, DateTime.Today);
            Assert.False(a.IsComplete);
            Assert.Null(a.Lines.Single().UnitPrice);          // jamais le PU du devis actuel
            Assert.NotNull(AmendmentBook.Validate(a, "MOE", DateTime.Today));
            r.AgreedPrices.Add(new AgreedPrice { Code = "05.01", UnitPrice = 75m, Date = DateTime.Today });
            Assert.Equal(1, AmendmentBook.ApplyAgreedPrices(r));
            Assert.Equal(300m, a.Total);
            Assert.Null(AmendmentBook.Validate(a, "MOE", DateTime.Today));
            Assert.Equal(AmendmentStatus.Validated, a.Status);
            Assert.Equal(300m, r.ValidatedTotal);
        }

        [Fact]
        public void Prix_convenu_chiffre_la_comparaison()
        {
            var r = new AmendmentRegister();
            r.AgreedPrices.Add(new AgreedPrice { Code = "05.01", UnitPrice = 75m, Date = DateTime.Today });
            AmendmentComparison c = Cmp(r, Line("03.01", 10m, 100m), Line("05.01", 4m, 80m));
            AmendmentLine l = c.Lines.Single(x => x.Code == "05.01");
            Assert.True(l.UsesAgreedPrice);
            Assert.Equal(300m, l.Amount);
            Assert.Equal(0, c.LinesToPrice);
        }

        [Fact]
        public void Validation_demande_un_nom_et_un_avenant_propose()
        {
            var r = new AmendmentRegister();
            AmendmentRecord a = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 9m, 100m)), r, null, DateTime.Today);
            Assert.Equal(-100m, a.Decrease);
            Assert.NotNull(AmendmentBook.Validate(a, " ", DateTime.Today));
            Assert.Null(AmendmentBook.Validate(a, "MOE", DateTime.Today));
            Assert.NotNull(AmendmentBook.Validate(a, "MOE", DateTime.Today));   // deja valide
            Assert.NotNull(AmendmentBook.Refuse(a, "MOA", null, DateTime.Today));
            Assert.NotNull(AmendmentBook.DeleteLastProposed(r));                // valide : plus supprimable
        }

        [Fact]
        public void Supprimer_le_dernier_propose()
        {
            var r = new AmendmentRegister();
            AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, DateTime.Today);
            Assert.Null(AmendmentBook.DeleteLastProposed(r));
            Assert.Empty(r.Amendments);
            Assert.Equal(1, r.NextNumber);
        }

        [Fact]
        public void Article_retire_apres_avenant_annule_le_reste()
        {
            var r = new AmendmentRegister();
            AmendmentBook.CreateNext(Cmp(r, Line("03.01", 10m, 100m), Line("05.01", 4m, null)), r, null, DateTime.Today);
            List<AmendmentRecordLine> pending = AmendmentBook.Pending(Cmp(r, Line("03.01", 10m, 100m)), r);
            Assert.Equal(-4m, pending.Single().DeltaQuantity);
        }

        [Fact]
        public void Enregistrer_et_relire_le_registre()
        {
            string dir = Path.Combine(Path.GetTempPath(), "danci-av-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = AmendmentRegisterStore.PathFor(Path.Combine(dir, "Immeuble" + ProjectFile.Extension));
                Assert.EndsWith("Immeuble_DanCI_avenants.json", path);
                var r = new AmendmentRegister();
                AmendmentRecord a = AmendmentBook.CreateNext(Cmp(r, Line("03.01", 12m, 100m)), r, null, new DateTime(2026, 12, 6));
                AmendmentBook.Validate(a, "MOE", new DateTime(2026, 12, 6));
                AmendmentRegisterStore.Save(path, r);
                AmendmentRegisterStore.Save(path, r);
                var issues = new List<BoqIssue>();
                AmendmentRegister back = AmendmentRegisterStore.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(AmendmentStatus.Validated, back.Amendments.Single().Status);
                Assert.Equal(200m, back.ValidatedTotal);
                Assert.Contains("\"Validated\"", File.ReadAllText(path));
                Assert.Empty(AmendmentRegisterStore.Load(Path.Combine(dir, "absent.json"), issues).Amendments);
                File.WriteAllText(path, "{ pas du json");
                Assert.Null(AmendmentRegisterStore.Load(path, issues));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
