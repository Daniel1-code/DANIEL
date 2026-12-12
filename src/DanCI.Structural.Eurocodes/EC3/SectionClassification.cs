using System;
using DanCI.Structural.Core.Steel;

namespace DanCI.Structural.Eurocodes.EC3
{
    /// <summary>Classe de section, EN 1993-1-1 5.5.2.</summary>
    public enum SectionClass
    {
        Class1 = 1,
        Class2 = 2,
        Class3 = 3,
        Class4 = 4
    }

    /// <summary>Resultat du classement, paroi par paroi.</summary>
    public sealed class ClassificationResult
    {
        public SectionClass Web { get; set; }
        public SectionClass Flange { get; set; }

        /// <summary>Classe de la section : la plus defavorable de ses parois, 5.5.2(6).</summary>
        public SectionClass Section => (SectionClass)Math.Max((int)Web, (int)Flange);

        public double WebSlenderness { get; set; }
        public double FlangeSlenderness { get; set; }
        public double Epsilon { get; set; }

        /// <summary>Part comprimee de l'ame en plasticite, alpha.</summary>
        public double Alpha { get; set; }

        /// <summary>Rapport des contraintes elastiques aux bords de l'ame, psi.</summary>
        public double Psi { get; set; }

        public string Justification { get; set; }
    }

    /// <summary>
    /// Classement des sections en I lamines sous effort normal et flexion autour de l'axe
    /// fort, EN 1993-1-1 tableau 5.2 (feuilles 1 et 2).
    /// </summary>
    public static class SectionClassification
    {
        /// <param name="axialN">Effort normal (N), positif en compression.</param>
        public static ClassificationResult Classify(SteelSection section, double fyMPa,
                                                    double axialN, double momentYNmm)
        {
            double eps = StructuralSteel.Epsilon(fyMPa);
            double c = section.WebFlatMm;
            double tw = section.WebThicknessMm;
            double webRatio = c / tw;
            double flangeRatio = section.FlangeOutstandMm / section.FlangeThicknessMm;
            bool bending = Math.Abs(momentYNmm) > 1e-6;
            double compression = Math.Max(axialN, 0.0);

            // Ame, classes 1 et 2 : repartition plastique. alpha = part comprimee de c.
            double alpha;
            if (!bending)
            {
                alpha = compression > 0 ? 1.0 : 0.0;
            }
            else
            {
                alpha = 0.5 + compression / (2.0 * c * tw * fyMPa);
                if (alpha > 1.0) alpha = 1.0;
            }

            // Ame, classe 3 : repartition elastique, psi = sigma_2 / sigma_1.
            double sigmaN = compression / section.AreaMm2;
            double sigmaM = Math.Abs(momentYNmm) / section.IyMm4 * (c / 2.0);
            double sigma1 = sigmaN + sigmaM;
            double sigma2 = sigmaN - sigmaM;
            double psi = sigma1 > 0 ? sigma2 / sigma1 : 1.0;

            SectionClass web;
            if (alpha <= 0.0)
            {
                // Ame entierement tendue : pas de voilement.
                web = SectionClass.Class1;
            }
            else
            {
                double limit1 = alpha > 0.5 ? 396.0 * eps / (13.0 * alpha - 1.0) : 36.0 * eps / alpha;
                double limit2 = alpha > 0.5 ? 456.0 * eps / (13.0 * alpha - 1.0) : 41.5 * eps / alpha;
                double limit3 = psi > -1.0
                    ? 42.0 * eps / (0.67 + 0.33 * psi)
                    : 62.0 * eps * (1.0 - psi) * Math.Sqrt(-psi);

                if (webRatio <= limit1) web = SectionClass.Class1;
                else if (webRatio <= limit2) web = SectionClass.Class2;
                else if (webRatio <= limit3) web = SectionClass.Class3;
                else web = SectionClass.Class4;
            }

            // Semelle en console comprimee (en flexion, une semelle est toujours comprimee).
            SectionClass flange;
            if (!bending && compression <= 0) flange = SectionClass.Class1;
            else if (flangeRatio <= 9.0 * eps) flange = SectionClass.Class1;
            else if (flangeRatio <= 10.0 * eps) flange = SectionClass.Class2;
            else if (flangeRatio <= 14.0 * eps) flange = SectionClass.Class3;
            else flange = SectionClass.Class4;

            var result = new ClassificationResult
            {
                Web = web,
                Flange = flange,
                WebSlenderness = webRatio,
                FlangeSlenderness = flangeRatio,
                Epsilon = eps,
                Alpha = alpha,
                Psi = psi
            };
            result.Justification = string.Format(
                "EN 1993-1-1 tab. 5.2 : epsilon = {0:F3} ; ame c/t = {1:F1} (alpha = {2:F2}, " +
                "psi = {3:F2}) -> classe {4} ; semelle c/t = {5:F1} -> classe {6} ; " +
                "section de classe {7}.",
                eps, webRatio, alpha, psi, (int)web, flangeRatio, (int)flange,
                (int)result.Section);
            return result;
        }
    }
}
