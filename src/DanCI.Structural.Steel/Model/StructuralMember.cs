using System;
using System.Globalization;
using DanCI.Structural.Steel.Geometry;

namespace DanCI.Structural.Steel.Model
{
    /// <summary>Role structurel d'une barre. Il pilote la categorie Revit et le quantitatif.</summary>
    public enum MemberRole
    {
        Column,
        /// <summary>Arbaletrier de portique a ame pleine.</summary>
        Rafter,
        /// <summary>Membrure superieure de ferme (arbaletrier de ferme).</summary>
        TopChord,
        /// <summary>Membrure inferieure de ferme (entrait).</summary>
        BottomChord,
        /// <summary>Montant de ferme.</summary>
        TrussVertical,
        /// <summary>Diagonale de ferme.</summary>
        TrussDiagonal,
        /// <summary>Panne courante.</summary>
        Purlin,
        /// <summary>Panne sabliere, au droit de l'egout.</summary>
        EavePurlin,
        /// <summary>Panne faitiere.</summary>
        RidgePurlin,
        /// <summary>Lisse de bardage de long pan.</summary>
        SideGirt,
        /// <summary>Diagonale de poutre au vent (contreventement horizontal de toiture).</summary>
        RoofBracing,
        /// <summary>Diagonale de palee de stabilite (contreventement vertical de long pan).</summary>
        WallBracing
    }

    /// <summary>Usage Revit attendu pour un role : determine la categorie et le StructuralType.</summary>
    public enum RevitUsage
    {
        /// <summary>Structural Columns, StructuralType.Column.</summary>
        Column,
        /// <summary>Structural Framing, StructuralType.Beam.</summary>
        Beam,
        /// <summary>Structural Framing, StructuralType.Brace.</summary>
        Brace
    }

    /// <summary>
    /// Barre de la charpente, decrite par son <b>axe</b> (ligne de systeme) en millimetres.
    /// <para>
    /// <see cref="Key"/> est l'identifiant de generation : stable d'une generation a l'autre
    /// tant que la barre garde sa place dans la logique de la structure (le poteau droit du
    /// portique 3 reste "COL/F03/R" meme si la portee change). C'est lui qui permet de mettre
    /// a jour le modele Revit sans dupliquer les elements.
    /// </para>
    /// </summary>
    public sealed class StructuralMember
    {
        public string Key { get; }

        public MemberRole Role { get; }

        public Point3 Start { get; }

        public Point3 End { get; }

        public string ProfileName { get; }

        /// <summary>
        /// Direction de l'ame (axe local "haut" de la section), unitaire et perpendiculaire a
        /// l'axe de la barre. Pour un profil sans axe fort, elle est conventionnelle.
        /// </summary>
        public Vector3 WebDirection { get; }

        /// <summary>Indice du portique (0 = premier), ou -1 pour une barre de travee.</summary>
        public int FrameIndex { get; }

        /// <summary>Indice de la travee (0 = premiere), ou -1 pour une barre de portique.</summary>
        public int BayIndex { get; }

        public StructuralMember(string key, MemberRole role, Point3 start, Point3 end, string profileName,
                                Vector3 webDirection, int frameIndex, int bayIndex)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Cle de generation vide.", nameof(key));
            if (start.DistanceTo(end) < 1.0)
                throw new ArgumentException("Barre de longueur nulle : " + key, nameof(end));

            Key = key;
            Role = role;
            Start = start;
            End = end;
            ProfileName = profileName;
            WebDirection = webDirection.Normalize();
            FrameIndex = frameIndex;
            BayIndex = bayIndex;
        }

        /// <summary>Longueur d'axe, mm.</summary>
        public double Length
        {
            get { return Start.DistanceTo(End); }
        }

        /// <summary>Direction unitaire de l'axe, de Start vers End.</summary>
        public Vector3 Direction
        {
            get { return (End - Start).Normalize(); }
        }

        public RevitUsage Usage
        {
            get { return UsageOf(Role); }
        }

        public static RevitUsage UsageOf(MemberRole role)
        {
            switch (role)
            {
                case MemberRole.Column:
                    return RevitUsage.Column;
                case MemberRole.RoofBracing:
                case MemberRole.WallBracing:
                case MemberRole.TrussDiagonal:
                    return RevitUsage.Brace;
                default:
                    return RevitUsage.Beam;
            }
        }

        /// <summary>
        /// Empreinte de ce que Revit doit refleter : role, profil, extremites au dixieme de mm,
        /// orientation. Deux generations qui produisent la meme signature pour une cle ne
        /// touchent pas l'element Revit correspondant.
        /// </summary>
        public string Signature
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4}",
                    Role, ProfileName, Start.ToCanonicalString(), End.ToCanonicalString(),
                    WebDirection.ToCanonicalString());
            }
        }

        public override string ToString()
        {
            return Key + " " + ProfileName + " " + Start + " -> " + End;
        }
    }
}
