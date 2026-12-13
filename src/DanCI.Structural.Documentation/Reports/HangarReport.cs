using System.Globalization;
using System.Linq;
using System.Text;
using DanCI.Structural.Core.Results;
using DanCI.Structural.Engine.Steel;

namespace DanCI.Structural.Documentation.Reports
{
    /// <summary>
    /// Note de calcul d'un hangar a portiques : hypotheses, charges, combinaisons, stabilite
    /// du portique, verifications des barres avec leur article, reactions d'appui pour les
    /// fondations, et liste des barres a modeliser.
    /// </summary>
    public static class HangarReport
    {
        public static string Build(ReportHeader header, HangarDesignResult r)
        {
            CultureInfo fr = CultureInfo.GetCultureInfo("fr-FR");
            HangarSettings s = r.Settings;
            var sb = new StringBuilder();
            sb.Append(CalculationReport.Preamble(header));

            sb.AppendLine("HANGAR A PORTIQUES - DanCI Steel Hangar");
            sb.AppendLine(new string('-', 78));
            sb.AppendLine("1. GEOMETRIE");
            sb.AppendLine(string.Format(fr, "  Portee entre axes          : {0:N2} m", s.SpanMm / 1000));
            sb.AppendLine(string.Format(fr, "  Longueur                   : {0:N2} m ({1} travees de {2:N2} m, {3} portiques)",
                s.LengthMm / 1000, s.BayCount, s.BaySpacingMm / 1000, s.BayCount + 1));
            sb.AppendLine(string.Format(fr, "  Hauteur des poteaux        : {0:N2} m", s.EavesHeightMm / 1000));
            sb.AppendLine(string.Format(fr, "  Pente / faitage            : {0:N1} degres / {1:N2} m", s.RoofPitchDeg, s.RidgeHeightMm / 1000));
            sb.AppendLine(string.Format(fr, "  Pieds de poteaux           : {0}", s.BaseKind == Engine.Analysis.SupportKind.Fixed ? "encastres" : "articules"));
            sb.AppendLine(string.Format(fr, "  Pannes                     : entraxe {0:N0} mm", r.Layout.PurlinSpacingMm));
            sb.AppendLine();

            sb.AppendLine("2. MATERIAUX ET PROFILES");
            sb.AppendLine("  Acier " + s.Grade + " (EN 10025-2), gamma_M0 = gamma_M1 = 1,00, gamma_M2 = 1,25 (NF EN 1993-1-1/NA)");
            sb.AppendLine("  Poteaux    : " + s.ColumnSection);
            sb.AppendLine("  Traverses  : " + s.RafterSection);
            sb.AppendLine("  Pannes     : " + s.PurlinSection);
            sb.AppendLine("  Sablieres  : " + s.EavesBeamSection + " ; lisses : " + s.SideRailSection +
                          " ; potelets : " + s.GablePostSection);
            sb.AppendLine(string.Format(fr, "  Contreventements : tirants ronds de {0:N0} mm (non dimensionnes par cette version)", s.BracingRodDiameterMm));
            sb.AppendLine(string.Format(fr, "  Masse des portiques et pannes : {0:N0} kg", r.SteelMassKg));
            sb.AppendLine();

            sb.AppendLine("3. CHARGES CARACTERISTIQUES");
            sb.AppendLine(string.Format(fr, "  G  : couverture et pannes {0:N2} kN/m2 + poids propre des profiles", s.RoofDeadLoadKNm2));
            sb.AppendLine(string.Format(fr, "  S  : s_k = {0:N2} kN/m2, mu_1 = 0,8 (EN 1991-1-3 tab. 5.2), cas equilibre et desequilibres (5.3.3)", s.SnowGroundKNm2));
            sb.AppendLine(string.Format(fr, "  W  : q_p = {0:N2} kN/m2 ; c_pe D = {1:+0.0;-0.0}, E = {2:+0.0;-0.0}, toiture = {3:+0.0;-0.0} ; c_pi = {4:+0.0;-0.0} / {5:+0.0;-0.0}",
                s.WindPeakPressureKNm2, s.CpeWindwardWall, s.CpeLeewardWall, s.CpeRoof, s.CpiPositive, s.CpiNegative));
            sb.AppendLine("  Combinaisons ELU : EN 1990 eq. 6.10, psi_0 = 0,5 (neige) et 0,6 (vent).");
            sb.AppendLine();

            sb.AppendLine("4. STABILITE DU PORTIQUE ET ETATS LIMITES DE SERVICE");
            foreach (CheckResult c in r.FrameChecks) sb.Append(CalculationReport.FormatCheck(c));
            sb.AppendLine();

            int section = 5;
            foreach (MemberDesign md in new[] { r.Columns, r.Rafters, r.Purlins }.Concat(r.SecondaryMembers))
            {
                sb.AppendLine(string.Format(fr, "{0}. {1} - {2} (taux maximal {3:N2})", section++,
                    md.Role.ToUpperInvariant(), md.Section, md.MaxUtilization));
                foreach (CheckResult c in md.Checks) sb.Append(CalculationReport.FormatCheck(c));
                sb.AppendLine();
            }

            sb.AppendLine(section++ + ". ACTIONS DES PIEDS DE POTEAUX SUR LES FONDATIONS (portique courant)");
            sb.AppendLine("  H positif vers l'exterieur, V positif vers le bas (negatif = soulevement).");
            sb.AppendLine(string.Format("  {0,-42} {1,-7} {2,9} {3,9} {4,9}", "Cas", "Pied", "H (kN)", "V (kN)", "M (kN.m)"));
            foreach (BaseReaction b in r.BaseReactions)
            {
                sb.AppendLine(string.Format(fr, "  {0,-42} {1,-7} {2,9:N1} {3,9:N1} {4,9:N1}", b.Case, b.Base, b.HorizontalKN, b.VerticalKN, b.MomentKNm));
            }
            sb.AppendLine("  Les cas caracteristiques (G, S, W) servent au dimensionnement des semelles (module Footing) ;");
            sb.AppendLine("  les tiges d'ancrage doivent reprendre le soulevement de la combinaison ELU 5.");
            sb.AppendLine();

            if (r.ColumnBase != null)
            {
                var cb = r.ColumnBase;
                var g = cb.Geometry;
                sb.AppendLine(string.Format(fr, "{0}. PIED DE POTEAU {1} - EN 1993-1-8 (taux maximal {2:N2})", section++,
                    s.BaseKind == Engine.Analysis.SupportKind.Fixed ? "ENCASTRE" : "ARTICULE", cb.MaxUtilization));
                sb.AppendLine("  " + g.Description);
                sb.AppendLine(string.Format(fr, "  Tiges : entraxe {0:N0} mm{1}, scellement {2:N0} mm dans un beton C{3:0}",
                    g.AnchorGaugeMm,
                    g.Layout == Eurocodes.EC3.AnchorLayout.OutsideFlanges
                        ? string.Format(fr, ", a {0:N0} mm de la face des semelles", g.AnchorOffsetMm)
                        : g.RowsPerSide == 2 ? string.Format(fr, " x {0:N0} mm", g.AnchorPitchMm) : " de part et d'autre de l'ame",
                    cb.AnchorEmbedmentMm, g.ConcreteFckMPa));
                sb.AppendLine(string.Format(fr, "  N_j,Rd = {0:N0} kN ; soulevement {1:N1} kN ; F_t,Rd = {2:N1} kN par tige ; n F_vb,Rd = {3:N1} kN",
                    cb.CompressionResistanceKN, cb.UpliftResistanceKN, cb.AnchorTensionResistanceKN, cb.AnchorShearResistanceKN));
                foreach (string note in cb.Notes) sb.AppendLine("  " + note);
                foreach (CheckResult c in cb.Checks) sb.Append(CalculationReport.FormatCheck(c));
                sb.AppendLine();
            }

            if (r.EavesJoint != null)
            {
                var ej = r.EavesJoint;
                var g = ej.Geometry;
                sb.AppendLine(string.Format(fr, "{0}. JARRET BOULONNE A L'ANGLE - EN 1993-1-8 (taux maximal {1:N2})", section++, ej.MaxUtilization));
                sb.AppendLine("  " + g.Description);
                sb.AppendLine(string.Format(fr, "  Entraxe des boulons {0:N0} mm ; rangees a {1} mm du haut de la platine ; cordons semelles a = {2:N0} mm, ame a = {3:N0} mm",
                    g.GaugeMm, string.Join(" / ", g.RowsMm.Select(y => y.ToString("N0", fr))), g.FlangeWeldMm, g.WebWeldMm));
                sb.AppendLine(string.Format(fr, "  M_j,Rd = {0:N1} kN.m (haut tendu) ; {1:N1} kN.m (moment inverse)", ej.MjRdHoggingKNm, ej.MjRdSaggingKNm));
                sb.AppendLine(string.Format("  {0,8} {1,8} {2,10}  {3}", "y (mm)", "h_r (mm)", "F_tr (kN)", "composante determinante"));
                foreach (var row in ej.HoggingRows)
                    sb.AppendLine(string.Format(fr, "  {0,8:N0} {1,8:N0} {2,10:N1}  {3}", row.DepthMm, row.LeverMm, row.ResistanceKN, row.GoverningComponent));
                foreach (string note in ej.Notes) sb.AppendLine("  " + note);
                foreach (CheckResult c in ej.Checks) sb.Append(CalculationReport.FormatCheck(c));
                sb.AppendLine();
            }

            if (r.ApexJoint != null)
            {
                var aj = r.ApexJoint;
                var g = aj.Geometry;
                sb.AppendLine(string.Format(fr, "{0}. FAITAGE BOULONNE - EN 1993-1-8 (taux maximal {1:N2})", section++, aj.MaxUtilization));
                sb.AppendLine("  " + g.Description);
                sb.AppendLine(string.Format(fr, "  Entraxe des boulons {0:N0} mm ; rangees a {1} mm du bas de la platine ; cordons semelles a = {2:N0} mm, ame a = {3:N0} mm",
                    g.GaugeMm, string.Join(" / ", g.RowsMm.Select(y => y.ToString("N0", fr))), g.FlangeWeldMm, g.WebWeldMm));
                sb.AppendLine(string.Format(fr, "  M_j,Rd = {0:N1} kN.m (bas tendu) ; {1:N1} kN.m (moment inverse) ; F_c,Rd = {2:N0} kN",
                    aj.MjRdGravityKNm, aj.MjRdUpliftKNm, aj.CompressionLimitKN));
                sb.AppendLine(string.Format("  {0,8} {1,8} {2,10}  {3}", "y (mm)", "h_r (mm)", "F_tr (kN)", "composante determinante"));
                foreach (var row in aj.GravityRows)
                    sb.AppendLine(string.Format(fr, "  {0,8:N0} {1,8:N0} {2,10:N1}  {3}", row.DepthMm, row.LeverMm, row.ResistanceKN, row.GoverningComponent));
                foreach (string note in aj.Notes) sb.AppendLine("  " + note);
                foreach (CheckResult c in aj.Checks) sb.Append(CalculationReport.FormatCheck(c));
                sb.AppendLine();
            }

            if (r.PurlinCleat != null)
            {
                var pc = r.PurlinCleat;
                var g = pc.Geometry;
                sb.AppendLine(string.Format(fr, "{0}. ECHANTIGNOLLES - EN 1993-1-8 (taux maximal {1:N2})", section++, pc.MaxUtilization));
                sb.AppendLine("  " + g.Description);
                sb.AppendLine(string.Format(fr, "  Boulons a {0} mm au-dessus de la traverse, a +/- {1:N0} mm du milieu du plat ; panne {2}",
                    string.Join(" / ", g.BoltHeightsMm.Select(z => z.ToString("N0", fr))), g.BoltOffsetMm, g.Purlin.Name));
                foreach (var a in r.PurlinCleatActions)
                    sb.AppendLine(string.Format(fr, "  {0} : perpendiculaire au versant {1:N2} kN, parallele {2:N2} kN", a.Combination, a.NormalKN, a.SlopeKN));
                foreach (string note in pc.Notes) sb.AppendLine("  " + note);
                foreach (CheckResult c in pc.Checks) sb.Append(CalculationReport.FormatCheck(c));
                sb.AppendLine();
            }

            sb.AppendLine(section++ + ". BARRES A MODELISER");
            foreach (var g in r.Layout.Members.GroupBy(m => new { m.Role, m.Section }))
            {
                sb.AppendLine(string.Format(fr, "  {0,-14} {1,-10} : {2,3} barre(s), {3:N1} m", RoleName(g.Key.Role), g.Key.Section, g.Count(), g.Sum(m => m.LengthMm) / 1000));
            }
            sb.AppendLine(string.Format(fr, "  Semelles isolees : {0}", r.Layout.Footings.Count));
            sb.AppendLine();

            sb.AppendLine(section + ". HYPOTHESES ET LIMITES");
            foreach (string note in r.Notes) sb.AppendLine("  - " + note);
            sb.AppendLine("  - Assemblages calcules ci-dessus : pied de poteau, jarret, faitage, echantignolles. Tetes et pieds de potelets, attaches des lisses et des contreventements : a verifier.");
            sb.AppendLine("  - Jarret : moment au noeud du portique (prudent) ; la resistance de la traverse a jarret le long du jarret n'est pas verifiee.");
            sb.AppendLine("  - Beton de fondation : cone d'arrachement des tiges (EN 1992-4) et ferraillage de la semelle a verifier.");
            sb.AppendLine();
            sb.AppendLine("Conclusion : " + (r.IsValid
                ? "toutes les verifications sont satisfaites."
                : "CERTAINES VERIFICATIONS NE SONT PAS SATISFAITES : voir les lignes NON CONFORME."));
            sb.AppendLine("Ce document est un avant-projet : il doit etre verifie et valide par l'ingenieur responsable du projet.");
            return sb.ToString();
        }

        public static string RoleName(HangarMemberRole role)
        {
            switch (role)
            {
                case HangarMemberRole.Column: return "Poteau";
                case HangarMemberRole.Rafter: return "Traverse";
                case HangarMemberRole.Purlin: return "Panne";
                case HangarMemberRole.EavesBeam: return "Sabliere";
                case HangarMemberRole.SideRail: return "Lisse";
                case HangarMemberRole.GablePost: return "Potelet";
                case HangarMemberRole.RoofBracing: return "Poutre au vent";
                default: return "Palee";
            }
        }
    }
}
