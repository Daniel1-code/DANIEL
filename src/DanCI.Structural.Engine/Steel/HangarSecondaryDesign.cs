using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Eurocodes.EC3;

namespace DanCI.Structural.Engine.Steel
{
    /// <summary>Efforts de la stabilite longitudinale sous vent sur pignon (ELU, kN).</summary>
    public sealed class BracingForces
    {
        /// <summary>Reactions des tetes de potelets sur la poutre au vent.</summary>
        public List<double> PostTopReactionsKN { get; } = new List<double>();
        /// <summary>Effort tranchant maximal de la poutre au vent, a l'about (rive).</summary>
        public double GirderShearKN { get; set; }
        /// <summary>Traction de la diagonale de toiture la plus sollicitee.</summary>
        public double RoofDiagonalKN { get; set; }
        /// <summary>Effort horizontal en tete de palee de long-pan (poutre au vent + poteau d'angle).</summary>
        public double WallHeadKN { get; set; }
        /// <summary>Traction de la diagonale de palee.</summary>
        public double WallDiagonalKN { get; set; }
        /// <summary>Compression de la sabliere de la travee contreventee.</summary>
        public double EavesStrutKN { get; set; }
        public double RoofDiagonalAngleDeg { get; set; }
        /// <summary>Effort de semelle comprimee d'une traverse M_Ed / (h - t_f) (kN).</summary>
        public double FlangeForceKN { get; set; }
        /// <summary>Nombre de traverses stabilisees par une poutre au vent (m de 5.3.3).</summary>
        public int RestrainedFrames { get; set; }
        /// <summary>Portee de la poutre au vent, developpee le long des deux versants (mm).</summary>
        public double GirderSpanMm { get; set; }
        /// <summary>Imperfection e_0 = alpha_m L / 500 (mm).</summary>
        public double ImperfectionMm { get; set; }
        /// <summary>Force equivalente de stabilisation q_d (kN/m).</summary>
        public double StabilisingLoadKNm { get; set; }
        /// <summary>Effort tranchant d'about du a q_d (kN).</summary>
        public double StabilisingShearKN { get; set; }
        public double WallDiagonalAngleDeg { get; set; }
    }

    /// <summary>
    /// Structure secondaire du hangar, EN 1993-1-1 (NF EN 1993-1-1/NA) :
    /// lisses de bardage et potelets de pignon sous vent, poutre au vent de toiture et palees
    /// de long-pan en ronds tendus, sablieres en compression.
    /// </summary>
    public static class HangarSecondaryDesign
    {
        private const double GammaG = 1.35;
        private const double GammaQ = 1.5;
        private const double G = 9.81e-3;

        /// <summary>Pression nette sur parois (kN/m2), pression et depression, avec les c_pe des long-pans.</summary>
        public static (double pressure, double suction) WallWind(HangarSettings s)
        {
            double pressure = Math.Max(s.CpeWindwardWall - s.CpiNegative, s.CpeLeewardWall - s.CpiNegative);
            double suction = Math.Min(s.CpeLeewardWall - s.CpiPositive, s.CpeWindwardWall - s.CpiPositive);
            return (Math.Max(0, pressure) * s.WindPeakPressureKNm2, Math.Min(0, suction) * s.WindPeakPressureKNm2);
        }

        public static double RailSpacingMm(HangarSettings s) => s.EavesHeightMm / Math.Ceiling(s.EavesHeightMm / s.SideRailSpacingMaxMm);

        /// <summary>Positions des potelets le long du pignon (mm) et entraxe.</summary>
        public static (List<double> y, double spacing) GablePosts(HangarSettings s)
        {
            int posts = (int)Math.Ceiling(s.SpanMm / s.GablePostSpacingMaxMm);
            var y = Enumerable.Range(1, Math.Max(0, posts - 1)).Select(j => s.SpanMm * j / posts).ToList();
            return (y, s.SpanMm / posts);
        }

