using DanCI.Studio.RevitCommon;

namespace DanCI.ChangeTracker.Addin
{
    // Revit cherche la classe de disponibilite d'un bouton dans la DLL de la commande : elle doit etre ICI,
    // pas dans DanCI.Studio.RevitCommon.dll (sinon le bouton reste grise).

    /// <summary>Bouton disponible meme sans projet ouvert (reglages, licence, a propos).</summary>
    public sealed class AlwaysAvailable : AlwaysAvailableBase { }

    /// <summary>Bouton disponible avec un projet ouvert (pas une famille).</summary>
    public sealed class ProjectAvailable : ProjectAvailableBase { }
}
