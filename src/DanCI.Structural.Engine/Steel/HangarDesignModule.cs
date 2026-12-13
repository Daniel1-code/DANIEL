using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Core.Steel;
using DanCI.Structural.Engine.Analysis;
using DanCI.Structural.Eurocodes.EC3;

namespace DanCI.Structural.Engine.Steel
{
    /// <summary>
    /// Dimensionnement d'un hangar a portiques selon les Eurocodes (Annexes Nationales
    /// francaises pour les coefficients partiels) :
    /// <list type="number">
    /// <item>charges caracteristiques G, S (EN 1991-1-3, cas equilibre et desequilibres), W
    ///   (EN 1991-1-4, vent transversal, deux valeurs de c_pi) ;</item>
    /// <item>combinaisons ELU EN 1990 eq. 6.10, avec defauts globaux d'aplomb EN 1993-1-1
    ///   5.3.2 ;</item>
    /// <item>analyse elastique du portique courant, sensibilite aux effets du second ordre
    ///   par la methode de Horne (5.2.1(4)B), amplification 5.2.2(5)B si 3 &lt;= alpha_cr &lt; 10 ;</item>
    /// <item>verifications EN 1993-1-1 des poteaux, traverses et pannes, et ELS.</item>
    /// </list>
    /// Les efforts du portique courant (largeur de reprise = entraxe) gouvernent : les
    /// portiques de pignon n'en recoivent que la moitie.
    /// </summary>
    public static class HangarDesignModule
    {
        public const string Name = "DanCI Steel Hangar";

        /// <summary>Coefficients psi_0 de l'EN 1990 tableau A1.1 (neige altitude &lt;= 1000 m, vent).</summary>
        private const double Psi0Snow = 0.5;
        private const double Psi0Wind = 0.6;
        private const double GammaG = 1.35;
        private const double GammaQ = 1.5;

        public static HangarDesignResult Design(HangarSettings settings, Ec3Parameters p = null)
        {
            p = p ?? Ec3Parameters.France;
            var s = settings.Clone();
            var layout = HangarLayout.Build(s);
            var steel = new StructuralSteel(s.Grade);
            SteelSection column = SectionCatalog.Get(s.ColumnSection);
            SteelSection rafter = SectionCatalog.Get(s.RafterSection);
            SteelSection purlin = SectionCatalog.Get(s.PurlinSection);

            var result = new HangarDesignResult
            {
                Settings = s,
                Layout = layout,
                Columns = new MemberDesign { Role = "Poteaux", Section = column.Name, MassKgPerM = column.MassKgPerM },
                Rafters = new MemberDesign { Role = "Traverses", Section = rafter.Name, MassKgPerM = rafter.MassKgPerM },
                Purlins = new MemberDesign { Role = "Pannes", Section = purlin.Name, MassKgPerM = purlin.MassKgPerM }
            };

            var frame = BuildFrame(s, column, rafter);
            var cases = BuildLoadCases(s, frame, column, rafter);
            DesignFrame(s, steel, column, rafter, frame, cases, layout, p, result);
            DesignPurlins(s, steel, purlin, layout, p, result);
            DesignColumnBase(s, column, p, result);
            DesignEavesJoint(s, column, rafter, p, result);
            DesignPurlinCleat(s, purlin, rafter, layout, p, result);
            HangarSecondaryDesign.Design(s, layout, p, result);
            result.ApexJoint = ApexJointDesign.Size(rafter, s.Grade, s.RoofPitchDeg, s.ApexHaunchDepthMm, s.JointBoltGrade, result.ApexActions, p);

            int frames = s.BayCount + 1;
            result.SteelMassKg = frames * (2 * s.EavesHeightMm * column.MassKgPerM + 2 * s.RafterLengthMm * rafter.MassKgPerM) / 1000.0
                                 + layout.OfRole(HangarMemberRole.Purlin).Sum(m => m.LengthMm) * purlin.MassKgPerM / 1000.0;

            result.Notes.Add("Effort du vent : vent transversal (perpendiculaire au faitage) de gauche a droite ; " +
                             "le portique etant symetrique, le vent de droite donne les memes efforts en miroir. " +
                             "Le vent sur pignon est repris par les potelets, la poutre au vent et les palees de long-pan (voir structure secondaire).");
            result.Notes.Add("Coefficients de pression c_pe saisis ou par defaut (D = +0,7, E = -0,3, toiture = -0,6) : " +
                             "a confirmer selon l'EN 1991-1-4 tableaux 7.1 et 7.4a pour la geometrie reelle.");
            result.Notes.Add("Les jarrets ne sont pas pris en compte dans la raideur ni dans la resistance : " +
                             "la traverse est verifiee avec le moment d'angle complet (prudent).");
            result.Notes.Add("Pannes isostatiques sur une travee, flexion autour de l'axe fort ; la composante " +
                             "parallele au versant est supposee reprise par des liernes.");
            return result;
        }