        public static double PostHeightMm(HangarSettings s, double y) =>
            s.EavesHeightMm + Math.Tan(s.PitchRad) * Math.Min(y, s.SpanMm - y);

        /// <summary>Element flechi sous vent : pression (semelle exterieure tenue) et depression (semelle interieure libre).</summary>
        private static void WindMember(MemberDesign md, SteelSection sec, StructuralSteel steel, double spanMm, double widthMm,
                                       double axialN, HangarSettings s, Ec3Parameters p, string what)
        {
            var (wp, ws) = WallWind(s);
            double w = widthMm / 1000.0;
            foreach (var (name, q, free) in new[]
            {
                ("ELU : 1,5 W (pression)", GammaQ * wp * w, false),
                ("ELU : 1,5 W (depression)", GammaQ * -ws * w, true)
            })
            {
                if (q <= 0) continue;
                var f = new SteelForces { AxialN = axialN, MomentYNmm = q * spanMm * spanMm / 8, ShearZN = q * spanMm / 2, Combination = name };
                List<CheckResult> section = CrossSectionResistance.Check(sec, steel, f, p, out ClassificationResult cls);
                foreach (CheckResult r in section) r.Description += free ? " (depression)" : " (pression)";
                md.Checks.AddRange(section);
                if (free || axialN > 0)
                {
                    var input = new StabilityInput
                    {
                        BucklingLengthYMm = spanMm, BucklingLengthZMm = spanMm,
                        LateralRestraintSpacingMm = free ? spanMm : RailSpacingMm(s), C1 = 1.132
                    };
                    foreach (CheckResult r in MemberStability.Check(sec, steel, f, input, cls.Section, p))
                    {
                        r.Description += free ? " (depression, semelle interieure libre)" : " (pression)";
                        md.Checks.Add(r);
                    }
                }
            }
            double qk = Math.Max(wp, -ws) * w;
            double deflection = 5 * qk * Math.Pow(spanMm, 4) / (384 * StructuralSteel.ElasticModulusMPa * sec.IyMm4);
            md.Checks.Add(new CheckResult
            {
                Code = "EN 1993-1-1 7.2", Clause = "7.2.1",
                Equation = "5 q L^4 / (384 E I) <= L / " + s.CladdingDeflectionLimit.ToString("F0", CultureInfo.InvariantCulture),
                Description = "Fleche des " + what + " sous vent",
                GoverningCombination = "ELS caracteristique W"
            }.Verify(Quantity.Length(deflection), Quantity.Length(spanMm / s.CladdingDeflectionLimit)));
        }

        private static CheckResult Assumption(string text) => new CheckResult
        {
            Code = MemberStability.Code, Clause = "6.3", Description = "Hypotheses", Comment = text, Status = CheckStatus.NotApplicable
        };

        /// <summary>Lisses de bardage isostatiques sur une travee, ame horizontale (vent selon l'axe fort).</summary>
        public static MemberDesign SideRails(HangarSettings s, SteelSection rail, Ec3Parameters p)
        {
            var md = new MemberDesign { Role = "Lisses", Section = rail.Name, MassKgPerM = rail.MassKgPerM };
            double spacing = RailSpacingMm(s);
            md.Checks.Add(Assumption(string.Format(CultureInfo.InvariantCulture,
                "Lisses isostatiques de {0:F0} mm, entraxe {1:F0} mm, vent selon l'axe fort. Poids propre et bardage repris par des suspentes " +
                "(flexion d'axe faible non verifiee). En depression, semelle interieure libre sur la travee.", s.BaySpacingMm, spacing)));
            WindMember(md, rail, new StructuralSteel(s.Grade), s.BaySpacingMm, spacing, 0, s, p, "lisses");
            return md;
        }

