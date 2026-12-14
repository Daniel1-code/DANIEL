using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DanCI.Structural.Steel.Profiles;

namespace DanCI.Structural.Steel.Configuration
{
    /// <summary>
    /// Controle une configuration avant generation. Une seule erreur bloque la generation ;
    /// les avertissements et informations accompagnent le modele produit.
    /// <para>
    /// Les plages retenues sont des limites de <b>vraisemblance geometrique</b> d'un batiment
    /// industriel a simple rez-de-chaussee, pas des limites reglementaires : elles servent a
    /// arreter une faute de frappe (une portee de 200 m, une hauteur en millimetres dans un
    /// fichier en metres), pas a juger un projet.
    /// </para>
    /// </summary>
    public static class SteelConfigValidator
    {
        private static readonly string[] SteelGrades = { "S235", "S275", "S355", "S420", "S460" };

        public static List<ConfigMessage> Validate(SteelProjectConfig config, ProfileCatalog catalog)
        {
            var messages = new List<ConfigMessage>();
            if (config == null)
            {
                messages.Add(Error("", "Configuration absente."));
                return messages;
            }
            catalog = catalog ?? ProfileCatalog.Default;

            if (config.SchemaVersion != SteelProjectConfig.CurrentSchemaVersion)
                messages.Add(Error("schema_version", "Version de format " + config.SchemaVersion +
                                   " non geree (attendue : " + SteelProjectConfig.CurrentSchemaVersion + ")."));

            string units = (config.Units ?? "").Trim().ToLowerInvariant();
            if (units != "m" && units != "mm")
            {
                messages.Add(Error("units", "Unite \"" + config.Units + "\" non geree : \"m\" ou \"mm\"."));
                return messages; // sans unite connue, aucun controle de plage n'a de sens
            }
            double toM = units == "m" ? 1.0 : 0.001;

            ValidateProject(config.Project, toM, messages);
            ValidateStructure(config, catalog, messages);
            ValidateSecondary(config, toM, catalog, messages);

            if (config.Components.BasePlates || config.Components.Connections)
                messages.Add(Info("components",
                    "Platines et assemblages hors perimetre de cette version : ces options sont ignorees, " +
                    "et le poids du quantitatif ne comprend que les profiles."));

            messages.Add(Info("structure",
                "Les profils choisis sont des hypotheses de modelisation : ils ne sont ni verifies ni " +
                "dimensionnes par la generation geometrique (EN 1993-1-1 a verifier separement)."));

            return messages;
        }

        public static bool HasErrors(IEnumerable<ConfigMessage> messages)
        {
            return messages.Any(m => m.Severity == MessageSeverity.Error);
        }