        /// <summary>
        /// Recherche la combinaison poteau / traverse / panne la plus legere qui satisfait
        /// toutes les verifications. Poteaux IPE et HEA, traverses et pannes IPE.
        /// </summary>
        public static HangarDesignResult Optimize(HangarSettings settings, Ec3Parameters p = null)
        {
            var candidatesColumn = SectionCatalog.OfFamily(SectionFamily.IPE)
                .Concat(SectionCatalog.OfFamily(SectionFamily.HEA)).OrderBy(x => x.MassKgPerM).ToList();
            var candidatesRafter = SectionCatalog.OfFamily(SectionFamily.IPE).OrderBy(x => x.MassKgPerM).ToList();

            HangarDesignResult best = null;
            foreach (SteelSection r in candidatesRafter)
            {
                foreach (SteelSection c in candidatesColumn)
                {
                    double frameMass = 2 * settings.EavesHeightMm * c.MassKgPerM + 2 * settings.RafterLengthMm * r.MassKgPerM;
                    if (best != null && frameMass >= FrameMass(best)) continue;
                    var trial = settings.Clone();
                    trial.ColumnSection = c.Name;
                    trial.RafterSection = r.Name;
                    HangarDesignResult res = Design(trial, p);
                    if (FrameValid(res))
                    {
                        best = res;
                        break; // colonnes triees par masse : la premiere valable est la plus legere pour cette traverse
                    }
                }
            }
            var final = (best?.Settings ?? settings).Clone();
            HangarDesignResult purlinTrial = null;
            foreach (SteelSection pu in SectionCatalog.OfFamily(SectionFamily.IPE).OrderBy(x => x.MassKgPerM))
            {
                final.PurlinSection = pu.Name;
                purlinTrial = Design(final, p);
                if (purlinTrial.Purlins.IsValid) break;
            }
            HangarSecondaryDesign.Optimize(final, HangarLayout.Build(final), p, purlinTrial?.RafterMaxMomentKNm ?? 0);
            return Design(final, p);
        }

        private static double FrameMass(HangarDesignResult r)
        {
            var s = r.Settings;
            return 2 * s.EavesHeightMm * r.Columns.MassKgPerM + 2 * s.RafterLengthMm * r.Rafters.MassKgPerM;
        }

        private static bool FrameValid(HangarDesignResult r)
        {
            return r.Columns.IsValid && r.Rafters.IsValid && r.FrameChecks.All(c => c.Status != CheckStatus.Fail);
        }

        // ------------------------------------------------------------------ modele

        private sealed class Frame
        {
            public FrameModel2D Model;
            public FrameNode BaseL, EavesL, Apex, EavesR, BaseR;
            public FrameMember ColumnL, RafterL, RafterR, ColumnR;
        }

        private static Frame BuildFrame(HangarSettings s, SteelSection column, SteelSection rafter)
        {
            var model = new FrameModel2D();
            var f = new Frame { Model = model };
            f.BaseL = model.AddNode("Pied gauche", 0, 0, s.BaseKind);
            f.EavesL = model.AddNode("Angle gauche", 0, s.EavesHeightMm);
            f.Apex = model.AddNode("Faitage", s.SpanMm / 2, s.RidgeHeightMm);
            f.EavesR = model.AddNode("Angle droit", s.SpanMm, s.EavesHeightMm);
            f.BaseR = model.AddNode("Pied droit", s.SpanMm, 0, s.BaseKind);
            // Orientation choisie pour que M > 0 signifie toujours « semelle exterieure
            // (poteaux) ou superieure (traverses) comprimee ».
            f.ColumnL = model.AddMember("Poteau gauche", f.BaseL, f.EavesL, column.AreaMm2, column.IyMm4);
            f.RafterL = model.AddMember("Traverse gauche", f.EavesL, f.Apex, rafter.AreaMm2, rafter.IyMm4);
            f.RafterR = model.AddMember("Traverse droite", f.Apex, f.EavesR, rafter.AreaMm2, rafter.IyMm4);
            f.ColumnR = model.AddMember("Poteau droit", f.EavesR, f.BaseR, column.AreaMm2, column.IyMm4);
            return f;
        }

