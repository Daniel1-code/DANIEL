namespace DanCI.BOQ.Core.Model
{
    /// <summary>
    /// Icones vectorielles de l'interface (grille 24 x 24, remplissage « non nul » : les trous sont traces en
    /// sens inverse). Source unique : la fenetre WPF et les illustrations du guide (SVG) utilisent ces traces.
    /// </summary>
    public static class UiIcons
    {
        public const string Target = "M12,2 A10,10 0 0 1 12,22 A10,10 0 0 1 12,2 Z M12,4.5 A7.5,7.5 0 0 0 12,19.5 A7.5,7.5 0 0 0 12,4.5 Z M12,7.5 A4.5,4.5 0 0 1 12,16.5 A4.5,4.5 0 0 1 12,7.5 Z M12,10 A2,2 0 0 0 12,14 A2,2 0 0 0 12,10 Z";
        public const string Dashboard = "M3,3 H10.5 V10.5 H3 Z M13.5,3 H21 V8 H13.5 Z M13.5,11 H21 V21 H13.5 Z M3,13.5 H10.5 V21 H3 Z";
        public const string Audit = "M12,2 L20,5 V11 C20,16 16.5,20 12,22 C7.5,20 4,16 4,11 V5 Z M10.6,15.6 L16.6,9.6 L15.2,8.2 L10.6,12.8 L8.4,10.6 L7,12 Z";
        public const string Materials = "M12,2 L22,7 L12,12 L2,7 Z M2,12 L4.2,10.9 L12,14.8 L19.8,10.9 L22,12 L12,17 Z M2,17 L4.2,15.9 L12,19.8 L19.8,15.9 L22,17 L12,22 Z";
        public const string Excluded = "M12,2 A10,10 0 0 1 12,22 A10,10 0 0 1 12,2 Z M12,5 A7,7 0 0 0 12,19 A7,7 0 0 0 12,5 Z M5.6,7 L7,5.6 L18.4,17 L17,18.4 Z";
        public const string Boq = "M3,4 H6.5 V7.5 H3 Z M8.5,4.75 H21 V6.75 H8.5 Z M3,10.25 H6.5 V13.75 H3 Z M8.5,11 H21 V13 H8.5 Z M3,16.5 H6.5 V20 H3 Z M8.5,17.25 H21 V19.25 H8.5 Z";
        public const string Levels = "M4,2 H20 V22 H4 Z M6.5,4.5 V8 H17.5 V4.5 Z M6.5,10 V13.5 H17.5 V10 Z M6.5,15.5 V19.5 H17.5 V15.5 Z";
        public const string Descriptive = "M5,2 H14 L19,7 V22 H5 Z M7.5,10 V11.5 H16.5 V10 Z M7.5,13.5 V15 H16.5 V13.5 Z M7.5,17 V18.5 H13.5 V17 Z";
        public const string Lumpsum = "M2,12 L12,2 H21 V11 L11,21 Z M16.5,4.7 A1.8,1.8 0 0 0 16.5,8.3 A1.8,1.8 0 0 0 16.5,4.7 Z";
        public const string Prices = "M2,6 H22 V18 H2 Z M12,8.5 A3.5,3.5 0 0 0 12,15.5 A3.5,3.5 0 0 0 12,8.5 Z M4.5,8.5 V10 H7 V8.5 Z M17,14 V15.5 H19.5 V14 Z";
        public const string SubDetail = "M11,3 A9,9 0 1 0 20,12 H11 Z M13,1 A9,9 0 0 1 22,10 H13 Z";
        public const string Times = "M12,2 A10,10 0 0 1 12,22 A10,10 0 0 1 12,2 Z M12,4.5 A7.5,7.5 0 0 0 12,19.5 A7.5,7.5 0 0 0 12,4.5 Z M11,6.5 H13 V11.2 L16.6,13.3 L15.6,15 L11,12.4 Z";
        public const string Validation = "M12,2 A10,10 0 0 1 12,22 A10,10 0 0 1 12,2 Z M10.6,16.2 L17.6,9.2 L16.2,7.8 L10.6,13.4 L7.8,10.6 L6.4,12 Z";
        public const string Planning = "M3,4 H13 V7.5 H3 Z M7,10.25 H19 V13.75 H7 Z M11,16.5 H21 V20 H11 Z";
        public const string Tracking = "M3,16.5 H21 V19.5 H3 Z M5,15 A7,7.5 0 0 1 19,15 Z M11,4 H13 V9 H11 Z";
        public const string Situations = "M5,2 H19 V22 L16.5,20 L14,22 L11.5,20 L9,22 L6.5,20 L5,21.2 Z M8,6 V7.5 H16 V6 Z M8,10 V11.5 H16 V10 Z M8,14 V15.5 H13 V14 Z";
        /// <summary>Avenants (0.132.0) : document avec un signe plus.</summary>
        public const string Reserves = "M12,2 L22,20 H2 Z M12,6 L5.5,18 H18.5 Z M11,9 H13 V14 H11 Z M11,15.5 H13 V17 H11 Z";
        /// <summary>Risques et reunions (0.139.0) : bloc-notes de compte rendu.</summary>
        public const string Meetings = "M6,3 H9 V2 H15 V3 H18 A1,1 0 0 1 19,4 V21 A1,1 0 0 1 18,22 H6 A1,1 0 0 1 5,21 V4 A1,1 0 0 1 6,3 Z M7,5 V20 H17 V5 Z M9,8 H15 V9.5 H9 Z M9,11.5 H15 V13 H9 Z M9,15 H13 V16.5 H9 Z";
        /// <summary>Appel d'offres (0.168.0) : enveloppe scellée.</summary>
        public const string Tender = "M2,5 H22 V19 H2 Z M4,7.2 V17 H20 V7.2 L12,13 Z M5.6,7 L12,11.6 L18.4,7 Z";
        /// <summary>Diagramme 3D (0.175.0) : trois barres en relief sur une ligne de sol.</summary>
        public const string Chart3D = "M2.5,21 H21.5 V22.5 H2.5 Z M3.5,14 H7.5 V20 H3.5 Z M4.6,12.9 L6.1,11.4 H10.1 L8.6,12.9 Z M8.6,14 L10.1,12.5 V18.5 L8.6,20 Z M10,9 H14 V20 H10 Z M11.1,7.9 L12.6,6.4 H16.6 L15.1,7.9 Z M15.1,9 L16.6,7.5 V18.5 L15.1,20 Z M16.5,4 H20.5 V20 H16.5 Z M17.6,2.9 L19.1,1.4 H23.1 L21.6,2.9 Z M21.6,4 L23.1,2.5 V18.5 L21.6,20 Z";
        /// <summary>Diagnostic du métré (0.176.0) : loupe sur des lignes.</summary>
        public const string Diagnostic = "M10,3 A7,7 0 0 1 10,17 A7,7 0 0 1 10,3 Z M10,5.5 A4.5,4.5 0 0 0 10,14.5 A4.5,4.5 0 0 0 10,5.5 Z M14.6,16 L16,14.6 L22,20.6 L20.6,22 Z M7.6,8.4 H12.4 V9.7 H7.6 Z M7.6,10.9 H12.4 V12.2 H7.6 Z";
        /// <summary>Autotest (0.176.0) : porte-documents coché.</summary>
        public const string Autotest = "M6,3 H9 V2 H15 V3 H18 A1,1 0 0 1 19,4 V21 A1,1 0 0 1 18,22 H6 A1,1 0 0 1 5,21 V4 A1,1 0 0 1 6,3 Z M7,5 V20 H17 V5 Z M10.6,15.6 L16.6,9.6 L15.2,8.2 L10.6,12.8 L8.4,10.6 L7,12 Z";
        /// <summary>Auto-contrôle (0.236.0) : cube de maquette avec une coche.</summary>
        public const string SelfCheck = "M12,1.8 L21,6.9 V17.1 L12,22.2 L3,17.1 V6.9 Z M12,4.1 L5,8.1 V15.9 L12,19.9 L19,15.9 V8.1 Z M7.9,12.2 L10.7,15 L16.3,9.4 L14.9,8 L10.7,12.2 L9.3,10.8 Z";
        /// <summary>À propos (0.176.0) : « i » dans un cercle.</summary>
        public const string Info = "M12,2 A10,10 0 0 1 12,22 A10,10 0 0 1 12,2 Z M12,4.5 A7.5,7.5 0 0 0 12,19.5 A7.5,7.5 0 0 0 12,4.5 Z M10.9,10.2 H13.1 V17.2 H10.9 Z M12,6.4 A1.35,1.35 0 1 1 11.99,6.4 Z";
        /// <summary>Carnet des pièces (0.223.0) : plan avec cloisons et une porte.</summary>
        /// <summary>Ferraillage (0.228.0) : etrier et barres longitudinales.</summary>
        /// <summary>Feuille (bilan carbone, 0.231.0).</summary>
        public const string Carbon = "M4,20 C4,10 10,4 20,4 C20,14 14,20 4,20 Z M7,17 L16,8 L16.8,8.8 L7.8,17.8 Z";
        /// <summary>Deperditions (0.244.0) : maison avec flux de chaleur sortant.</summary>
        /// <summary>0.247.0 : feuille avec cadre, vue et cartouche en bas a droite.</summary>
        public const string Sheets = "M2,3 H22 V21 H2 Z M3.5,4.5 V19.5 H20.5 V4.5 Z M5,6 H14 V13 H5 Z M13,15 H20.5 V19.5 H13 Z M15,7 H19 V8.5 H15 Z M15,10 H19 V11.5 H15 Z";
        public const string HeatLoss = "M1,11.5 L10,3.5 L19,11.5 H17 V20 H3 V11.5 Z M5,12.5 V18 H15 V12.5 L10,8 Z M20,9.5 H23 V11 H20 Z M20,13.5 H23 V15 H20 Z M20,17.5 H23 V19 H20 Z";
        public const string Rebar = "M5,3 H19 V21 H5 Z M7,5 V19 H17 V5 Z M8.5,7.5 A1.5,1.5 0 1 1 8.5,7.49 Z M15.5,7.5 A1.5,1.5 0 1 1 15.5,7.49 Z M8.5,16.5 A1.5,1.5 0 1 1 8.5,16.49 Z M15.5,16.5 A1.5,1.5 0 1 1 15.5,16.49 Z";
        public const string Rooms = "M3,3 H21 V21 H3 Z M5,5 V19 H19 V5 Z M11,5 H13 V11.5 H11 Z M13,11.5 H19 V13.5 H13 Z M11,15 H13 V19 H11 Z";
        public const string Documents = "M3,5 L9,3 L15,5 L21,3 V19 L15,21 L9,19 L3,21 Z M5,6.4 V18.2 L8,17.2 V5.4 Z M10,5.4 V17.2 L14,18.6 V6.8 Z M16,6.8 V18.6 L19,17.6 V5.8 Z";
        public const string SiteReport = "M5,2 H15 L20,7 V21 A1,1 0 0 1 19,22 H5 A1,1 0 0 1 4,21 V3 A1,1 0 0 1 5,2 Z M6,4 V20 H18 V8 H14 V4 Z M8,17 V13 H10 V17 Z M11,17 V10 H13 V17 Z M14,17 V12 H16 V17 Z";
        /// <summary>Sous-traitants (0.138.0) : deux personnes.</summary>
        public const string Subcontracts = "M8,3 A3,3 0 1 1 7.99,3 Z M2,21 V15 A4,4 0 0 1 6,11 H10 A4,4 0 0 1 14,15 V21 Z M4,19 H12 V15 A2,2 0 0 0 10,13 H6 A2,2 0 0 0 4,15 Z M17,5 A2.5,2.5 0 1 1 16.99,5 Z M15.5,12 H18.5 A3.5,3.5 0 0 1 22,15.5 V21 H15.5 V19 H20 V15.5 A1.5,1.5 0 0 0 18.5,14 H15.5 Z";
        public const string Diary = "M5,2 H18 A1,1 0 0 1 19,3 V21 A1,1 0 0 1 18,22 H5 Z M7,4 V20 H17 V4 Z M9,7 H15 V8.5 H9 Z M9,11 H15 V12.5 H9 Z M9,15 H13 V16.5 H9 Z M3,5 H6 V6.5 H3 Z M3,11 H6 V12.5 H3 Z M3,17 H6 V18.5 H3 Z";
        public const string Supply = "M1,6 H14 V17 H1 Z M14,9 H19 L23,13 V17 H14 Z M5,16.5 A2,2 0 1 1 4.99,16.5 Z M18,16.5 A2,2 0 1 1 17.99,16.5 Z";
        public const string Cashflow = "M2,4 H22 V15 H2 Z M4,6 V13 H20 V6 Z M12,7 A2.5,2.5 0 1 1 11.99,7 Z M3,17 H21 V18.5 H3 Z M4,20 H20 V21.5 H4 Z";
        public const string Amendments = "M5,2 H15 L19,6 V22 H5 Z M14,3.5 V7 H17.5 Z M8,11 H11 V8 H13 V11 H16 V13 H13 V16 H11 V13 H8 Z M8,18 H16 V19.5 H8 Z";
        public const string Settings = "M4,5 H20 V7 H4 Z M4,11 H20 V13 H4 Z M4,17 H20 V19 H4 Z M7,3.5 H10.5 V8.5 H7 Z M13.5,9.5 H17 V14.5 H13.5 Z M9,15.5 H12.5 V20.5 H9 Z";
        public const string Eye = "M12,5 C17,5 21,9 22.5,12 C21,15 17,19 12,19 C7,19 3,15 1.5,12 C3,9 7,5 12,5 Z M12,8.5 A3.5,3.5 0 0 0 12,15.5 A3.5,3.5 0 0 0 12,8.5 Z";
        public const string Download = "M11,3 H13 V13.2 L16.6,9.6 L18,11 L12,17 L6,11 L7.4,9.6 L11,13.2 Z M4,19 H20 V21 H4 Z";
        public const string Cube = "M12,2 L21,7 V17 L12,22 L3,17 V7 Z M12,4.6 L5.8,8 L12,11.4 L18.2,8 Z";
        public const string Play = "M7,4 L20,12 L7,20 Z";

        // 0.177.0 : boutons du ruban pour les exports et le Studio 4D.
        /// <summary>Page avec un « W » (devis Word).</summary>
        public const string WordDoc = "M5,2 H14 L19,7 V22 H5 Z M7,4 V20 H17 V8 H13 V4 Z M8,10 H9.5 L10.5,14.5 L11.4,11 H12.6 L13.5,14.5 L14.5,10 H16 L14.3,17 H12.9 L12,13.6 L11.1,17 H9.7 Z";
        /// <summary>Cadre avec une montagne et un soleil (devis illustré).</summary>
        public const string Illustrated = "M2,4 H22 V20 H2 Z M4,6 V18 H20 V6 Z M5,17 L10,10 L13.5,14 L15.5,12 L19,17 Z M14.2,9 A1.8,1.8 0 0 1 17.8,9 A1.8,1.8 0 0 1 14.2,9 Z";
        /// <summary>Clap de cinéma avec un bouton lecture (Studio 4D).</summary>
        public const string Studio4D = "M3,10 H21 V21 H3 Z M10,12.5 V18.5 L15,15.5 Z M2.6,7.6 L19.4,3.2 L20,5.6 L3.2,10 Z";
        /// <summary>Barres de planning avec une flèche de sortie (MS Project / P6).</summary>
        /// <summary>Tableau avec en-tete et cases (nomenclatures Revit, 0.178.0).</summary>
        public const string Schedule = "M3,3 H21 V21 H3 Z M5,9 V11.5 H9 V9 Z M10.5,9 V11.5 H19 V9 Z M5,13 V15.5 H9 V13 Z M10.5,13 V15.5 H19 V13 Z M5,17 V19.5 H9 V17 Z M10.5,17 V19.5 H19 V17 Z";
        /// <summary>Crayon qui ecrit une ligne (ecrire les codes dans le modele, 0.179.0).</summary>
        public const string WriteCodes = "M15,3 L21,9 L10,20 L4,14 Z M3,15 L9,21 L2,22 Z M13,19.5 H21.5 V21.5 H13 Z";
        /// <summary>Livre ouvert avec des lignes (guide illustre, 0.180.0).</summary>
        public const string UserGuide = "M2,5 C5,4 8.5,4.3 11,6 V20 C8.5,18.5 5,18.2 2,19 Z M4,8.5 V9.7 C6,9.3 7.8,9.5 9,10.2 V9 C7.8,8.3 6,8.1 4,8.5 Z M4,11.8 V13 C6,12.6 7.8,12.8 9,13.5 V12.3 C7.8,11.6 6,11.4 4,11.8 Z M13,6 C15.5,4.3 19,4 22,5 V19 C19,18.2 15.5,18.5 13,20 Z M15,9 V10.2 C16.2,9.5 18,9.3 20,9.7 V8.5 C18,8.1 16.2,8.3 15,9 Z M15,12.3 V13.5 C16.2,12.8 18,12.6 20,13 V11.8 C18,11.4 16.2,11.6 15,12.3 Z";
        public const string MsProject = "M3,5 H11 V8 H3 Z M6,10.5 H15 V13.5 H6 Z M3,16 H10 V19 H3 Z M13,16.5 H18 V14 L22,17.5 L18,21 V18.5 H13 Z";
    }
}
