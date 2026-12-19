using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Revisions;
using Xunit;

namespace DanCI.BOQ.Tests
{
    /// <summary>« Ce qui a changé » (0.122.0) : historique des analyses et comparaison automatique.</summary>
    public class AnalysisHistoryTests
    {
        private static BoqSnapshot Snap(DateTime date, decimal qty, decimal pu = 10m, string fp = "F1")
        {
            return new BoqSnapshot
            {
                Date = date, Currency = "USD", Fingerprint = fp,
                TotalIncludingVat = qty * pu, WorksTotal = qty * pu,
                Lots = new List<SnapshotLot> { new SnapshotLot { Code = "03", Designation = "Béton armé", Total = qty * pu } },
                Lines = new List<SnapshotLine> { new SnapshotLine { Code = "03.01", Lot = "03", Designation = "Poteaux", Unit = "m3", Quantity = qty, UnitPrice = pu, Amount = qty * pu } }
            };
        }

        [Fact]
        public void Premiere_analyse_rien_a_comparer_mais_memorisee()
        {
            var h = new AnalysisHistoryFile();
            Assert.Null(AnalysisHistory.Record(h, Snap(new DateTime(2026, 11, 28), 10m), "Modèle entier"));
            Assert.Single(h.Analyses);
        }

        [Fact]
        public void Changement_de_quantite_detecte_avec_l_ecart_exact()
        {
            var h = new AnalysisHistoryFile();
            AnalysisHistory.Record(h, Snap(new DateTime(2026, 11, 28), 10m), "Modèle entier");
            RevisionComparison c = AnalysisHistory.Record(h, Snap(new DateTime(2026, 12, 4), 12.5m, fp: "F2"), "Modèle entier");
            Assert.NotNull(c);
            Assert.True(AnalysisHistory.Differs(c));
            LineChange l = c.Lines.Single();
            Assert.Equal(ChangeKind.Modified, l.Kind);
            Assert.Equal(25m, l.Delta);
            Assert.Equal(2, h.Analyses.Count);
        }

        [Fact]
        public void Relancer_sans_changement_garde_la_comparaison_avec_l_etat_precedent()
        {
            var h = new AnalysisHistoryFile();
            AnalysisHistory.Record(h, Snap(new DateTime(2026, 11, 28), 10m), "Modèle entier");
            AnalysisHistory.Record(h, Snap(new DateTime(2026, 12, 4), 12m, fp: "F2"), "Modèle entier");
            RevisionComparison again = AnalysisHistory.Record(h, Snap(new DateTime(2026, 12, 5), 12m, fp: "F2"), "Modèle entier");
            Assert.Equal(2, h.Analyses.Count);                              // pas de doublon
            Assert.Equal(new DateTime(2026, 11, 28), again.A.Date);          // toujours compare a l'etat different
            Assert.Equal(20m, again.Lines.Single().Delta);
        }

        [Fact]
        public void Perimetres_differents_jamais_compares()
        {
            var h = new AnalysisHistoryFile();
            AnalysisHistory.Record(h, Snap(new DateTime(2026, 11, 28), 10m), "Modèle entier");
            Assert.Null(AnalysisHistory.Record(h, Snap(new DateTime(2026, 12, 4), 3m, fp: "F9"), "Sélection (12 éléments)"));
        }

        [Fact]
        public void Tout_identique_comparaison_sans_changement()
        {
            var h = new AnalysisHistoryFile();
            AnalysisHistory.Record(h, Snap(new DateTime(2026, 11, 28), 10m), "Modèle entier");
            RevisionComparison c = AnalysisHistory.Record(h, Snap(new DateTime(2026, 12, 4), 10m), "Modèle entier");
            Assert.NotNull(c);
            Assert.False(AnalysisHistory.Differs(c));
            Assert.Single(h.Analyses);
        }

        [Fact]
        public void Au_plus_vingt_analyses_et_aller_retour_fichier()
        {
            var h = new AnalysisHistoryFile();
            for (int i = 0; i < 25; i++) AnalysisHistory.Record(h, Snap(new DateTime(2026, 1, 1).AddDays(i), 10m + i, fp: "F" + i), "Modèle entier");
            Assert.Equal(AnalysisHistory.MaxRecords, h.Analyses.Count);
            Assert.Equal(new DateTime(2026, 1, 1).AddDays(24), h.Analyses.Last().Snapshot.Date);
            string dir = Path.Combine(Path.GetTempPath(), "danci_hist_" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = AnalysisHistory.PathFor(Path.Combine(dir, "Villa" + ProjectFile.Extension));
                Assert.EndsWith("Villa" + AnalysisHistory.Suffix, path);
                AnalysisHistory.Save(path, h);
                AnalysisHistory.Save(path, h); // remplacement
                var issues = new List<BoqIssue>();
                AnalysisHistoryFile back = AnalysisHistory.Load(path, issues);
                Assert.Empty(issues);
                Assert.Equal(20, back.Analyses.Count);
                Assert.Equal(h.Analyses[3].Snapshot.Lines[0].Quantity, back.Analyses[3].Snapshot.Lines[0].Quantity);
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