        private sealed class LoadCases
        {
            public FrameLoadCase G, S, SLeft, SRight, W1, W2;
        }

        private static LoadCases BuildLoadCases(HangarSettings s, Frame f, SteelSection column, SteelSection rafter)
        {
            double b = s.BaySpacingMm / 1000.0;               // kN/m2 x m = kN/m = N/mm
            double cos = Math.Cos(s.PitchRad), sin = Math.Sin(s.PitchRad);
            const double g = 9.81e-3;                         // kg/m -> N/mm

            var lc = new LoadCases();
            lc.G = new FrameLoadCase { Name = "G" };
            double roof = s.RoofDeadLoadKNm2 * b;
            lc.G.AddMemberLoad(f.RafterL, 0, -(roof + rafter.MassKgPerM * g));
            lc.G.AddMemberLoad(f.RafterR, 0, -(roof + rafter.MassKgPerM * g));
            lc.G.AddMemberLoad(f.ColumnL, 0, -column.MassKgPerM * g);
            lc.G.AddMemberLoad(f.ColumnR, 0, -column.MassKgPerM * g);

            // Neige : mu1 = 0,8 jusqu'a 30 degres (EN 1991-1-3 tableau 5.2), par m2 en projection
            // horizontale, donc multipliee par cos alpha par metre de traverse.
            double mu1 = 0.8;
            double snow = mu1 * s.SnowGroundKNm2 * b * cos;
            lc.S = new FrameLoadCase { Name = "S" }.AddMemberLoad(f.RafterL, 0, -snow).AddMemberLoad(f.RafterR, 0, -snow);
            lc.SLeft = new FrameLoadCase { Name = "S desequilibree (gauche)" }
                .AddMemberLoad(f.RafterL, 0, -snow).AddMemberLoad(f.RafterR, 0, -0.5 * snow);
            lc.SRight = new FrameLoadCase { Name = "S desequilibree (droite)" }
                .AddMemberLoad(f.RafterL, 0, -0.5 * snow).AddMemberLoad(f.RafterR, 0, -snow);

            lc.W1 = Wind(s, f, s.CpiPositive, "W (c_pi = " + s.CpiPositive.ToString("+0.0;-0.0") + ")", b, sin, cos);
            lc.W2 = Wind(s, f, s.CpiNegative, "W (c_pi = " + s.CpiNegative.ToString("+0.0;-0.0") + ")", b, sin, cos);
            return lc;
        }

        /// <summary>
        /// Vent transversal de gauche a droite. Pression nette p = (c_pe - c_pi) q_p, positive
        /// quand elle pousse la paroi vers l'interieur du batiment.
        /// </summary>
        private static FrameLoadCase Wind(HangarSettings s, Frame f, double cpi, string name, double b, double sin, double cos)
        {
            double qp = s.WindPeakPressureKNm2 * b;
            double pD = (s.CpeWindwardWall - cpi) * qp;
            double pE = (s.CpeLeewardWall - cpi) * qp;
            double pRoof = (s.CpeRoof - cpi) * qp;
            var w = new FrameLoadCase { Name = name };
            w.AddMemberLoad(f.ColumnL, pD, 0);                  // vers l'interieur = +x
            w.AddMemberLoad(f.ColumnR, -pE, 0);                 // vers l'interieur = -x
            w.AddMemberLoad(f.RafterL, pRoof * sin, -pRoof * cos);
            w.AddMemberLoad(f.RafterR, -pRoof * sin, -pRoof * cos);
            return w;
        }

        // --------------------------------------------------------------- portique