        private static void ValidateProject(ProjectSection p, double toM, List<ConfigMessage> messages)
        {
            Range(messages, "project.length", p.Length * toM, 3.0, 500.0, "m");
            Range(messages, "project.span", p.Span * toM, 3.0, 120.0, "m");
            Range(messages, "project.eave_height", p.EaveHeight * toM, 2.0, 40.0, "m");

            if (p.RoofRise.HasValue && p.RoofPitchDeg.HasValue)
                messages.Add(Error("project.roof_rise", "Donner roof_rise OU roof_pitch_deg, pas les deux."));
            else if (!p.RoofRise.HasValue && !p.RoofPitchDeg.HasValue)
                messages.Add(Error("project.roof_rise", "Releve du faitage absent : donner roof_rise ou roof_pitch_deg."));
            else if (p.RoofRise.HasValue)
            {
                if (p.RoofRise.Value < 0) messages.Add(Error("project.roof_rise", "Le releve du faitage ne peut pas etre negatif."));
                else if (p.Span > 0 && p.RoofRise.Value > p.Span / 2.0)
                    messages.Add(Error("project.roof_rise", "Releve superieur a la demi-portee : pente au-dela de 45 degres."));
            }
            else
            {
                Range(messages, "project.roof_pitch_deg", p.RoofPitchDeg.Value, 0.0, 45.0, "degres");
            }

            if (p.BayCount.HasValue)
            {
                if (p.BayCount.Value < 1 || p.BayCount.Value > 200)
                    messages.Add(Error("project.bay_count", "Nombre de travees hors plage (1 a 200)."));
                else if (p.BaySpacing.HasValue && p.Length > 0 &&
                         Math.Abs(p.Length / p.BayCount.Value - p.BaySpacing.Value) * toM > 0.001)
                    messages.Add(Warning("project.bay_count", string.Format(CultureInfo.InvariantCulture,
                        "bay_count impose l'entraxe ({0:0.###}) : bay_spacing ({1:0.###}) est ignore.",
                        p.Length / p.BayCount.Value, p.BaySpacing.Value)));
            }
            else if (!p.BaySpacing.HasValue)
            {
                messages.Add(Error("project.bay_spacing", "Entraxe des portiques absent : donner bay_spacing ou bay_count."));
            }
            else
            {
                Range(messages, "project.bay_spacing", p.BaySpacing.Value * toM, 1.0, 15.0, "m");
                if (p.BaySpacing.Value > p.Length && p.Length > 0)
                    messages.Add(Error("project.bay_spacing", "L'entraxe depasse la longueur du batiment."));
            }
        }

        private static void ValidateStructure(SteelProjectConfig config, ProfileCatalog catalog, List<ConfigMessage> messages)
        {
            StructureSection s = config.Structure;

            switch (s.System)
            {
                case StructuralSystem.PortalFrame:
                    break;
                case StructuralSystem.SteelTruss:
                    bool flat = config.Project.RoofRise.HasValue
                        ? config.Project.RoofRise.Value <= 0
                        : config.Project.RoofPitchDeg.GetValueOrDefault() <= 0;
                    if (flat)
                        messages.Add(Error("project.roof_rise",
                            "Une ferme triangulee demande un releve de faitage : sans pente, elle n'a pas de hauteur."));
                    Profile(messages, catalog, "structure.bottom_chord_profile", s.BottomChordProfile);
                    Profile(messages, catalog, "structure.web_profile", s.WebProfile);
                    if (s.TrussPanelsPerHalf.HasValue && (s.TrussPanelsPerHalf.Value < 1 || s.TrussPanelsPerHalf.Value > 30))
                        messages.Add(Error("structure.truss_panels_per_half", "Nombre de panneaux par demi-ferme hors plage (1 a 30)."));
                    break;
                default:
                    messages.Add(Error("structure.system", "Le systeme \"" +
                        JsonNamedEnumConverter<StructuralSystem>.NameOf(s.System) +
                        "\" est prevu mais pas encore genere dans cette version. Systemes disponibles : portal_frame, steel_truss."));
                    break;
            }

            Profile(messages, catalog, "structure.column_profile", s.ColumnProfile);
            Profile(messages, catalog, "structure.rafter_profile", s.RafterProfile);

            if (string.IsNullOrWhiteSpace(s.SteelGrade) ||
                !SteelGrades.Contains(s.SteelGrade.Trim().ToUpperInvariant()))
                messages.Add(Error("structure.steel_grade", "Nuance \"" + s.SteelGrade + "\" inconnue. Nuances admises : " +
                                   string.Join(", ", SteelGrades) + "."));
        }

