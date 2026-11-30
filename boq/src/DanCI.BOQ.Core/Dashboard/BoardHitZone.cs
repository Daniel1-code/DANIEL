namespace DanCI.BOQ.Core.Dashboard
{
    /// <summary>
    /// Zone cliquable de la planche « Dynamique du devis » (coordonnees de la planche 1600 × 1000).
    /// Action : « lot:CODE », « article:CODE », « qty:TYPE », ou une cible de navigation
    /// (« prix », « audit », « boq », « devis »...).
    /// </summary>
    public sealed class BoardHitZone
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; set; }
        public double H { get; set; }
        public string Action { get; set; }
        public string Tooltip { get; set; }
        /// <summary>Vrai : clic droit / bouton ⊙ = voir les elements dans Revit.</summary>
        public bool CanSelect { get; set; }
    }
}