        private static void DesignFrame(HangarSettings s, StructuralSteel steel, SteelSection column,
                                        SteelSection rafter, Frame f, LoadCases lc, HangarLayout layout,
                                        Ec3Parameters p, HangarDesignResult result)
        {
            var combos = new List<(string name, List<(FrameLoadCase, double)> parts)>
            {
                ("ELU 1 : 1,35 G + 1,5 S", new List<(FrameLoadCase, double)> { (lc.G, GammaG), (lc.S, GammaQ) }),
                ("ELU 2 : 1,35 G + 1,5 S desequilibree", new List<(FrameLoadCase, double)> { (lc.G, GammaG), (lc.SLeft, GammaQ) }),
                ("ELU 3 : 1,35 G + 1,5 S + 0,9 W", new List<(FrameLoadCase, double)> { (lc.G, GammaG), (lc.S, GammaQ), (lc.W2, GammaQ * Psi0Wind) }),
                ("ELU 4 : 1,35 G + 1,5 W + 0,75 S", new List<(FrameLoadCase, double)> { (lc.G, GammaG), (lc.W2, GammaQ), (lc.S, GammaQ * Psi0Snow) }),
                ("ELU 5 : G + 1,5 W (soulevement)", new List<(FrameLoadCase, double)> { (lc.G, 1.0), (lc.W1, GammaQ) })
            };

            // Defaut d'aplomb, EN 1993-1-1 5.3.2(3) : phi = phi_0 alpha_h alpha_m.
            double alphaH = Math.Min(Math.Max(2.0 / Math.Sqrt(s.EavesHeightMm / 1000.0), 2.0 / 3.0), 1.0);
            double alphaM = Math.Sqrt(0.5 * (1.0 + 1.0 / 2.0));
            double phi = 1.0 / 200.0 * alphaH * alphaM;

            double minAlpha = double.PositiveInfinity;
            var columnEnvelope = new List<(SectionForces sf, string combo)>();
            var rafterEnvelope = new List<(SectionForces sf, string combo)>();

            foreach (var (name, parts) in combos)
            {
                FrameLoadCase loads = FrameLoadCase.Combine(name, parts);
                FrameResult first = f.Model.Solve(loads);
                double v = first.Reaction(f.BaseL).ry + first.Reaction(f.BaseR).ry;

                // Forces horizontales equivalentes, dans le sens du vent (5.3.2(7)).
                double hImp = phi * Math.Abs(v);
                loads.AddNodeLoad(f.EavesL, hImp / 2, 0).AddNodeLoad(f.EavesR, hImp / 2, 0);
                FrameResult r = f.Model.Solve(loads);

                // Horne : alpha_cr = (H / V) (h / delta), sous une force horizontale fictive.
                var unit = new FrameLoadCase { Name = "H" }.AddNodeLoad(f.EavesL, 500, 0).AddNodeLoad(f.EavesR, 500, 0);
                FrameResult rh = f.Model.Solve(unit);
                double delta = (rh.Displacement(f.EavesL).ux + rh.Displacement(f.EavesR).ux) / 2.0;
                double alphaCr = Math.Abs(v) > 0 ? (1000.0 / Math.Abs(v)) * (s.EavesHeightMm / delta) : double.PositiveInfinity;
                minAlpha = Math.Min(minAlpha, alphaCr);
                double amplification = alphaCr >= 10 ? 1.0 : alphaCr >= 3 ? 1.0 / (1.0 - 1.0 / alphaCr) : double.NaN;
                if (double.IsNaN(amplification)) amplification = 1.0;

                foreach (SectionForces sf in r.Along(f.ColumnL).Concat(r.Along(f.ColumnR)))
                    columnEnvelope.Add((Scale(sf, amplification), name));
                foreach (SectionForces sf in r.Along(f.RafterL).Concat(r.Along(f.RafterR)))
                    rafterEnvelope.Add((Scale(sf, amplification), name));

                AddReactions(result, r, f, name, true);
                AddEavesActions(result, r, f, name, amplification);
                var apexL = r.At(f.RafterL, f.RafterL.Length);
                var apexR = r.At(f.RafterR, 0);
                result.ApexActions.Add(new ApexJointAction
                {
                    Combination = name, MomentKNm = apexL.M * amplification / 1e6, AxialKN = -apexL.N * amplification / 1e3,
                    ShearKN = Math.Max(Math.Abs(apexL.V), Math.Abs(apexR.V)) * amplification / 1e3
                });
            }
            foreach (FrameLoadCase c in new[] { lc.G, lc.S, lc.W1, lc.W2 })
            {
                AddReactions(result, f.Model.Solve(c), f, c.Name, false);
            }

            result.AlphaCr = minAlpha;
            result.RafterMaxMomentKNm = rafterEnvelope.Count == 0 ? 0 : rafterEnvelope.Max(e => Math.Abs(e.sf.M)) / 1e6;
            var stability = new CheckResult
            {
                Code = MemberStability.Code,
                Clause = "5.2.1(4)B et 5.2.2(5)B",
                Equation = "alpha_cr = (H_Ed / V_Ed) (h / delta_H,Ed) >= 10, ou >= 3 avec amplification 1 / (1 - 1/alpha_cr)",
                Description = "Sensibilite du portique aux effets du second ordre",
                Comment = string.Format(
                    "alpha_cr min = {0:F1}. Defaut d'aplomb phi = {1:F5} (alpha_h = {2:F3}, alpha_m = {3:F3}). {4}",
                    minAlpha, phi, alphaH, alphaM,
                    minAlpha >= 10 ? "Analyse au premier ordre suffisante."
                    : minAlpha >= 3 ? "Efforts amplifies par 1 / (1 - 1/alpha_cr) (prudent : applique a tous les efforts)."
                    : "Portique trop souple : une analyse au second ordre est necessaire, ou des profiles plus raides.")
            };
            stability.Demand = Quantity.Ratio(minAlpha);
            stability.Resistance = Quantity.Ratio(minAlpha >= 10 ? 10 : 3);
            stability.Utilization = minAlpha > 0 ? Math.Min(3.0 / minAlpha, 99) : 99;
            stability.Status = minAlpha >= 10 ? CheckStatus.Pass : minAlpha >= 3 ? CheckStatus.Warning : CheckStatus.Fail;
            if (s.RoofPitchDeg > 26)
            {
                stability.Status = CheckStatus.Warning;
                stability.Comment += " Pente > 26 degres : la methode de Horne sort de son domaine de validite (5.2.1(4)B note 2).";
            }
            result.FrameChecks.Add(stability);

            // Longueurs de maintien.
            double purlinSpacing = layout.PurlinSpacingMm;
            double flyBrace = s.FlyBraceSpacingMm > 0 ? s.FlyBraceSpacingMm : 2 * purlinSpacing;
            double railSpacing = s.EavesHeightMm / Math.Ceiling(s.EavesHeightMm / s.SideRailSpacingMaxMm);
            double columnInner = s.ColumnInnerFlangeRestraintMm > 0 ? s.ColumnInnerFlangeRestraintMm : s.EavesHeightMm;

            CheckMember(result.Columns, column, steel, p, columnEnvelope,
                lengthY: s.EavesHeightMm, lengthZ: columnInner,
                ltbPositive: railSpacing, ltbNegative: columnInner);
            result.Columns.Checks.Insert(0, Assumption(string.Format(
                "Poteaux : L_cr,y = {0:F0} mm (hauteur du poteau), L_cr,z = {1:F0} mm. Semelle exterieure tenue par " +
                "les lisses tous les {2:F0} mm ; semelle interieure tenue tous les {1:F0} mm.", s.EavesHeightMm, columnInner, railSpacing)));

            CheckMember(result.Rafters, rafter, steel, p, rafterEnvelope,
                lengthY: s.RafterLengthMm, lengthZ: purlinSpacing,
                ltbPositive: purlinSpacing, ltbNegative: flyBrace);
            result.Rafters.Checks.Insert(0, Assumption(string.Format(
                "Traverses : L_cr,y = {0:F0} mm (longueur de traverse), semelle superieure tenue par les pannes tous les " +
                "{1:F0} mm, semelle inferieure tenue par des bracons tous les {2:F0} mm (a realiser).",
                s.RafterLengthMm, purlinSpacing, flyBrace)));

            // ELS : fleche au faitage sous G + S et deplacement en tete sous W, caracteristiques.
            FrameResult gs = f.Model.Solve(FrameLoadCase.Combine("ELS G + S", new[] { (lc.G, 1.0), (lc.S, 1.0) }));
            double apexDeflection = Math.Abs(gs.Displacement(f.Apex).uy);
            result.FrameChecks.Add(new CheckResult
            {
                Code = "EN 1990 A1.4 / EN 1993-1-1 7.2",
                Clause = "7.2.1",
                Equation = "delta_faitage (G + S) <= L / " + s.RafterDeflectionLimit.ToString("F0"),
                Description = "Fleche verticale au faitage",
                GoverningCombination = "ELS caracteristique G + S"
            }.Verify(Quantity.Length(apexDeflection), Quantity.Length(s.SpanMm / s.RafterDeflectionLimit)));

            double sway = 0;
            foreach (FrameLoadCase w in new[] { lc.W1, lc.W2 })
            {
                FrameResult rw = f.Model.Solve(w);
                sway = Math.Max(sway, Math.Max(Math.Abs(rw.Displacement(f.EavesL).ux), Math.Abs(rw.Displacement(f.EavesR).ux)));
            }
            result.FrameChecks.Add(new CheckResult
            {
                Code = "EN 1990 A1.4 / EN 1993-1-1 7.2",
                Clause = "7.2.2",
                Equation = "delta_tete (W) <= h / " + s.SwayLimit.ToString("F0"),
                Description = "Deplacement horizontal en tete de poteau",
                GoverningCombination = "ELS caracteristique W"
            }.Verify(Quantity.Length(sway), Quantity.Length(s.EavesHeightMm / s.SwayLimit)));
        }

