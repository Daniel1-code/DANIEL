using System;
using System.Collections.Generic;
using System.Linq;
using DanCI.BOQ.Core.Model;

namespace DanCI.BOQ.Core.Carbon
{
    /// <summary>
    /// 0.243.0 : energie grise des materiaux (A1-A3) = quantite de chaque ligne du BOQ × MJ par unite de son ouvrage.
    /// Meme regles que le bilan carbone (memes ouvrages, memes natures, codes d'articles prioritaires, hors bilan
    /// identique) : seule la valeur change. Le resultat reutilise <see cref="CarbonResult"/> ; ses champs « Kg »
    /// contiennent alors des MJ. Aucune valeur de depart : tant que la colonne « MJ / unité » est vide, les lignes
    /// sont « sans facteur » et rien n'est compte a zero en silence.
    /// </summary>
    public static class EnergyBalance
    {
        public const decimal MjPerKWh = 3.6m;

        public static CarbonResult Build(BoqResult boq, IReadOnlyList<CarbonFactor> factors, double? floorAreaM2 = null) =>
            CarbonBalance.Build(boq, Project(factors), floorAreaM2);

        /// <summary>Facteurs « energie » : memes ouvrages, valeur = MJ par unite.</summary>
        public static List<CarbonFactor> Project(IReadOnlyList<CarbonFactor> factors) =>
            (factors ?? new CarbonFactor[0]).Select(f => new CarbonFactor
            {
                Key = f.Key, Designation = f.Designation, Natures = f.Natures, Articles = f.Articles, Keyword = f.Keyword, Unit = f.Unit,
                OutOfScope = f.OutOfScope, KgPerUnit = f.MjPerUnit, MjPerUnit = f.MjPerUnit,
                Calculation = f.MjPerUnit.HasValue ? "MJ par unité saisi dans le modèle des facteurs" : string.Empty,
                Source = f.EnergySource, Verified = f.EnergyVerified, EnergySource = f.EnergySource, EnergyVerified = f.EnergyVerified
            }).ToList();

        /// <summary>Nombre d'ouvrages (hors bilan exclus) qui ont une valeur d'energie grise.</summary>
        public static int Filled(IReadOnlyList<CarbonFactor> factors) => (factors ?? new CarbonFactor[0]).Count(f => !f.OutOfScope && f.MjPerUnit.HasValue);

        public static decimal KWh(decimal mj) => mj / MjPerKWh;
        public static decimal MWh(decimal mj) => mj / (MjPerKWh * 1000m);

        /// <summary>kWh par m² de pieces placees, si la surface est connue.</summary>
        public static decimal? KWhPerM2(CarbonResult energy) =>
            energy?.FloorAreaM2 > 0 ? Math.Round(KWh(energy.TotalKg) / (decimal)energy.FloorAreaM2.Value, 1) : (decimal?)null;
    }
}