        private static void ValidateSecondary(SteelProjectConfig config, double toM, ProfileCatalog catalog, List<ConfigMessage> messages)
        {
            ComponentsSection c = config.Components;

            // L'espacement des pannes sert aussi a decouper les fermes et la poutre au vent :
            // il est controle meme si les pannes ne sont pas generees.
            Range(messages, "purlins.max_spacing", config.Purlins.MaxSpacing * toM, 0.5, 6.0, "m");
            if (c.Purlins) Profile(messages, catalog, "purlins.profile", config.Purlins.Profile);

            if (c.SideGirts)
            {
                Range(messages, "side_girts.max_spacing", config.SideGirts.MaxSpacing * toM, 0.5, 6.0, "m");
                Profile(messages, catalog, "side_girts.profile", config.SideGirts.Profile);
            }

            if (c.Bracing)
            {
                Profile(messages, catalog, "bracing.roof_profile", config.Bracing.RoofProfile);
                Profile(messages, catalog, "bracing.wall_profile", config.Bracing.WallProfile);
                if (!c.Purlins)
                    messages.Add(Warning("components.bracing",
                        "Poutre au vent sans pannes : les montants de la poutre au vent (les pannes) manquent, " +
                        "le contreventement de toiture genere est incomplet."));
                if (config.Bracing.BracedBays != null)
                {
                    if (config.Bracing.BracedBays.Count == 0)
                        messages.Add(Error("bracing.braced_bays", "Liste vide : au moins une travee contreventee, ou retirer la cle."));
                    foreach (int bay in config.Bracing.BracedBays.Where(b => b < 0))
                        messages.Add(Error("bracing.braced_bays", "Indice de travee negatif : " + bay + "."));
                }
            }
        }

        /// <summary>Controles qui demandent la geometrie resolue (nombre de travees connu).</summary>
        public static void ValidateResolved(SteelProjectConfig config, Generation.HangarGeometry geometry, List<ConfigMessage> messages)
        {
            if (config.Components.Bracing && config.Bracing.BracedBays != null)
            {
                foreach (int bay in config.Bracing.BracedBays.Where(b => b >= geometry.BayCount))
                    messages.Add(Error("bracing.braced_bays", "La travee " + bay + " n'existe pas : le batiment compte " +
                                       geometry.BayCount + " travees (indices 0 a " + (geometry.BayCount - 1) + ")."));
            }

            if (config.Components.Bracing)
            {
                // Une croix de Saint-Andre trop couchee ou trop redressee travaille mal : on
                // signale hors de 30 a 60 degres, sans bloquer (c'est un choix de conception).
                for (int bay = 0; bay < geometry.BayCount; bay++)
                {
                    double angle = Math.Atan2(geometry.EaveHeightMm, geometry.BayWidth(bay)) * 180.0 / Math.PI;
                    if (angle < 30.0 || angle > 60.0)
                    {
                        messages.Add(Warning("bracing.wall_profile", string.Format(CultureInfo.InvariantCulture,
                            "Croix de long pan inclinee a {0:0} degres sur l'horizontale (hors 30 a 60 degres) : " +
                            "envisager de la recouper en hauteur.", angle)));
                        break;
                    }
                }
            }
        }

        private static void Profile(List<ConfigMessage> messages, ProfileCatalog catalog, string path, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                messages.Add(Error(path, "Profil non renseigne."));
            else if (!catalog.Contains(name))
                messages.Add(Error(path, "Profil \"" + name + "\" absent de la bibliotheque. Familles disponibles : " +
                                   string.Join(", ", catalog.Families) + "."));
        }

        private static void Range(List<ConfigMessage> messages, string path, double value, double min, double max, string unit)
        {
            if (double.IsNaN(value) || value < min || value > max)
                messages.Add(Error(path, string.Format(CultureInfo.InvariantCulture,
                    "Valeur {0:0.###} {1} hors plage ({2:0.###} a {3:0.###} {1}).", value, unit, min, max)));
        }

        private static ConfigMessage Error(string path, string text)
        {
            return new ConfigMessage(MessageSeverity.Error, path, text);
        }

        private static ConfigMessage Warning(string path, string text)
        {
            return new ConfigMessage(MessageSeverity.Warning, path, text);
        }

        private static ConfigMessage Info(string path, string text)
        {
            return new ConfigMessage(MessageSeverity.Info, path, text);
        }
    }
}