        /// <summary>
        /// Pied de poteau sous les reactions ELU des deux pieds : articule (tiges entre les
        /// semelles) ou encastre (tiges a l'exterieur), proportions et diametres choisis par
        /// ColumnBaseDesign.Size.
        /// </summary>
        private static void DesignColumnBase(HangarSettings s, SteelSection column, Ec3Parameters p, HangarDesignResult result)
        {
            var actions = result.BaseReactions.Where(b => b.IsDesign).Select(b => new ColumnBaseAction
            {
                Combination = b.Case + " (" + b.Base.ToLowerInvariant() + ")",
                CompressionKN = b.VerticalKN,
                ShearKN = b.HorizontalKN,
                MomentKNm = b.MomentKNm
            }).ToList();
            var layout = s.BaseKind == SupportKind.Fixed ? AnchorLayout.OutsideFlanges : AnchorLayout.InsideFlanges;
            result.ColumnBase = ColumnBaseDesign.Size(column, s.Grade, layout, s.AnchorGrade, s.FoundationConcreteFckMPa, actions, p);
        }

        /// <summary>
        /// Efforts aux deux angles : moment de la traverse au noeud (prudent : le moment au nu du
        /// poteau est un peu plus faible), positif quand il tend le haut de la traverse.
        /// </summary>
        private static void AddEavesActions(HangarDesignResult result, FrameResult r, Frame f, string name, double k)
        {
            var left = r.At(f.RafterL, 0);
            var right = r.At(f.RafterR, f.RafterR.Length);
            var colL = r.At(f.ColumnL, f.ColumnL.Length);
            var colR = r.At(f.ColumnR, 0);
            result.EavesActions.Add(new EavesJointAction
            {
                Combination = name + " (angle gauche)", MomentKNm = -left.M * k / 1e6, AxialKN = -left.N * k / 1e3,
                ShearKN = Math.Abs(left.V) * k / 1e3, ColumnAxialKN = -colL.N * k / 1e3
            });
            result.EavesActions.Add(new EavesJointAction
            {
                Combination = name + " (angle droit)", MomentKNm = -right.M * k / 1e6, AxialKN = -right.N * k / 1e3,
                ShearKN = Math.Abs(right.V) * k / 1e3, ColumnAxialKN = -colR.N * k / 1e3
            });
        }

