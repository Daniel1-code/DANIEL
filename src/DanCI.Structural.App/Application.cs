using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Media;
using Autodesk.Revit.UI;
using DanCI.Structural.App.Commands;
using DanCI.Structural.App.Diagnostics;
using DanCI.Structural.UI.Resources;

namespace DanCI.Structural.App
{
    /// <summary>
    /// Point d'entree du produit : cree le ruban DanCI Structural Studio au demarrage de Revit.
    /// Le ruban est decrit par une table (<see cref="Buttons"/>) : ajouter un module, c'est
    /// ajouter une ligne. Chaque bouton est cree isolement : une icone ou une commande
    /// defaillante est journalisee et n'empeche pas les autres modules d'apparaitre.
    /// </summary>
    public sealed class Application : IExternalApplication
    {
        private const string TabName = "DanCI Structural Studio";
        private const string DesignPanel = "Design";
        private const string SteelPanel = "Steel";
        private const string ReviewPanel = "Review";
        private const string ManagementPanel = "Management";

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                List<string> failures = CreateRibbon(application);
                if (failures.Count > 0)
                {
                    TaskDialog.Show(ProductInfo.Name,
                        "Certains boutons n'ont pas pu etre crees :" + Environment.NewLine +
                        string.Join(Environment.NewLine, failures) + Environment.NewLine +
                        Environment.NewLine + "Detail : " + ErrorLog.Folder);
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                ErrorLog.Write("Application.OnStartup", ex);
                TaskDialog.Show(ProductInfo.Name, "Le ruban n'a pas pu etre cree : " + ex.Message +
                                Environment.NewLine + "Detail : " + ErrorLog.Folder);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        /// <summary>Description du ruban, dans l'ordre d'affichage.</summary>
        private static IEnumerable<RibbonButton> Buttons()
        {
            return new[]
            {
                new RibbonButton(
                    DesignPanel, "DanCIColumnDesign", "Column", typeof(ColumnDesignCommand),
                    "Dimensionne et ferraille les poteaux beton arme.",
                    "Selectionnez un ou plusieurs poteaux structurels, verifiez le dimensionnement " +
                    "propose (diametres, nombre de barres, cadres, zones critiques, epingles, " +
                    "recouvrement), la coupe et le quantitatif, puis generez les armatures. " +
                    "La verification de resistance en flexion composee est optionnelle.",
                    IconFactory.CreateColumnRebarIcon),
                new RibbonButton(
                    DesignPanel, "DanCIBeamDesign", "Beam", typeof(BeamDesignCommand),
                    "Dimensionne et ferraille les poutres beton arme.",
                    "Selectionnez une ou plusieurs poutres structurelles, saisissez les moments " +
                    "et efforts tranchants de calcul, verifiez le dimensionnement propose " +
                    "(flexion, effort tranchant, cadres a espacement variable, chapeaux, " +
                    "ancrages) puis generez les armatures. La table collaborante se declare " +
                    "dans la fenetre : la dalle n'appartient pas a l'element poutre.",
                    IconFactory.CreateBeamIcon),
                new RibbonButton(
                    DesignPanel, "DanCIFootingDesign", "Footing", typeof(FootingDesignCommand),
                    "Dimensionne et ferraille les semelles isolees.",
                    "Selectionnez une ou plusieurs semelles isolees, saisissez la charge en pied " +
                    "de poteau et la contrainte admissible du sol, verifiez le dimensionnement " +
                    "propose (capacite portante EN 1997-1, non-soulevement, glissement, " +
                    "renversement, flexion des consoles, poinconnement EN 1992-1-1 art. 6.4, " +
                    "effort tranchant) puis generez les nappes et les attentes. La contrainte " +
                    "admissible vient de l'etude geotechnique : le plugin ne la calcule pas.",
                    IconFactory.CreateFootingIcon),
                new RibbonButton(
                    DesignPanel, "DanCISlabDesign", "Slab", typeof(SlabDesignCommand),
                    "Dimensionne et ferraille les dalles pleines portant dans un sens.",
                    "Selectionnez un ou plusieurs planchers, verifiez le sens porteur lu dans " +
                    "le modele, saisissez les charges ou les moments, puis generez les nappes. " +
                    "Le calcul porte sur une bande de 1 m et couvre la flexion, l'effort " +
                    "tranchant, la fleche par l'elancement limite (art. 7.4.2) et la maitrise " +
                    "de la fissuration (art. 7.3.3). Sur une dalle, c'est presque toujours la " +
                    "fleche qui gouverne, pas la resistance.",
                    IconFactory.CreateSlabIcon),
                new RibbonButton(
                    DesignPanel, "DanCIWallDesign", "Wall", typeof(WallDesignCommand),
                    "Dimensionne et ferraille les voiles en beton arme.",
                    "Selectionnez un ou plusieurs murs structurels en beton, declarez les " +
                    "conditions de maintien et les sollicitations, puis generez les deux " +
                    "nappes. Le voile est verifie a deux echelles : hors plan comme un poteau " +
                    "de section 1 000 x t, avec elancement et second ordre ; dans son plan " +
                    "comme une console verticale, avec l'effort tranchant de contreventement " +
                    "et les barres de rive.",
                    IconFactory.CreateWallIcon),
                new RibbonButton(
                    DesignPanel, "DanCIStripFootingDesign", "Strip", typeof(StripFootingDesignCommand),
                    "Dimensionne et ferraille les semelles filantes sous voile.",
                    "Selectionnez une ou plusieurs semelles filantes, saisissez la charge par " +
                    "metre courant et la contrainte admissible du sol, puis generez les " +
                    "armatures. Une semelle filante ne poinconne pas : la charge du voile " +
                    "arrive repartie sur toute sa longueur. Elle est presque toujours pilotee " +
                    "par la section minimale, et son debord court impose souvent un crochet " +
                    "d'extremite sur les armatures transversales.",
                    IconFactory.CreateStripFootingIcon),
                new RibbonButton(
                    DesignPanel, "DanCIGradeBeamDesign", "Grade Beam", typeof(GradeBeamDesignCommand),
                    "Dimensionne et ferraille les longrines entre fondations.",
                    "Selectionnez une ou plusieurs longrines, declarez ce sur quoi elles " +
                    "reposent et, en zone sismique, la classe de sol. Une longrine n'est pas " +
                    "une poutre posee bas : c'est d'abord un tirant, son effort est axial et " +
                    "alterne, ses deux nappes filent d'un appui a l'autre, et l'article " +
                    "5.8.2(5) de l'EN 1998-1 impose 0,4 % en haut comme en bas.",
                    IconFactory.CreateGradeBeamIcon),
                new RibbonButton(
                    DesignPanel, "DanCIStairDesign", "Stair", typeof(StairDesignCommand),
                    "Dimensionne et ferraille les volees d'escalier droit.",
                    "Selectionnez un escalier, ou le plancher structurel incline qui modelise " +
                    "la paillasse. Une volee est une dalle inclinee qui porte des marches : son " +
                    "poids propre vaut gamma t / cos alpha pour la paillasse et gamma R / 2 pour " +
                    "les marches, et l'oublier coute plus de 40 %. Au noeud volee-palier, l'angle " +
                    "rentrant est tendu : les nappes se croisent et s'ancrent dans la face " +
                    "opposee, jamais en suivant le pli.",
                    IconFactory.CreateStairIcon),
                new RibbonButton(
                    SteelPanel, "DanCISteelHangar", "Hangar", typeof(HangarDesignCommand),
                    "Calcule et modelise un hangar metallique a portiques (EN 1993-1-1).",
                    "Saisissez la portee, la longueur, la hauteur, la pente et les charges (neige, vent). " +
                    "Le moteur analyse le portique, verifie poteaux, traverses et pannes a l'EN 1993-1-1 " +
                    "(classes, resistances, flambement, deversement, interaction, alpha_cr, ELS) et peut " +
                    "chercher les profiles les plus legers. La generation cree le quadrillage, les portiques, " +
                    "les pannes posees sur les traverses, les lisses, les potelets, les croix de Saint-Andre " +
                    "et les semelles, en une transaction annulable.",
                    IconFactory.CreateHangarIcon),
                new RibbonButton(
                    ReviewPanel, "DanCIBatchDesign", "Batch", typeof(BatchDesignCommand),
                    "Verifie d'un coup tous les elements structurels de la vue active.",
                    "Le lot porte sur CE QUE LA VUE MONTRE, et non sur le modele entier : un lot " +
                    "qu'on n'a pas choisi n'est pas un lot qu'on peut verifier. La commande rend " +
                    "une synthese -- ce qui ne passe pas, pourquoi PAR ARTICLE, et combien -- et " +
                    "propose de colorer la vue. Elle NE POSE AUCUNE ARMATURE : un lot ferraille " +
                    "en une commande, sans qu'on ait regarde une seule coupe, est la facon dont " +
                    "un modele se remplit de barres que personne n'a validees. Elle n'invente " +
                    "aucune charge non plus : seules les familles dont la fenetre a ete validee " +
                    "cette session sont calculees.",
                    IconFactory.CreateInfoIcon),
                new RibbonButton(
                    ManagementPanel, "DanCIAbout", "About", typeof(AboutCommand),
                    "Versions du produit, du moteur de calcul et de la bibliotheque Eurocode.",
                    null,
                    IconFactory.CreateInfoIcon),
            };
        }

        private static List<string> CreateRibbon(UIControlledApplication application)
        {
            try
            {
                application.CreateRibbonTab(TabName);
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // L'onglet existe deja (rechargement du plugin).
            }

            string assemblyPath = Assembly.GetExecutingAssembly().Location;
            var panels = new Dictionary<string, RibbonPanel>();
            var failures = new List<string>();

            foreach (RibbonButton button in Buttons())
            {
                try
                {
                    RibbonPanel panel;
                    if (!panels.TryGetValue(button.Panel, out panel))
                    {
                        panel = FindOrCreatePanel(application, button.Panel);
                        panels[button.Panel] = panel;
                    }
                    button.AddTo(panel, assemblyPath);
                }
                catch (Exception ex)
                {
                    ErrorLog.Write("Ruban, bouton " + button.Text, ex);
                    failures.Add("  - " + button.Text + " : " + ex.Message);
                }
            }
            return failures;
        }

        private static RibbonPanel FindOrCreatePanel(UIControlledApplication application, string name)
        {
            foreach (RibbonPanel existing in application.GetRibbonPanels(TabName))
            {
                if (existing.Name == name) return existing;
            }
            return application.CreateRibbonPanel(TabName, name);
        }

        /// <summary>Un bouton du ruban et tout ce qu'il faut pour le creer.</summary>
        private sealed class RibbonButton
        {
            private readonly string _name;
            private readonly Type _command;
            private readonly string _toolTip;
            private readonly string _longDescription;
            private readonly Func<int, ImageSource> _icon;

            public RibbonButton(string panel, string name, string text, Type command,
                                string toolTip, string longDescription, Func<int, ImageSource> icon)
            {
                Panel = panel;
                Text = text;
                _name = name;
                _command = command;
                _toolTip = toolTip;
                _longDescription = longDescription;
                _icon = icon;
            }

            public string Panel { get; }
            public string Text { get; }

            public void AddTo(RibbonPanel panel, string assemblyPath)
            {
                var data = new PushButtonData(_name, Text, assemblyPath, _command.FullName)
                {
                    ToolTip = _toolTip
                };
                if (!string.IsNullOrEmpty(_longDescription)) data.LongDescription = _longDescription;
                // « A propos » reste accessible sans projet ouvert ; les modules de calcul non.
                if (_command != typeof(AboutCommand))
                {
                    data.AvailabilityClassName = typeof(DocumentAvailability).FullName;
                }

                var button = panel.AddItem(data) as PushButton;
                if (button == null) return;
                try
                {
                    button.LargeImage = _icon(32);
                    button.Image = _icon(16);
                }
                catch (Exception ex)
                {
                    // Une icone manquante ne doit pas priver l'utilisateur de la commande.
                    ErrorLog.Write("Ruban, icone " + Text, ex);
                }
            }
        }
    }
}