        /// <summary>Potelets de pignon articules en pied et en tete, le plus haut (au faitage) gouverne.</summary>
        public static MemberDesign GablePosts(HangarSettings s, SteelSection post, Ec3Parameters p)
        {
            var md = new MemberDesign { Role = "Potelets", Section = post.Name, MassKgPerM = post.MassKgPerM };
            var (y, spacing) = GablePosts(s);
            if (y.Count == 0)
            {
                md.Checks.Add(Assumption("Pas de potelet : la portee est inferieure a l'entraxe maximal des potelets."));
                return md;
            }
            double h = y.Max(v => PostHeightMm(s, v));
            double n = GammaG * post.MassKgPerM * G * h;
            md.Checks.Add(Assumption(string.Format(CultureInfo.InvariantCulture,
                "Potelet le plus haut : {0:F0} mm, largeur reprise {1:F0} mm, articule en pied et en tete (tete glissante : " +
                "pas de charge de toiture). Compression = poids propre. En depression, semelle interieure libre sur la hauteur.", h, spacing)));
            WindMember(md, post, new StructuralSteel(s.Grade), h, spacing, n, s, p, "potelets");
            return md;
        }

        /// <summary>
        /// Efforts de la stabilite longitudinale pour le vent sur un pignon : reactions de tete des
        /// potelets sur la poutre au vent (travee de rive), report aux rives par les diagonales
        /// tendues, puis palee de long-pan.
        /// </summary>
        /// <summary>
        /// Efforts de la poutre au vent et des palees. <paramref name="rafterMomentKNm"/> : plus grand
        /// moment de traverse, pour les forces de stabilisation de 5.3.3 (0 = non prises en compte).
        /// </summary>
        public static BracingForces Forces(HangarSettings s, HangarLayout layout, double rafterMomentKNm = 0)
        {
            var f = new BracingForces();
            var (wp, ws) = WallWind(s);
            double w = Math.Max(wp, -ws);
            var (y, spacing) = GablePosts(s);
            foreach (double v in y) f.PostTopReactionsKN.Add(GammaQ * w * spacing / 1000 * PostHeightMm(s, v) / 1000 / 2);
            f.GirderShearKN = f.PostTopReactionsKN.Sum() / 2;

            // 5.3.3 : stabilisation des semelles comprimees des traverses, partagee entre les deux
            // poutres au vent (travees de rive). delta_q pris egal a L / 2500 (poutre au vent raide).
            if (rafterMomentKNm > 0)
            {
                SteelSection rafter = SectionCatalog.Get(s.RafterSection);
                f.FlangeForceKN = rafterMomentKNm * 1000 / (rafter.HeightMm - rafter.FlangeThicknessMm);
                f.RestrainedFrames = (int)Math.Ceiling((s.BayCount + 1) / 2.0);
                f.GirderSpanMm = 2 * s.RafterLengthMm;
                double alphaM = Math.Sqrt(0.5 * (1 + 1.0 / f.RestrainedFrames));
                f.ImperfectionMm = alphaM * f.GirderSpanMm / 500;
                double deltaQ = f.GirderSpanMm / 2500;
                double sumN = f.RestrainedFrames * f.FlangeForceKN;
                f.StabilisingLoadKNm = sumN * 8 * (f.ImperfectionMm + deltaQ) / (f.GirderSpanMm * f.GirderSpanMm) * 1000;
                f.StabilisingShearKN = f.StabilisingLoadKNm * f.GirderSpanMm / 1000 / 2;
                f.GirderShearKN += f.StabilisingShearKN;
            }

            // Premier panneau de la poutre au vent, a la rive : largeur selon la pente.
            int panels = Math.Max(1, (int)Math.Round(s.RafterLengthMm / s.BaySpacingMm));
            int stations = layout.PurlinStations.Count - 1;
            double t1 = layout.PurlinStations[(int)Math.Round((double)stations / panels)];
            double a = t1 * s.RafterLengthMm;
            double cosRoof = s.BaySpacingMm / Math.Sqrt(s.BaySpacingMm * s.BaySpacingMm + a * a);
            f.RoofDiagonalKN = f.GirderShearKN / cosRoof;
            f.RoofDiagonalAngleDeg = Math.Acos(cosRoof) * 180 / Math.PI;

            // Poteau d'angle : demi-entraxe des potelets, tete reprise en rive.
            double corner = GammaQ * w * spacing / 2 / 1000 * s.EavesHeightMm / 1000 / 2;
            f.WallHeadKN = f.GirderShearKN + corner;
            double cosWall = s.BaySpacingMm / Math.Sqrt(s.BaySpacingMm * s.BaySpacingMm + s.EavesHeightMm * s.EavesHeightMm);
            f.WallDiagonalKN = f.WallHeadKN / cosWall;
            f.WallDiagonalAngleDeg = Math.Acos(cosWall) * 180 / Math.PI;
            f.EavesStrutKN = f.WallHeadKN;
            return f;
        }

