using System;
using System.Collections.Generic;
using System.Globalization;

namespace DanCI.BOQ.Core.Model
{
    /// <summary>
    /// Forme 3D d'un element du modele (triangles, en METRES, Z vers le haut), lue dans Revit a l'export
    /// pour la maquette 3D interactive. Aucune quantite n'en est tiree : c'est un support visuel.
    /// </summary>
    public sealed class ElementGeometry
    {
        /// <summary>Cle de l'element (meme cle que <see cref="ModelGeometry.KeyOf(ElementQuantity)"/>).</summary>
        public string Key { get; set; }

        /// <summary>Triangles a plat : x0,y0,z0, x1,y1,z1, x2,y2,z2, ... (metres).</summary>
        public List<double> Positions { get; } = new List<double>();

        /// <summary>Couleur d'affichage (#RRGGBB) : materiau principal, sinon couleur de la categorie.</summary>
        public string Color { get; set; }

        /// <summary>Vrai si la forme detaillee etait trop lourde : l'element est montre par sa boite englobante.</summary>
        public bool Simplified { get; set; }

        /// <summary>Piece (volume d'air) : montree seulement quand elle est selectionnee, sinon elle cacherait le batiment.</summary>
        public bool IsSpace { get; set; }

        /// <summary>
        /// Niveau de l'element quand il n'est pas dans le metre (escaliers, garde-corps, menuiseries non metrees...) :
        /// sert seulement au batiment du tableau de bord (0.140.0). Null = inconnu.
        /// </summary>
        public string Level { get; set; }

        /// <summary>Vrai si l'element n'est pas dans le metre : montre pour que le batiment ressemble a la maquette (0.140.0).</summary>
        public bool IsContext { get; set; }

        /// <summary>
        /// Ordre d'affichage des elements hors metre (0.225.0) : 0 = gros oeuvre et enveloppe (toits, dalles, murs...),
        /// plus grand = details (mobilier, vehicules...). Les premiers passent avant quand la place manque.
        /// </summary>
        public int Priority { get; set; }

        /// <summary>
        /// Sol du site (toposolide, terrain) (0.225.0) : montre seulement s'il a a peu pres l'emprise du projet ;
        /// un grand terrain ecraserait le batiment a l'ecran.
        /// </summary>
        public bool IsGround { get; set; }

        public int TriangleCount => Positions.Count / 9;

        public void AddTriangle(double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz)
        {
            Positions.Add(ax); Positions.Add(ay); Positions.Add(az);
            Positions.Add(bx); Positions.Add(by); Positions.Add(bz);
            Positions.Add(cx); Positions.Add(cy); Positions.Add(cz);
        }

        /// <summary>Boite (12 triangles) : repli quand la forme est illisible ou trop detaillee.</summary>
        public void AddBox(double x0, double y0, double z0, double x1, double y1, double z1)
        {
            double[,] v =
            {
                { x0, y0, z0 }, { x1, y0, z0 }, { x1, y1, z0 }, { x0, y1, z0 },
                { x0, y0, z1 }, { x1, y0, z1 }, { x1, y1, z1 }, { x0, y1, z1 }
            };
            int[] f = { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7 };
            for (int i = 0; i < f.Length; i += 3)
            {
                AddTriangle(v[f[i], 0], v[f[i], 1], v[f[i], 2], v[f[i + 1], 0], v[f[i + 1], 1], v[f[i + 1], 2], v[f[i + 2], 0], v[f[i + 2], 1], v[f[i + 2], 2]);
            }
        }
    }

    /// <summary>Formes 3D des elements du metre, par cle d'element.</summary>
    public sealed class ModelGeometry
    {
        /// <summary>Triangles maximum par element ; au-dela, boite englobante (familles tres detaillees).</summary>
        public const int MaxTrianglesPerElement = 6000;

        /// <summary>Triangles maximum au total : au-dela, les elements suivants sont montres en boites (fichier leger).</summary>
        public const int MaxTotalTriangles = 1500000;

        public Dictionary<string, ElementGeometry> Elements { get; } = new Dictionary<string, ElementGeometry>(StringComparer.Ordinal);

        /// <summary>Points a signaler (elements illisibles, simplifies...).</summary>
        public List<string> Warnings { get; } = new List<string>();

        public int TriangleCount
        {
            get
            {
                int n = 0;
                foreach (ElementGeometry g in Elements.Values) n += g.TriangleCount;
                return n;
            }
        }

        /// <summary>Cle unique d'un element : document d'origine (vide = modele hote) + ElementId.</summary>
        public static string KeyOf(ElementQuantity q) => KeyOf(q?.SourceDocument, q?.ElementId ?? 0);

        public static string KeyOf(string sourceDocument, long elementId) =>
            (sourceDocument ?? string.Empty) + "|" + elementId.ToString(CultureInfo.InvariantCulture);

        public void Add(ElementGeometry g)
        {
            if (g == null || string.IsNullOrEmpty(g.Key) || g.TriangleCount == 0) return;
            Elements[g.Key] = g;
        }
    }
}
