using System;
using DanCI.Structural.Engine.Analysis;
using Xunit;

namespace DanCI.Structural.Tests.Steel
{
    /// <summary>
    /// Solveur de portique plan, confronte a des solutions fermees de la resistance des
    /// materiaux. Unites : N, mm.
    /// </summary>
    public class FrameModel2DTests
    {
        private const double I = 8.356e7;   // IPE 300
        private const double A = 5381.0;

        [Fact]
        public void Poutre_Bi_Encastree_Moments_qL2_Sur_12_Et_24()
        {
            // q = 10 N/mm (10 kN/m), L = 6 m : M_appui = qL^2/12 = 30 kN.m, M_travee = qL^2/24 = 15 kN.m.
            var model = new FrameModel2D();
            var a = model.AddNode("A", 0, 0, SupportKind.Fixed);
            var b = model.AddNode("B", 6000, 0, SupportKind.Fixed);
            var beam = model.AddMember("AB", a, b, A, I);
            var lc = new FrameLoadCase { Name = "q" }.AddMemberLoad(beam, 0, -10.0);
            FrameResult r = model.Solve(lc);

            Assert.Equal(-30e6, r.At(beam, 0).M, 0);
            Assert.Equal(15e6, r.At(beam, 3000).M, 0);
            Assert.Equal(-30e6, r.At(beam, 6000).M, 0);
            Assert.Equal(30000, r.Reaction(a).ry, 0);
        }

        [Fact]
        public void Poutre_Isostatique_Fleche_5qL4_Sur_384EI()
        {
            // Appui double + appui simple modelise par un noeud intermediaire libre au milieu.
            var model = new FrameModel2D();
            var a = model.AddNode("A", 0, 0, SupportKind.Pinned);
            var m = model.AddNode("M", 3000, 0);
            var b = model.AddNode("B", 6000, 0, SupportKind.Pinned);
            var left = model.AddMember("AM", a, m, A, I);
            var right = model.AddMember("MB", m, b, A, I);
            var lc = new FrameLoadCase { Name = "q" }.AddMemberLoad(left, 0, -10).AddMemberLoad(right, 0, -10);
            FrameResult r = model.Solve(lc);

            // Deux appuis doubles bloquent aussi l'allongement : sans effort horizontal
            // applique, l'effort normal reste nul et la poutre se comporte comme isostatique.
            double expected = 5.0 * 10 * Math.Pow(6000, 4) / (384.0 * 210000 * I);
            Assert.Equal(-expected, r.Displacement(m).uy, 3);
            Assert.Equal(45e6, r.At(left, 3000).M, 0);
        }

        [Fact]
        public void Portique_Rectangulaire_Articule_Formule_De_Kleinlogel()
        {
            // Pieds articules, traverse chargee uniformement :
            // k = I_traverse h / (I_poteau L), M_angle = q L^2 / (4 (2k + 3)).
            double h = 5000, l = 12000, q = 20.0, iCol = 1.8263e8, iBeam = 8.356e7;
            var model = new FrameModel2D();
            var a = model.AddNode("A", 0, 0, SupportKind.Pinned);
            var b = model.AddNode("B", 0, h);
            var c = model.AddNode("C", l, h);
            var d = model.AddNode("D", l, 0, SupportKind.Pinned);
            model.AddMember("AB", a, b, 11250, iCol);
            var beam = model.AddMember("BC", b, c, A, iBeam);
            model.AddMember("CD", c, d, 11250, iCol);
            FrameResult r = model.Solve(new FrameLoadCase { Name = "q" }.AddMemberLoad(beam, 0, -q));

            double k = iBeam * h / (iCol * l);
            double expected = q * l * l / (4 * (2 * k + 3));
            // L'effort normal dans les barres raccourcit tres legerement les poteaux :
            // la formule les suppose inextensibles, d'ou une tolerance de 0,5 %.
            Assert.InRange(-r.At(beam, 0).M, expected * 0.995, expected * 1.005);
            Assert.InRange(Math.Abs(r.Reaction(a).rx), expected / h * 0.995, expected / h * 1.005);
        }

        [Fact]
        public void Un_Mecanisme_Est_Refuse_Avec_Un_Message_Clair()
        {
            var model = new FrameModel2D();
            var a = model.AddNode("A", 0, 0, SupportKind.Pinned);
            var b = model.AddNode("B", 0, 3000);
            model.AddMember("AB", a, b, A, I);
            var ex = Assert.Throws<InvalidOperationException>(
                () => model.Solve(new FrameLoadCase().AddNodeLoad(b, 1000, 0)));
            Assert.Contains("mecanisme", ex.Message);
        }
    }
}
