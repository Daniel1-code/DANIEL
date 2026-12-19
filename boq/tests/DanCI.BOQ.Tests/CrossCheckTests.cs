using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Configuration;
using DanCI.BOQ.Core.Engine;
using DanCI.BOQ.Core.Model;
using DanCI.BOQ.Core.Validation;
using Xunit;

namespace DanCI.BOQ.Tests
{
    public class CrossCheckTests
    {
        private static ElementQuantity Concrete(long id, double v, double revit) => new ElementQuantity
        {
            ElementId = id, Category = "OST_StructuralColumns", Kind = QuantityKinds.ConcreteVolume, Unit = BoqUnit.CubicMeter, Value = v, Material = "Béton C25/30",
            Family = "Poteau", TypeName = "30x30", Level = "RDC", MethodCode = "T",
            Parameters = new Dictionary<string, string> { [RevitValues.VolumeM3] = revit.ToString(System.Globalization.CultureInfo.InvariantCulture) }
        };

        private static ElementQuantity Door(long id) => new ElementQuantity
        {
            ElementId = id, Category = "OST_Doors", Kind = QuantityKinds.Count, Unit = BoqUnit.Each, Value = 1, Family = "Porte", TypeName = "P90", Level = "RDC", MethodCode = "T"
        };

        [Fact]
        public void Totaux_du_BOQ_et_de_Revit_ecarts_expliques()
        {
            BoqConfiguration c = ConfigurationLoader.LoadDirectory(TestData.ConfigDirectory()).Configuration;
            BoqResult boq = new BoqEngine().Build(new[] { Concrete(1, 0.27, 0.27), Concrete(2, 0.27, 0.27), Door(10), Door(11) }, c);
            var revit = new Dictionary<string, double> { [RevitValues.CountKey("OST_Doors")] = 3, [RevitValues.CountKey("OST_StructuralColumns")] = 2 };
            var items = CrossCheck.Build(boq, revit);
            CrossCheckItem beton = items.Single(i => i.Subject == "Béton des poteaux");
            Assert.Equal(CrossCheck.Ok, beton.Status);
            Assert.Equal(0.0, beton.GapPct.Value, 6);
            CrossCheckItem doors = items.Single(i => i.Subject == "Nombre de portes");
            Assert.Equal(2, doors.Boq);
            Assert.Equal(3, doors.Revit);
            Assert.Equal(CrossCheck.Explained, doors.Status);                  // une porte de Revit absente du BOQ : expliquee (exclus)
            Assert.Contains("Exclus", doors.Explanation);
            Assert.Equal(CrossCheck.Ok, items.Single(i => i.Subject == "Nombre de poteaux").Status);
        }

        [Fact]
        public void Note_de_methode_tiree_du_projet()
        {
            var ctx = ExportTests.Context();
            var note = DanCI.BOQ.Export.MethodNote.Build(ctx);
            Assert.Contains(note, s => s.Title == "Objet et source");
            Assert.Contains(note, s => s.Title == "Ce qui est estimé, et comment");
            Assert.Contains(note.SelectMany(s => s.Lines), l => l.Contains("350 kg/m³"));
            Assert.Contains(note.SelectMany(s => s.Lines), l => l.Contains("Recoupement avec Revit"));
        }
    }
}