        /// <summary>Jarret boulonne a l'angle, dimensionne par EavesJointDesign.Size.</summary>
        private static void DesignEavesJoint(HangarSettings s, SteelSection column, SteelSection rafter, Ec3Parameters p, HangarDesignResult result)
        {
            result.EavesJoint = EavesJointDesign.Size(column, rafter, s.Grade, s.RoofPitchDeg, s.EffectiveHaunchDepthMm,
                                                      s.HaunchLengthRatio * s.SpanMm, s.JointBoltGrade, result.EavesActions, p);
        }

        private static SectionForces Scale(SectionForces sf, double k)
        {
            return new SectionForces { X = sf.X, N = sf.N * k, V = sf.V * k, M = sf.M * k };
        }

        private static void AddReactions(HangarDesignResult result, FrameResult r, Frame f, string name, bool design)
        {
            var left = r.Reaction(f.BaseL);
            var right = r.Reaction(f.BaseR);
            result.BaseReactions.Add(new BaseReaction
            {
                Case = name, Base = "Gauche", IsDesign = design,
                HorizontalKN = left.rx / 1e3, VerticalKN = left.ry / 1e3, MomentKNm = -left.mz / 1e6
            });
            result.BaseReactions.Add(new BaseReaction
            {
                Case = name, Base = "Droite", IsDesign = design,
                HorizontalKN = -right.rx / 1e3, VerticalKN = right.ry / 1e3, MomentKNm = right.mz / 1e6
            });
        }