        /// <summary>Resistance en traction d'un rond filete : min(A f_y / gamma_M0 ; 0,9 A_s f_u / gamma_M2) (N).</summary>
        public static double RodTension(double d, SteelGrade grade, Ec3Parameters p, out double gross, out double threaded)
        {
            var st = new StructuralSteel(grade);
            double area = Math.PI * d * d / 4;
            double As = ColumnBaseDesign.TensileStressAreas.TryGetValue((int)d, out double v) ? v : 0.78 * area;
            gross = area * st.YieldStrength(d) / p.GammaM0;
            threaded = 0.9 * As * st.UltimateStrength(d) / p.GammaM2;
            return Math.Min(gross, threaded);
        }

        /// <summary>Diagonales de toiture et de palee en ronds, travaillant en traction seule.</summary>
        public static MemberDesign Rods(HangarSettings s, BracingForces f, Ec3Parameters p)
        {
            double d = s.BracingRodDiameterMm;
            var md = new MemberDesign { Role = "Contreventements", Section = "Rond " + d.ToString("F0", CultureInfo.InvariantCulture), MassKgPerM = Math.PI * d * d / 4 * 1e-6 * StructuralSteel.DensityKgPerM3 };
            double nRd = RodTension(d, s.Grade, p, out double gross, out double threaded);
            md.Checks.Add(Assumption(string.Format(CultureInfo.InvariantCulture,
                "Vent sur pignon : reactions de tete des potelets {0} kN ; poutre au vent dans la travee de rive, effort tranchant " +
                "maximal {1:F1} kN ; palee de long-pan, effort en tete {2:F1} kN. Diagonales croisees en traction seule, la diagonale " +
                "comprimee etant negligee. Rond filete aux extremites (M{3:F0}).",
                string.Join(" / ", f.PostTopReactionsKN.Select(x => x.ToString("F1", CultureInfo.InvariantCulture))), f.GirderShearKN, f.WallHeadKN, d)));
            if (f.StabilisingLoadKNm > 0)
                md.Checks.Add(Assumption(string.Format(CultureInfo.InvariantCulture,
                    "Stabilisation des traverses (EN 1993-1-1 5.3.3) ajoutee au vent : N_Ed = M_Ed / (h - t_f) = {0:F0} kN par traverse " +
                    "(plus grand moment, prudent), m = {1} traverses par poutre au vent, L = {2:F0} mm, e_0 = {3:F1} mm, " +
                    "delta_q = L / 2500 ; q_d = {4:F2} kN/m, soit {5:F1} kN d'effort tranchant d'about. Les deux actions sont cumulees (prudent).",
                    f.FlangeForceKN, f.RestrainedFrames, f.GirderSpanMm, f.ImperfectionMm, f.StabilisingLoadKNm, f.StabilisingShearKN)));
            foreach (var (desc, n, angle) in new[]
            {
                ("Diagonale de la poutre au vent (toiture)", f.RoofDiagonalKN, f.RoofDiagonalAngleDeg),
                ("Diagonale de palee de long-pan", f.WallDiagonalKN, f.WallDiagonalAngleDeg)
            })
            {
                md.Checks.Add(new CheckResult
                {
                    Code = "EN 1993-1-1:2005", Clause = "6.2.3", Description = desc,
                    Equation = "N_Ed <= min(A f_y / gamma_M0 ; 0,9 A_s f_u / gamma_M2)",
                    GoverningCombination = "ELU : 1,5 W (vent sur pignon)"
                }.WithInput("angle avec les pannes / sablieres", new Quantity(angle, "deg", 1))
                 .WithInput("A f_y / gamma_M0", Quantity.Force(gross / 1e3))
                 .WithInput("0,9 A_s f_u / gamma_M2", Quantity.Force(threaded / 1e3))
                 .Verify(Quantity.Force(n), Quantity.Force(nRd / 1e3)));
            }
            return md;
        }