        /// <summary>
        /// Verifie une barre sous l'enveloppe des efforts : resistance de section en chaque
        /// station, puis stabilite pour le moment positif et le moment negatif les plus forts
        /// (la semelle comprimee, donc la longueur de maintien, change avec le signe).
        /// </summary>
        private static void CheckMember(MemberDesign design, SteelSection section, StructuralSteel steel,
                                        Ec3Parameters p, List<(SectionForces sf, string combo)> envelope,
                                        double lengthY, double lengthZ, double ltbPositive, double ltbNegative)
        {
            var worst = new Dictionary<string, CheckResult>();
            double fy = steel.YieldStrength(section.FlangeThicknessMm);
            foreach (var (sf, combo) in envelope)
            {
                var forces = new SteelForces { AxialN = -sf.N, MomentYNmm = sf.M, ShearZN = sf.V, Combination = combo };
                List<CheckResult> checks = CrossSectionResistance.Check(section, steel, forces, p, out _);
                Keep(worst, checks);
            }

            // Stabilite : pour chaque combinaison, le moment extreme de chaque signe et la
            // compression maximale de la barre dans cette combinaison.
            foreach (var group in envelope.GroupBy(e => e.combo))
            {
                double nMax = group.Max(e => -e.sf.N);
                foreach (bool positive in new[] { true, false })
                {
                    double m = positive ? group.Max(e => e.sf.M) : -group.Min(e => e.sf.M);
                    if (m <= 0) continue;
                    var forces = new SteelForces { AxialN = Math.Max(nMax, 0), MomentYNmm = m, Combination = group.Key };
                    var input = new StabilityInput
                    {
                        BucklingLengthYMm = lengthY,
                        BucklingLengthZMm = lengthZ,
                        LateralRestraintSpacingMm = positive ? ltbPositive : ltbNegative
                    };
                    // Classe de la section critique, sous l'effort normal et le moment de cette verification.
                    SectionClass cls = SectionClassification.Classify(section, fy, forces.AxialN, m).Section;
                    List<CheckResult> checks = MemberStability.Check(section, steel, forces, input, cls, p);
                    foreach (CheckResult c in checks)
                    {
                        c.Description += positive ? " (semelle exterieure / superieure comprimee)"
                                                  : " (semelle interieure / inferieure comprimee)";
                    }
                    Keep(worst, checks);
                }
            }
            design.Checks.AddRange(worst.Values);
        }

        private static void Keep(Dictionary<string, CheckResult> worst, IEnumerable<CheckResult> checks)
        {
            foreach (CheckResult c in checks)
            {
                string key = c.Clause + "|" + c.Description;
                if (!worst.TryGetValue(key, out CheckResult current) || Rank(c) > Rank(current)) worst[key] = c;
            }
        }

        private static double Rank(CheckResult c)
        {
            if (c.Clause.StartsWith("5.5.2")) return c.Demand.Value;   // classe la plus defavorable
            return double.IsNaN(c.Utilization) ? 0 : c.Utilization;
        }

        private static CheckResult Assumption(string text)
        {
            return new CheckResult
            {
                Code = MemberStability.Code,
                Clause = "6.3",
                Description = "Hypotheses de maintien",
                Comment = text,
                Status = CheckStatus.NotApplicable
            };
        }

        // ----------------------------------------------------------- echantignolles