        /// <summary>Sablieres : montant comprime de la palee de long-pan, flechies par leur poids propre.</summary>
        public static MemberDesign EavesBeams(HangarSettings s, SteelSection beam, BracingForces f, Ec3Parameters p)
        {
            var md = new MemberDesign { Role = "Sablieres", Section = beam.Name, MassKgPerM = beam.MassKgPerM };
            var steel = new StructuralSteel(s.Grade);
            double l = s.BaySpacingMm;
            double q = GammaG * beam.MassKgPerM * G;
            var forces = new SteelForces
            {
                AxialN = f.EavesStrutKN * 1e3, MomentYNmm = q * l * l / 8, ShearZN = q * l / 2,
                Combination = "ELU : 1,35 G + 1,5 W (vent sur pignon)"
            };
            md.Checks.Add(Assumption(string.Format(CultureInfo.InvariantCulture,
                "Sabliere de la travee contreventee : compression {0:F1} kN (effort en tete de palee), longueur de flambement {1:F0} mm " +
                "dans les deux plans, flexion due au poids propre.", f.EavesStrutKN, l)));
            List<CheckResult> section = CrossSectionResistance.Check(beam, steel, forces, p, out ClassificationResult cls);
            md.Checks.AddRange(section);
            var input = new StabilityInput { BucklingLengthYMm = l, BucklingLengthZMm = l, LateralRestraintSpacingMm = l, C1 = 1.132 };
            md.Checks.AddRange(MemberStability.Check(beam, steel, forces, input, cls.Section, p));
            return md;
        }

        /// <summary>Toute la structure secondaire pour les profiles et le rond des reglages.</summary>
        public static void Design(HangarSettings s, HangarLayout layout, Ec3Parameters p, HangarDesignResult result)
        {
            p = p ?? Ec3Parameters.France;
            result.Bracing = Forces(s, layout, result.RafterMaxMomentKNm);
            result.SideRails = SideRails(s, SectionCatalog.Get(s.SideRailSection), p);
            result.GablePosts = GablePosts(s, SectionCatalog.Get(s.GablePostSection), p);
            result.EavesBeams = EavesBeams(s, SectionCatalog.Get(s.EavesBeamSection), result.Bracing, p);
            result.BracingRods = Rods(s, result.Bracing, p);
        }

        /// <summary>Profiles IPE les plus legers et plus petit rond qui conviennent ; modifie les reglages.</summary>
        public static void Optimize(HangarSettings s, HangarLayout layout, Ec3Parameters p, double rafterMomentKNm = 0)
        {
            p = p ?? Ec3Parameters.France;
            var ipe = SectionCatalog.OfFamily(SectionFamily.IPE).OrderBy(x => x.MassKgPerM).ToList();
            var f = Forces(s, layout, rafterMomentKNm);
            s.SideRailSection = (ipe.FirstOrDefault(x => SideRails(s, x, p).IsValid) ?? ipe.Last()).Name;
            s.GablePostSection = (ipe.FirstOrDefault(x => GablePosts(s, x, p).IsValid) ?? ipe.Last()).Name;
            s.EavesBeamSection = (ipe.FirstOrDefault(x => EavesBeams(s, x, f, p).IsValid) ?? ipe.Last()).Name;
            foreach (double d in new[] { 12.0, 16, 20, 24, 27, 30 })
            {
                s.BracingRodDiameterMm = d;
                if (Rods(s, f, p).IsValid) break;
            }
        }
    }
}