        /// <summary>
        /// Reaction de deux pannes isostatiques sur une traverse intermediaire : q L pour chaque
        /// composante. Perpendiculaire au versant comme pour les pannes ; parallele au versant,
        /// G sin a et 0,8 s_k cos a sin a (le vent est perpendiculaire au versant).
        /// </summary>
        private static void DesignPurlinCleat(HangarSettings s, SteelSection purlin, SteelSection rafter, HangarLayout layout,
                                              Ec3Parameters p, HangarDesignResult result)
        {
            double l = s.BaySpacingMm / 1000.0;
            double e = layout.PurlinSpacingMm / 1000.0;
            double cos = Math.Cos(s.PitchRad), sin = Math.Sin(s.PitchRad);
            const double g = 9.81e-3;
            double gv = s.RoofDeadLoadKNm2 * e + purlin.MassKgPerM * g;
            double gn = gv * cos, gs = gv * sin;
            double sn = 0.8 * s.SnowGroundKNm2 * e * cos * cos, ss = 0.8 * s.SnowGroundKNm2 * e * cos * sin;
            double wn = (s.CpeRoof - s.CpiPositive) * s.WindPeakPressureKNm2 * e;
            result.PurlinCleatActions.Add(new PurlinCleatAction
            {
                Combination = "ELU : 1,35 G + 1,5 S", NormalKN = (GammaG * gn + GammaQ * sn) * l, SlopeKN = (GammaG * gs + GammaQ * ss) * l
            });
            result.PurlinCleatActions.Add(new PurlinCleatAction
            {
                Combination = "ELU : G + 1,5 W (soulevement)", NormalKN = (gn + GammaQ * wn) * l, SlopeKN = gs * l
            });
            result.PurlinCleat = PurlinCleatDesign.Size(purlin, rafter, s.Grade, s.RoofPitchDeg, s.JointBoltGrade, result.PurlinCleatActions, p);
        }

        // ----------------------------------------------------------------- pannes

        private static void DesignPurlins(HangarSettings s, StructuralSteel steel, SteelSection purlin,
                                          HangarLayout layout, Ec3Parameters p, HangarDesignResult result)
        {
            double l = s.BaySpacingMm;
            double e = layout.PurlinSpacingMm / 1000.0;
            double cos = Math.Cos(s.PitchRad);
            const double g = 9.81e-3;
            // Charges normales au versant (N/mm).
            double gk = (s.RoofDeadLoadKNm2 * e + purlin.MassKgPerM * g) * cos;
            double sk = 0.8 * s.SnowGroundKNm2 * e * cos * cos;
            double wk = (s.CpeRoof - s.CpiPositive) * s.WindPeakPressureKNm2 * e;  // negatif = soulevement

            var down = new { name = "ELU : 1,35 G + 1,5 S", q = GammaG * gk + GammaQ * sk };
            var up = new { name = "ELU : G + 1,5 W (soulevement)", q = gk + GammaQ * wk };

            var md = result.Purlins;
            foreach (var c in new[] { down, up })
            {
                if (c.q == 0) continue;
                bool uplift = c.q < 0;
                double q = Math.Abs(c.q);
                var forces = new SteelForces { MomentYNmm = q * l * l / 8, ShearZN = q * l / 2, Combination = c.name };
                List<CheckResult> section = CrossSectionResistance.Check(purlin, steel, forces, p, out ClassificationResult cls);
                foreach (CheckResult r in section) r.Description += uplift ? " (soulevement)" : " (gravite)";
                md.Checks.AddRange(section);

                if (uplift)
                {
                    // Semelle inferieure comprimee, non tenue par la couverture : deversement sur la travee,
                    // C1 = 1,132 pour une charge uniforme sur une poutre isostatique.
                    var input = new StabilityInput
                    {
                        BucklingLengthYMm = l, BucklingLengthZMm = l, LateralRestraintSpacingMm = l, C1 = 1.132
                    };
                    foreach (CheckResult r in MemberStability.Check(purlin, steel, forces, input, cls.Section, p))
                    {
                        r.Description += " (soulevement, semelle inferieure libre)";
                        md.Checks.Add(r);
                    }
                }
            }
            md.Checks.Insert(0, Assumption(string.Format(
                "Pannes isostatiques de {0:F0} mm, entraxe {1:F0} mm. Sous gravite la semelle superieure est tenue par " +
                "la couverture (pas de deversement) ; en soulevement, la semelle inferieure est libre sur la travee.",
                l, layout.PurlinSpacingMm)));

            double qs = gk + sk;
            double deflection = 5 * qs * Math.Pow(l, 4) / (384 * StructuralSteel.ElasticModulusMPa * purlin.IyMm4);
            md.Checks.Add(new CheckResult
            {
                Code = "EN 1993-1-1 7.2",
                Clause = "7.2.1",
                Equation = "5 q L^4 / (384 E I) <= L / " + s.PurlinDeflectionLimit.ToString("F0"),
                Description = "Fleche des pannes",
                GoverningCombination = "ELS caracteristique G + S"
            }.Verify(Quantity.Length(deflection), Quantity.Length(l / s.PurlinDeflectionLimit)));
        }
    }
}
