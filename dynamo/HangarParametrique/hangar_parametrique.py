# -*- coding: utf-8 -*-
"""
Hangar paramétrique - Revit 2026 / Dynamo 3.x (CPython3 ou PythonNet3)

Script embarqué dans HangarParametrique.dyn. Il s'exécute depuis Dynamo Player :
l'utilisateur ne voit qu'une petite fenêtre de saisie (WinForms), jamais le graphe.

Fonctionnement :
  1. Une fenêtre s'ouvre, pré-remplie avec les dernières valeurs utilisées.
  2. L'utilisateur modifie longueur, portée, hauteurs, entraxe des portiques, etc.
     Un aperçu (coupe + plan) se met à jour en direct.
  3. « Générer / Mettre à jour » : l'ancien hangar (repéré par le commentaire
     HANGAR_PARAMETRIQUE) est supprimé puis reconstruit avec les nouvelles cotes.
     « Supprimer le hangar » : retire le hangar du modèle.

Éléments créés : dalle, 2 longs pans, 2 pignons (profil à deux pentes),
toiture par extrusion à deux versants avec débord, portes (ouvertures) en
pignon et poteaux structurels aux portiques (si une famille est choisie).
"""

import clr
import os
import json
import math
import traceback

clr.AddReference('System')
clr.AddReference('System.Drawing')
clr.AddReference('System.Windows.Forms')
import System
import System.Drawing as SD
import System.Drawing.Drawing2D as D2D
import System.Windows.Forms as WF

clr.AddReference('RevitAPI')
import Autodesk.Revit.DB as DB
from Autodesk.Revit.DB.Structure import StructuralType, StructuralFramingUtils

clr.AddReference('RevitServices')
from RevitServices.Persistence import DocumentManager
from RevitServices.Transactions import TransactionManager

from System.Collections.Generic import List

doc = DocumentManager.Instance.CurrentDBDocument
uidoc = DocumentManager.Instance.CurrentUIDocument

TAG = "HANGAR_PARAMETRIQUE"
RP_NAME = "HANGAR_PARAMETRIQUE_PLAN"
NONE_LABEL = "(aucun)"

SETTINGS_DIR = os.path.join(os.environ.get('APPDATA', os.path.expanduser('~')), 'HangarParametrique')
SETTINGS_FILE = os.path.join(SETTINGS_DIR, 'parametres.json')

# --------------------------------------------------------------------------
# Paramètres numériques affichés dans la fenêtre : (clé, libellé, défaut)
# --------------------------------------------------------------------------
DIM_FIELDS = [
    ('longueur',   u"Longueur (m)",                40.0),
    ('largeur',    u"Largeur / portée (m)",        20.0),
    ('h_sabliere', u"Hauteur sablière (m)",         7.0),
    ('h_faitage',  u"Hauteur faîtage (m)",          9.0),
    ('entraxe',    u"Entraxe portiques (m)",        5.0),
    ('debord',     u"Débord de toiture (m)",        0.5),
]
DOOR_FIELDS = [
    ('porte_l',    u"Largeur porte (m)",            6.0),
    ('porte_h',    u"Hauteur porte (m)",            5.0),
]
POS_FIELDS = [
    ('origine_x',  u"Origine X (m)",                0.0),
    ('origine_y',  u"Origine Y (m)",                0.0),
]
DOOR_MODES = [u"Aucune", u"Pignon Ouest", u"Pignon Est", u"Les deux pignons"]
# Aspect du tablier des portes sectionnelles : (libellé, pas du motif en m)
DOOR_STYLES = [(u"Lisse", 0.0), (u"Ondulée (ondes 76 mm)", 0.076),
               (u"Nervurée (nervures 150 mm)", 0.150), (u"Rainurée par panneau (500 mm)", 0.500)]
DOOR_PREF = ["SECTION", "OVERHEAD", "GARAGE", "BASCUL", "ENROUL", "ROLLING", "INDUSTRI"]
NO_DOOR = u"(aucune famille de porte : simple ouverture)"
DEF_COL_PORTE = [225, 228, 230]
EVAC_MODES = [u"Gouttières pendantes", u"Chéneaux"]
CHEN_PREF = ["CHENEAU", "CHÉNEAU", "BOX", "CAISSON", "RECTANG", "CARR"]
LANT_PREF = ["LANTERN", "SKYLIGHT", "TOIT", "DOME", "DÔME", "EXUTOIRE", "LUCARNE", "VELUX", "ROOF"]
NO_LANT = u"(aucune famille de lanterneau trouvée)"
ACRO_MODES = [u"Sur les long-pans", u"Sur les 4 côtés (toiture masquée)"]
COUV_PREF = ["COUVERTINE", "COPING", "CHAPERON", "ACROT", "CAP"]
NO_COUV = u"(aucun type de relief de mur dans le projet)"
NO_PROF = u"(profil du type de relief)"
AUV_MODES = [u"Long-pan sud", u"Long-pan nord", u"Les deux long-pans", u"Pignons (au-dessus des portes)"]
BAND_MODES = [u"Rives (pignons)", u"Rives et égouts"]
BAND_PREF = ["BANDEAU", "RIVE", "FASCIA", "BARGE"]
NO_BAND = u"(aucun type de bordure de toit dans le projet)"
PASS_MODES = [u"Long-pan sud", u"Long-pan nord", u"Les deux long-pans"]
ESC_POS = [u"Escalier côté ouest", u"Escalier côté est"]
PASS_PREF = ["CAILLEBOTIS", "GRATING", "PASSERELLE", "METAL", "MÉTAL", "TOLE", "TÔLE", "ACIER", "STEEL"]
RAIL_PREF = ["GARDE", "INDUSTRI", "METAL", "MÉTAL", "ACIER", "STEEL", "GUARD", "1100", "1000", "900"]
STAIR_PREF = ["METAL", "MÉTAL", "ACIER", "STEEL", "INDUSTRI", "MONOLITH"]
NO_RAIL = u"(aucun type de garde-corps dans le projet)"
NO_STAIR = u"(type d'escalier par défaut)"
LVL_PASS = u"HANGAR - Passerelle"
PR_MODES = [u"Monopoutre", u"Bipoutre"]
RW_PREF = ["HEB300", "HEA300", "HEB 300", "HEA 300", "HEB280", "HEA280", "HEB", "HEA", "IPE300", "IPE", "W12"]
BRK_PREF = ["HEA200", "HEA 200", "HEB200", "HEA", "HEB", "IPE200", "IPE", "W8"]
PG_PREF = ["HEB400", "HEA400", "HEB 400", "HEA 400", "IPE400", "HEB", "HEA", "IPE", "W16"]
EC_PREF = ["UPN200", "UPN 200", "UPN", "HEA200", "HEA", "C200", "C8"]
CRANE_KW = ("PONT", "CRANE", "ROULANT", "PALAN", "HOIST")
NO_CRANE = u"(aucune : pont en profilés Revit)"
STRUCT_FIELDS = [
    ('panneaux',   u"Panneaux par ferme",           8.0),
]
TRUSS_KINDS = [u"Pratt", u"Howe", u"Warren", u"Portique (traverses)", u"Arc (ferme cintrée)",
               u"Âme pleine à inertie variable"]
PRS_H = ["h", "d", "H", "Height", "Hauteur", "Depth", "Hauteur de section", "Hauteur totale"]
ARC = {'on': False}     # toiture cintrée (ferme en arc) pour la génération en cours
ONDE_STYLES = [(u"Lisse", 0.0), (u"Ondulée (ondes 76 mm)", 0.076), (u"Nervurée (pas 250 mm)", 0.250),
               (u"Trapézoïdale (pas 333 mm)", 0.333), (u"Petites ondes (18 mm)", 0.018)]
ONDE_SENS = [u"Ondes dans la pente", u"Ondes parallèles à l'égout"]
APERCU_MODES = [u"Aucun", u"Axes de la structure", u"Volumes de la structure", u"Volumes de tout le hangar"]
PLAT_PREF = ["PLATINE", "BASE PLATE", "BASEPLATE", "PLAQUE", "PIED DE POTEAU", "COLUMN BASE"]
NO_PLAT = u"(aucune famille de platine : choisir une semelle rectangulaire)"
NO_JAR = u"(même profil que les traverses / membrures)"
PRCV_MODES = [u"Aucun", u"Travées d'extrémité", u"Extrémités + centre", u"Toutes les travées"]
CREATE_BARD = u"(créer : bardage bac acier)"
CREATE_ROOF = u"(créer : couverture bac acier)"
DEF_COL_BARD = [176, 184, 192]
DEF_COL_ROOF = [96, 104, 112]
DEF_COL_EAUX = [150, 156, 162]
DEF_COL_BETON = [190, 186, 178]
BRACE_BAYS = [u"Travées d'extrémité", u"Extrémités + centre", u"Toutes les travées"]
# --------------------------------------------------------------------------
# Version « Dynamo Player » : une entrée de graphe par réglage, dans cet ordre
# (IN[0], IN[1], ...). step None = interrupteur oui/non. build_dyn.py relit
# cette liste pour créer les curseurs du fichier HangarParametrique_Player.dyn.
# --------------------------------------------------------------------------
PLAYER_INPUTS = [
    # step 'sel:<Noeud>' = liste déroulante Revit (types chargés dans le projet) ;
    # step 'file' = chemin de fichier : charge une famille .rfa (prioritaire).
    ('sel_niveau',       u"Niveau",                                 None, None, None, 'sel:Levels'),
    ('sel_mur',          u"Type de maçonnerie (murs / soubassement)", None, None, None, 'sel:WallTypes'),
    ('sel_dalle',        u"Type de dalle",                          None, None, None, 'sel:FloorTypes'),
    ('largeur',          u"Portée transversale (m)",                20.0, 5.0, 60.0, 0.5),
    ('longueur',         u"Longueur (m)",                           40.0, 5.0, 150.0, 0.5),
    ('h_sabliere',       u"Hauteur des poteaux (m)",                7.0, 2.0, 20.0, 0.1),
    ('releve',           u"Relèvement du faîtage (m)",              2.0, 0.0, 10.0, 0.1),
    ('entraxe',          u"Entraxe des portiques (m)",              5.0, 2.0, 12.0, 0.1),
    ('debord',           u"Débord de toiture (m)",                  0.5, 0.0, 2.0, 0.05),
    ('nefs',             u"Nombre de nefs (hangar jumelé)",         1, 1, 6, 1),
    ('avec_poteaux',     u"Poteaux",                                True, None, None, None),
    ('sel_poteau',       u"Poteaux : type chargé",                  None, None, None, 'sel:StructuralColumnTypes'),
    ('rfa_poteau',       u"Poteaux : charger une famille (.rfa)",   "", None, None, 'file'),
    ('avec_fermes',      u"Fermes",                                 True, None, None, None),
    ('sel_ferme',        u"Fermes : type chargé",                   None, None, None, 'sel:StructuralFramingTypes'),
    ('rfa_ferme',        u"Fermes : charger une famille (.rfa)",    "", None, None, 'file'),
    ('treillis',         u"Treillis : 0 Pratt, 1 Howe, 2 Warren, 3 portique (traverses), 4 arc (ferme cintrée), 5 âme pleine à inertie variable", 0, 0, 5, 1),
    ('iv_h1',            u"Inertie variable : hauteur au poteau (m, 0 = auto portée/30)", 0.0, 0.0, 2.0, 0.01),
    ('iv_h2',            u"Inertie variable : hauteur au faîtage (m, 0 = auto portée/60)", 0.0, 0.0, 1.5, 0.01),
    ('iv_seg',           u"Inertie variable : tronçons par traverse", 6, 2, 12, 1),
    ('fermes_auto',      u"Fermes : types et panneaux automatiques selon la portée", False, None, None, None),
    ('avec_jarrets',     u"Jarrets (portique) / jambes de force (ferme)", True, None, None, None),
    ('jar_l',            u"Jarrets : longueur (m, 0 = auto portée/10)", 0.0, 0.0, 6.0, 0.05),
    ('jar_h',            u"Jarrets : hauteur au poteau (m, 0 = auto hauteur de traverse)", 0.0, 0.0, 2.0, 0.01),
    ('sel_jarret',       u"Jarrets : type chargé (vide = profil des traverses)", None, None, None, 'sel:StructuralFramingTypes'),
    ('avec_platines',    u"Platines de pied de poteau",             True, None, None, None),
    ('plat_ep',          u"Platines : épaisseur (mm)",              25, 10, 80, 1),
    ('plat_deb',         u"Platines : débord autour du poteau (mm)", 75, 20, 250, 5),
    ('txt_platine',      u"Platines : nom de la connexion ou du type (vide = automatique)", "", None, None, 'text'),
    ('apercu',           u"Aperçu 3D Dynamo : 0 aucun, 1 axes, 2 volumes structure, 3 tout", 2, 0, 3, 1),
    ('panneaux',         u"Panneaux par ferme",                     8, 2, 24, 2),
    ('avec_pannes',      u"Pannes",                                 True, None, None, None),
    ('sel_panne',        u"Pannes : type chargé",                   None, None, None, 'sel:StructuralFramingTypes'),
    ('rfa_panne',        u"Pannes : charger une famille (.rfa)",    "", None, None, 'file'),
    ('entraxe_pannes',   u"Entraxe des pannes (m)",                 1.5, 0.5, 4.0, 0.05),
    ('avec_cv',          u"Contreventements",                       True, None, None, None),
    ('sel_cv',           u"Contreventements : type chargé",         None, None, None, 'sel:StructuralFramingTypes'),
    ('rfa_cv',           u"Contreventements : charger une famille (.rfa)", "", None, None, 'file'),
    ('cv_travees',       u"Travées contreventées : 0 extrémités, 1 + centre, 2 toutes", 0, 0, 2, 1),
    ('cv_toiture',       u"Poutre au vent (toiture)",               True, None, None, None),
    ('cv_longpans',      u"Palées (long-pans)",                     True, None, None, None),
    ('avec_potelets',    u"Potelets de pignon",                     True, None, None, None),
    ('sel_potelet',      u"Potelets : type chargé",                 None, None, None, 'sel:StructuralColumnTypes'),
    ('rfa_potelet',      u"Potelets : charger une famille (.rfa)",  "", None, None, 'file'),
    ('entraxe_potelets', u"Entraxe des potelets (m)",               5.0, 2.0, 10.0, 0.1),
    ('avec_lisses',      u"Lisses de bardage",                      True, None, None, None),
    ('sel_lisse',        u"Lisses : type chargé",                   None, None, None, 'sel:StructuralFramingTypes'),
    ('rfa_lisse',        u"Lisses : charger une famille (.rfa)",    "", None, None, 'file'),
    ('entraxe_lisses',   u"Entraxe des lisses (m)",                 1.8, 0.8, 3.0, 0.05),
    ('door_mode',        u"Portes : 0 aucune, 1 ouest, 2 est, 3 les deux", 3, 0, 3, 1),
    ('porte_l',          u"Largeur de porte (m)",                   6.0, 1.0, 30.0, 0.1),
    ('porte_h',          u"Hauteur de porte (m)",                   5.0, 1.0, 15.0, 0.1),
    ('sel_porte',        u"Portes : type de porte chargé (famille de porte)", None, None, None, 'sel:FamilyTypes'),
    ('rfa_porte',        u"Portes : charger une famille de porte sectionnelle (.rfa)", "", None, None, 'file'),
    ('porte_style',      u"Portes : aspect 0 lisse, 1 ondulée, 2 nervurée, 3 rainurée", 1, 0, 3, 1),
    ('txt_col_porte',    u"Portes : couleur (#E1E4E6, 225,228,230 ou nom)", "", None, None, 'text'),
    ('bard_mode',        u"Bardage : 0 aucun, 1 bac acier créé, 2 type de mur choisi", 1, 0, 2, 1),
    ('sel_bardage',      u"Bardage : type de mur (si 2)",           None, None, None, 'sel:WallTypes'),
    ('txt_col_bardage',  u"Bardage : couleur (#B0B8C0, 176,184,192 ou nom : gris, anthracite, blanc…)", "", None, None, 'text'),
    ('soubassement',     u"Soubassement maçonné (m)",               1.0, 0.0, 3.0, 0.05),
    ('ep_bardage',       u"Épaisseur du bardage (mm)",              80.0, 20.0, 300.0, 5.0),
    ('onde_bardage',     u"Bardage : 0 lisse, 1 ondulé 76, 2 nervuré 250, 3 trapézoïdal 333, 4 petites ondes 18", 1, 0, 4, 1),
    ('roof_mode',        u"Couverture : 0 aucune, 1 bac acier créé, 2 type de toit du projet", 1, 0, 2, 1),
    ('txt_couverture',   u"Couverture : nom du type de toit (si 2, nom ou partie du nom)", "", None, None, 'text'),
    ('txt_col_couverture', u"Couverture : couleur (#606870, 96,104,112 ou nom)", "", None, None, 'text'),
    ('ep_couverture',    u"Épaisseur de couverture (mm)",           80.0, 20.0, 300.0, 5.0),
    ('onde_couverture',  u"Couverture : 0 lisse, 1 ondulée 76, 2 nervurée 250, 3 trapézoïdale 333, 4 petites ondes 18", 3, 0, 4, 1),
    ('onde_sens',        u"Couverture : 0 ondes dans la pente, 1 parallèles à l'égout", 0, 0, 1, 1),
    ('avec_eaux',        u"Gouttières et descentes",                True, None, None, None),
    ('txt_col_eaux',     u"Gouttières et descentes : couleur (#969CA2, 150,156,162 ou nom)", "", None, None, 'text'),
    ('txt_gouttiere',    u"Gouttière : nom du type Revit (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('evac_mode',        u"Évacuation en rive : 0 gouttières pendantes, 1 chéneaux", 0, 0, 1, 1),
    ('txt_cheneau',      u"Chéneaux : nom du type de gouttière caisson (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('txt_descente',     u"Descentes : nom du type de canalisation (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('descentes',        u"Descentes par long-pan",                 2, 1, 20, 1),
    ('desc_d',           u"Diamètre des descentes (mm)",            100.0, 40.0, 300.0, 5.0),
    ('origine_x',        u"Origine X (m)",                          0.0, -200.0, 200.0, 0.5),
    ('origine_y',        u"Origine Y (m)",                          0.0, -200.0, 200.0, 0.5),
    ('avec_acro',        u"Acrotères",                              False, None, None, None),
    ('acro_tour',        u"Acrotères : 0 long-pans, 1 les 4 côtés (toiture masquée)", 0, 0, 1, 1),
    ('acro_h',           u"Acrotères : hauteur au-dessus de la couverture (m)", 0.6, 0.2, 2.0, 0.05),
    ('acro_gap',         u"Acrotères : largeur réservée au chéneau (m)", 0.3, 0.0, 1.0, 0.05),
    ('avec_couv',        u"Couvertines",                            True, None, None, None),
    ('txt_couvertine',   u"Couvertines : nom du type de relief de mur (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('sel_couv',         u"Couvertines : profil chargé (famille de profil)", None, None, None, 'sel:FamilyTypes'),
    ('rfa_couv',         u"Couvertines : charger un profil (.rfa)", "", None, None, 'file'),
    ('avec_auvent',      u"Auvents",                                False, None, None, None),
    ('auv_cote',         u"Auvents : 0 sud, 1 nord, 2 les deux long-pans, 3 pignons", 0, 0, 3, 1),
    ('auv_h',            u"Auvents : hauteur sous auvent, côté mur (m)", 4.0, 2.2, 12.0, 0.1),
    ('auv_p',            u"Auvents : avancée (m)",                  2.0, 0.5, 6.0, 0.1),
    ('auv_pente',        u"Auvents : pente (°)",                    8, 0, 30, 1),
    ('auv_l',            u"Auvents : longueur (m, 0 = toute la façade)", 0.0, 0.0, 120.0, 0.5),
    ('avec_bandeau',     u"Bandeaux de rive",                       False, None, None, None),
    ('band_mode',        u"Bandeaux : 0 rives des pignons, 1 rives et égouts", 0, 0, 1, 1),
    ('txt_bandeau',      u"Bandeaux : nom du type de bordure de toit (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('avec_passerelle',  u"Passerelles et escaliers",               False, None, None, None),
    ('pass_cote',        u"Passerelles : 0 sud, 1 nord, 2 les deux long-pans", 0, 0, 2, 1),
    ('pass_h',           u"Passerelles : hauteur du plancher (m)",  3.5, 2.2, 12.0, 0.1),
    ('pass_w',           u"Passerelles : largeur (m)",              1.2, 0.6, 3.0, 0.05),
    ('pass_l',           u"Passerelles : longueur (m, 0 = toute la longueur)", 0.0, 0.0, 120.0, 0.5),
    ('esc_pos',          u"Escaliers : 0 côté ouest, 1 côté est",   0, 0, 1, 1),
    ('esc_w',            u"Escaliers : largeur de volée (m)",       1.0, 0.6, 2.0, 0.05),
    ('txt_plancher_pass', u"Passerelles : nom du type de sol (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('txt_garde_corps',  u"Garde-corps : nom du type (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('txt_escalier',     u"Escaliers : nom du type (nom ou partie ; vide = choix de la fenêtre)", "", None, None, 'text'),
    ('avec_pr',          u"Ponts roulants",                         False, None, None, None),
    ('pr_h',             u"Pont roulant : hauteur du dessus de rail (m)", 6.0, 2.5, 30.0, 0.05),
    ('pr_excent',        u"Pont roulant : axe poteau → axe poutre de roulement (m)", 0.6, 0.2, 2.0, 0.01),
    ('pr_type',          u"Pont roulant : 0 monopoutre, 1 bipoutre", 0, 0, 1, 1),
    ('pr_pos',           u"Pont roulant : position le long du hangar (%)", 50, 0, 100, 1),
    ('pr_emp',           u"Pont roulant : empattement des sommiers (m)", 2.5, 1.0, 6.0, 0.05),
    ('pr_rail',          u"Pont roulant : hauteur du rail (mm)",    50, 0, 150, 5),
    ('pr_cv',            u"Contreventement de roulement : 0 aucun, 1 extrémités, 2 + centre, 3 toutes", 1, 0, 3, 1),
    ('pr_frein',         u"Poutre de freinage (treillis horizontal au niveau du rail)", True, None, None, None),
    ('sel_rw',           u"Poutres de roulement : type chargé",     None, None, None, 'sel:StructuralFramingTypes'),
    ('sel_brk',          u"Corbeaux (consoles) : type chargé",      None, None, None, 'sel:StructuralFramingTypes'),
    ('sel_pg',           u"Poutre(s) du pont : type chargé",        None, None, None, 'sel:StructuralFramingTypes'),
    ('sel_ec',           u"Sommiers du pont : type chargé",         None, None, None, 'sel:StructuralFramingTypes'),
    ('rfa_pont',         u"Pont roulant : famille Revit complète (.rfa, facultatif)", "", None, None, 'file'),
    ('avec_lant',        u"Lanterneaux",                            True, None, None, None),
    ('sel_lant',         u"Lanterneaux : type chargé (fenêtre de toit)", None, None, None, 'sel:FamilyTypes'),
    ('rfa_lant',         u"Lanterneaux : charger une famille (.rfa)", "", None, None, 'file'),
    ('lant_l',           u"Lanterneaux : largeur (m, le long de l'égout)", 1.2, 0.5, 4.0, 0.05),
    ('lant_h',           u"Lanterneaux : longueur dans la pente (m)", 2.4, 0.5, 6.0, 0.05),
    ('lant_rangs',       u"Lanterneaux : rangées par versant",      1, 1, 3, 1),
    ('lant_pas',         u"Lanterneaux : une travée sur… (1 = toutes)", 1, 1, 4, 1),
    ('avec_fondations',  u"Fondations",                             True, None, None, None),
    ('sel_semelle',      u"Semelles : type chargé (famille de fondation)", None, None, None, 'sel:FamilyTypes'),
    ('rfa_semelle',      u"Semelles : charger une famille (.rfa)",  "", None, None, 'file'),
    ('fond_a',           u"Semelle sous poteau : côté (m)",         1.5, 0.5, 4.0, 0.05),
    ('fond_b',           u"Semelle sous potelet : côté (m)",        0.8, 0.4, 3.0, 0.05),
    ('fond_h',           u"Épaisseur des semelles (m)",             0.5, 0.2, 1.5, 0.05),
    ('fond_p',           u"Profondeur d'arase sous le niveau (m)",  0.3, 0.0, 1.5, 0.05),
    ('supprimer',        u"Supprimer le hangar (au lieu de générer)", False, None, None, None),
]
PLAYER_INT_KEYS = ('nefs', 'iv_seg', 'apercu', 'plat_ep', 'plat_deb', 'onde_bardage', 'onde_couverture', 'onde_sens', 'pr_cv', 'treillis', 'panneaux', 'cv_travees', 'door_mode', 'descentes', 'bard_mode', 'roof_mode',
                   'porte_style', 'evac_mode', 'lant_rangs', 'lant_pas', 'acro_tour',
                   'auv_cote', 'band_mode', 'pass_cote', 'esc_pos', 'pr_type', 'pr_pos', 'pr_rail')

FOOT_PREF = ["RECTANG", "SEMELLE", "FOOTING", "ISOL", "FONDATION"]
PIER_KW = ("BETON", "BÉTON", "CONCRETE")
NO_GUT = u"(aucun type de gouttière dans le projet)"
NO_PIPE = u"(aucun type de canalisation dans le projet)"
NO_FOOT = u"(aucune famille de semelle trouvée)"
POST_PREF = ["HEA200", "HEA 200", "IPE200", "IPE 200", "HEB200", "W8X31", "200"]
GIRT_PREF = ["UPN120", "UPN 120", "UPE120", "C120", "Z120", "IPE120", "IPE 120", "C6X8", "120"]
PURLIN_PREF = ["IPE140", "IPE 140", "C150", "Z150", "W6X9", "140", "150"]
BRACE_PREF = ["L80X80X8", "L 80X80X8", "L80", "CHS", "RD20", "L3X3", "80"]
LIB_TAG = u"[bibliothèque] "
COL_PREF = ["HEA300", "HEA 300", "HE300A", "W10X49", "300"]
TRUSS_PREF = ["IPE160", "IPE 160", "L100X100X10", "W6X15", "160", "100"]


# --------------------------------------------------------------------------
# Utilitaires Revit
# --------------------------------------------------------------------------
def m2ft(v):
    return DB.UnitUtils.ConvertToInternalUnits(float(v), DB.UnitTypeId.Meters)


def ft2m(v):
    return DB.UnitUtils.ConvertFromInternalUnits(float(v), DB.UnitTypeId.Meters)


def elem_name(e):
    for bip in (DB.BuiltInParameter.ALL_MODEL_TYPE_NAME, DB.BuiltInParameter.SYMBOL_NAME_PARAM):
        try:
            p = e.get_Parameter(bip)
            if p is not None and p.AsString():
                return p.AsString()
        except Exception:
            pass
    try:
        return e.Name
    except Exception:
        return DB.Element.Name.__get__(e)


def level_name(l):
    try:
        return l.Name
    except Exception:
        return DB.Element.Name.__get__(l)


def collect_levels():
    lv = list(DB.FilteredElementCollector(doc).OfClass(DB.Level).ToElements())
    lv.sort(key=lambda l: l.ProjectElevation)
    return lv


def collect_wall_types():
    res = [w for w in DB.FilteredElementCollector(doc).OfClass(DB.WallType).ToElements()
           if w.Kind == DB.WallKind.Basic]
    res.sort(key=elem_name)
    return res


def collect_floor_types():
    res = []
    for f in DB.FilteredElementCollector(doc).OfClass(DB.FloorType).ToElements():
        try:
            if f.IsFoundationSlab:
                continue
        except Exception:
            pass
        res.append(f)
    res.sort(key=elem_name)
    return res


def collect_roof_types():
    res = list(DB.FilteredElementCollector(doc).OfClass(DB.RoofType).ToElements())
    res.sort(key=elem_name)
    return res


def collect_column_symbols():
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_StructuralColumns)
               .OfClass(DB.FamilySymbol).ToElements())
    res.sort(key=lambda s: (s.FamilyName, elem_name(s)))
    return res


def collect_foundation_symbols():
    """Types de fondations isolées (familles posées sur un niveau)."""
    res = []
    for sy in (DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_StructuralFoundation)
               .OfClass(DB.FamilySymbol).ToElements()):
        try:
            if sy.Family.FamilyPlacementType == DB.FamilyPlacementType.OneLevelBased:
                res.append(sy)
        except Exception:
            pass
    res.sort(key=lambda s: (s.FamilyName, elem_name(s)))
    return res


def is_sectional(label):
    """Nom évoquant une porte de hangar (sectionnelle, basculante...)."""
    t = (u"%s" % label).upper().replace(' ', '')
    return any(k in t for k in DOOR_PREF)


def collect_door_symbols():
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_Doors)
               .OfClass(DB.FamilySymbol).ToElements())
    names = [symbol_label(x) for x in res]
    # portes sectionnelles / industrielles en tête de liste
    def rank(sy):
        n = symbol_label(sy).upper()
        return (0 if any(k in n for k in DOOR_PREF) else 1, n)
    res.sort(key=rank)
    return res


def collect_sweep_types():
    """Types de relief de mur (Murs > Relief) : support des couvertines."""
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_Cornices)
               .WhereElementIsElementType().ToElements())
    res.sort(key=lambda t: (0 if any(k in elem_name(t).upper() for k in COUV_PREF) else 1, elem_name(t)))
    return res


def collect_profile_symbols():
    """Familles de profil (couvertine / chaperon en tête)."""
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_ProfileFamilies)
               .OfClass(DB.FamilySymbol).ToElements())
    res.sort(key=lambda sy: (0 if any(k in symbol_label(sy).upper() for k in COUV_PREF) else 1,
                             symbol_label(sy)))
    return res


def roof_thickness(rt, default):
    try:
        cs = rt.GetCompoundStructure()
        if cs is not None and cs.GetWidth() > 1e-6:
            return cs.GetWidth()
    except Exception:
        pass
    return default


def collect_skylight_symbols():
    """Types de fenêtres (lanterneaux / fenêtres de toit en tête)."""
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_Windows)
               .OfClass(DB.FamilySymbol).ToElements())

    def rank(sy):
        n = symbol_label(sy).upper()
        return (0 if any(k in n for k in LANT_PREF) else 1, n)
    res.sort(key=rank)
    return res


def is_skylight(label):
    t = (u"%s" % label).upper()
    return any(k in t for k in LANT_PREF)


def collect_crane_symbols():
    """Familles de pont roulant / palan déjà chargées (toutes catégories utiles)."""
    res = []
    for bic in (DB.BuiltInCategory.OST_SpecialityEquipment, DB.BuiltInCategory.OST_GenericModel,
                DB.BuiltInCategory.OST_MechanicalEquipment, DB.BuiltInCategory.OST_StructuralFraming):
        try:
            for sy in DB.FilteredElementCollector(doc).OfCategory(bic).OfClass(DB.FamilySymbol).ToElements():
                if any(k in symbol_label(sy).upper() for k in CRANE_KW):
                    res.append(sy)
        except Exception:
            pass
    return res


def collect_railing_types():
    try:
        from Autodesk.Revit.DB.Architecture import RailingType
        res = list(DB.FilteredElementCollector(doc).OfClass(RailingType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: (0 if any(k in elem_name(t).upper() for k in RAIL_PREF) else 1, elem_name(t)))
    return res


def collect_stairs_types():
    try:
        from Autodesk.Revit.DB.Architecture import StairsType
        res = list(DB.FilteredElementCollector(doc).OfClass(StairsType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: (0 if any(k in elem_name(t).upper() for k in STAIR_PREF) else 1, elem_name(t)))
    return res


def stair_rules(stype):
    """(hauteur de marche maxi, giron mini) en pieds, lus sur le type d'escalier."""
    riser, tread = m2ft(0.18), m2ft(0.28)
    if stype is None:
        try:
            stype = doc.GetElement(doc.GetDefaultElementTypeId(DB.ElementTypeGroup.StairsType))
        except Exception:
            stype = None
    if stype is not None:
        for nm, which in (('STAIRS_ATTR_MAX_RISER_HEIGHT', 0), ('STAIRS_ATTR_MINIMUM_TREAD_DEPTH', 1)):
            try:
                prm = stype.get_Parameter(getattr(DB.BuiltInParameter, nm))
                if prm is not None and prm.AsDouble() > 1e-3:
                    if which == 0:
                        riser = prm.AsDouble()
                    else:
                        tread = prm.AsDouble()
            except Exception:
                pass
    return riser, tread


def failure_preprocessor():
    """Préprocesseur d'échecs : supprime les avertissements à la validation."""
    import uuid

    def pre(self, fa):
        try:
            for f in list(fa.GetFailureMessages()):
                if f.GetSeverity() == DB.FailureSeverity.Warning:
                    fa.DeleteWarning(f)
        except Exception:
            pass
        return DB.FailureProcessingResult.Continue
    cls = type('HangarFP', (DB.IFailuresPreprocessor,),
               {'__namespace__': 'HangarFP_' + uuid.uuid4().hex[:10], 'PreprocessFailures': pre})
    return cls()


def build_stairs(jobs, log):
    """Escaliers Revit (hors transaction Dynamo : StairsEditScope l'exige)."""
    from Autodesk.Revit.DB.Architecture import StairsRun, StairsRunJustification, Railing, \
        RailingPlacementPosition
    nb = 0
    for jb in jobs:
        t = None
        try:
            scope = DB.StairsEditScope(doc, u"Hangar - escalier")
            sid = scope.Start(jb['base'].Id, jb['top'].Id)
            t = DB.Transaction(doc, u"Hangar - volée d'escalier")
            t.Start()
            run = StairsRun.CreateStraightRun(doc, sid, DB.Line.CreateBound(jb['p0'], jb['p1']),
                                              StairsRunJustification.Center)
            try:
                run.ActualRunWidth = jb['w']
            except Exception:
                pass
            t.Commit()
            t = None
            try:
                scope.Commit(failure_preprocessor())
            except Exception:
                scope.Commit(None)
            t = DB.Transaction(doc, u"Hangar - escalier : type et garde-corps")
            t.Start()
            stairs = doc.GetElement(sid)
            if jb.get('type') is not None:
                try:
                    stairs.ChangeTypeId(jb['type'].Id)
                except Exception:
                    pass
            tag_element(stairs)
            if jb.get('rail') is not None:
                try:
                    for rid in Railing.Create(doc, sid, jb['rail'].Id, RailingPlacementPosition.Treads):
                        tag_element(doc.GetElement(rid))
                except Exception as ex:
                    log.append(u"Garde-corps d'escalier non créé : {0}".format(ex))
            t.Commit()
            t = None
            nb += 1
        except Exception as ex:
            if t is not None:
                try:
                    t.RollBack()
                except Exception:
                    pass
            log.append(u"Escalier {0} non créé : {1}".format(jb.get('side', u''), ex))
    if jobs:
        log.append(u"Escaliers : {0} (volée droite de {1:g} m, {2} marches)".format(
            nb, round(ft2m(jobs[0]['len']), 2), jobs[0]['nr']))


def collect_fascia_types():
    try:
        from Autodesk.Revit.DB.Architecture import FasciaType
        res = list(DB.FilteredElementCollector(doc).OfClass(FasciaType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: (0 if any(k in elem_name(t).upper() for k in BAND_PREF) else 1, elem_name(t)))
    return res


def roof_rake_refs(roof, x_list, yc, tol=0.05):
    """Arêtes supérieures de rive (dans les plans x = cste, en pente) de la
    toiture : {x: [réf. versant sud, réf. versant nord]}."""
    opt = DB.Options()
    opt.ComputeReferences = True
    best = {}
    for obj in roof.get_Geometry(opt):
        try:
            edges = obj.Edges
        except Exception:
            edges = None
        if edges is None:
            continue
        for e in edges:
            try:
                c = e.AsCurve()
                p, q = c.GetEndPoint(0), c.GetEndPoint(1)
            except Exception:
                continue
            if abs(p.X - q.X) > tol or abs(p.Y - q.Y) < tol or e.Reference is None:
                continue
            for xv in x_list:
                if abs(p.X - xv) < tol:
                    k = (xv, (p.Y + q.Y) / 2.0 > yc)
                    zm = (p.Z + q.Z) / 2.0
                    if k not in best or zm > best[k][0]:
                        best[k] = (zm, e.Reference)
    out = {}
    for (xv, north), (zm, rf) in best.items():
        out.setdefault(xv, []).append((north, rf))
    return dict((xv, [rf for _n, rf in sorted(lst, key=lambda t: t[0])]) for xv, lst in out.items())


def collect_gutter_types():
    try:
        from Autodesk.Revit.DB.Architecture import GutterType
        res = list(DB.FilteredElementCollector(doc).OfClass(GutterType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: elem_name(t))
    return res


def collect_pipe_types():
    try:
        from Autodesk.Revit.DB.Plumbing import PipeType
        res = list(DB.FilteredElementCollector(doc).OfClass(PipeType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: elem_name(t))
    return res


def pick_pipe_system():
    """Type de réseau de canalisation : eaux pluviales de préférence."""
    try:
        from Autodesk.Revit.DB.Plumbing import PipingSystemType
        systems = list(DB.FilteredElementCollector(doc).OfClass(PipingSystemType).ToElements())
    except Exception:
        return None
    if not systems:
        return None
    names = [elem_name(x) for x in systems]
    i = pick_preferred(names, ["PLUVI", "STORM", "RAIN", "EP", "EAUX", "SANITA", "SANITARY"])
    return systems[max(0, i)]


def set_double(el, names, val, bips=()):
    """Affecte une longueur au premier paramètre modifiable trouvé."""
    for bip in bips:
        try:
            p = el.get_Parameter(bip)
            if p is not None and not p.IsReadOnly:
                p.Set(val)
                return True
        except Exception:
            pass
    for nm in names:
        try:
            p = el.LookupParameter(nm)
            if p is not None and not p.IsReadOnly and p.StorageType == DB.StorageType.Double:
                p.Set(val)
                return True
        except Exception:
            pass
    return False


def sized_type(sym, name, dims):
    """Type dupliqué « name » de la famille de sym, avec les dimensions
    dims = [(noms possibles, valeur[, paramètres intégrés])].
    Renvoie (type, toutes cotes appliquées ?)."""
    for x in family_symbols(sym.Family):
        if elem_name(x) == name:
            return x, True
    try:
        new = sym.Duplicate(name)
    except Exception:
        return sym, False
    ok = True
    for item in dims:
        names, val = item[0], item[1]
        bips = item[2] if len(item) > 2 else ()
        ok = set_double(new, names, val, bips) and ok
    return new, ok


DOOR_W = ["Width", "Largeur", "Largeur de la porte", "Largeur brute", "Rough Width"]
DOOR_H = ["Height", "Hauteur", "Hauteur de la porte", "Hauteur brute", "Rough Height"]


def patterned_material(name, rgb, spacing, angle=0.0, mat=None):
    """Matériau coloré avec, si spacing > 0, un motif de surface de lignes
    parallèles (aspect ondulé / nervuré) ; angle en degrés (0 = horizontal)."""
    if mat is None:
        mat = get_material(name, rgb)
    if rgb is None:
        try:
            c_ = mat.Color
            rgb = [c_.Red, c_.Green, c_.Blue]
        except Exception:
            rgb = [160, 160, 160]
    try:
        if spacing > 1e-6:
            pname = u"Hangar - lignes {0:.0f} mm{1}".format(spacing * 1000.0, u" {0:.0f}°".format(angle) if angle else u"")
            fpe = None
            for f in DB.FilteredElementCollector(doc).OfClass(DB.FillPatternElement).ToElements():
                if f.Name == pname:
                    fpe = f
                    break
            if fpe is None:
                fp = DB.FillPattern(pname, DB.FillPatternTarget.Model,
                                    DB.FillPatternHostOrientation.ToHost, math.radians(angle), m2ft(spacing))
                fpe = DB.FillPatternElement.Create(doc, fp)
            mat.SurfaceForegroundPatternId = fpe.Id
            r, g, b = [max(0, int(c) - 70) for c in rgb]
            mat.SurfaceForegroundPatternColor = DB.Color(System.Byte(r), System.Byte(g), System.Byte(b))
        else:
            mat.SurfaceForegroundPatternId = DB.ElementId.InvalidElementId
    except Exception:
        pass
    return mat


def corrugated_type(t, cls, spacing, angle, rgb=None):
    """Type de mur / toit existant -> copie « … - ondes N mm » dont la couche
    extérieure porte un matériau à motif d'ondes (copie du matériau d'origine)."""
    if spacing <= 1e-6 or t is None:
        return t
    tag = u" - ondes {0:.0f} mm".format(spacing * 1000.0)
    name = elem_name(t) + tag
    for e in DB.FilteredElementCollector(doc).OfClass(cls).ToElements():
        if elem_name(e) == name:
            t2 = e
            break
    else:
        t2 = t.Duplicate(name)
    cs = t2.GetCompoundStructure()
    if cs is None:
        return t
    idx = 0
    try:
        idx = cs.GetFirstCoreLayerIndex() if cs.LayerCount == 1 else 0
    except Exception:
        idx = 0
    try:
        mid = cs.GetMaterialId(idx)
        src = doc.GetElement(mid) if mid != DB.ElementId.InvalidElementId else None
        mname = (src.Name if src is not None else u"Hangar - acier") + tag
        mat = None
        for m in DB.FilteredElementCollector(doc).OfClass(DB.Material).ToElements():
            if m.Name == mname:
                mat = m
                break
        if mat is None:
            mat = doc.GetElement(src.Duplicate(mname).Id) if src is not None else get_material(mname, rgb or [160, 160, 160])
        mat = patterned_material(mname, None, spacing, angle, mat)
        cs.SetMaterialId(idx, mat.Id)
        t2.SetCompoundStructure(cs)
    except Exception:
        return t
    return t2


def collect_connection_types():
    """Types de connexions acier (platines) disponibles dans le projet."""
    try:
        from Autodesk.Revit.DB.Structure import StructuralConnectionHandlerType
        res = list(DB.FilteredElementCollector(doc).OfClass(StructuralConnectionHandlerType).ToElements())
    except Exception:
        res = []
    res.sort(key=lambda t: (0 if any(k in elem_name(t).upper() for k in PLAT_PREF) else 1, elem_name(t)))
    return res


def preview_geometry(mode, limit=4000):
    """Géométrie Dynamo des éléments du hangar, pour l'aperçu 3D de Dynamo.
    mode 1 : axes de la structure ; 2 : volumes de la structure ; 3 : tout."""
    if not mode:
        return []
    try:
        clr.AddReference('RevitNodes')
        from Revit.GeometryConversion import RevitToProtoCurve, RevitToProtoSolid

        def conv_c(c):
            return RevitToProtoCurve.ToProtoType(c, True, None)

        def conv_s(so):
            return RevitToProtoSolid.ToProtoType(so, True)
    except Exception:
        return []
    struct = set(int(b) for b in (DB.BuiltInCategory.OST_StructuralFraming, DB.BuiltInCategory.OST_StructuralColumns,
                                  DB.BuiltInCategory.OST_StructuralFoundation,
                                  DB.BuiltInCategory.OST_StructConnections))
    out = []
    opt = DB.Options()
    opt.DetailLevel = DB.ViewDetailLevel.Fine

    def solids(geo, acc):
        for g in geo:
            if isinstance(g, DB.Solid):
                if g.Volume > 1e-9:
                    acc.append(g)
            elif isinstance(g, DB.GeometryInstance):
                solids(g.GetInstanceGeometry(), acc)
        return acc
    for eid in find_existing_ids():
        if len(out) >= limit:
            break
        el = doc.GetElement(eid)
        if el is None or el.Category is None:
            continue
        is_struct = el.Category.Id.IntegerValue in struct
        if mode < 3 and not is_struct:
            continue
        try:
            if mode == 1:
                loc = el.Location
                if isinstance(loc, DB.LocationCurve):
                    out.append(conv_c(loc.Curve))
                elif isinstance(loc, DB.LocationPoint):
                    bb = el.get_BoundingBox(None)
                    if bb is not None and bb.Max.Z - bb.Min.Z > 1e-3:
                        pp = loc.Point
                        out.append(conv_c(DB.Line.CreateBound(DB.XYZ(pp.X, pp.Y, bb.Min.Z),
                                                              DB.XYZ(pp.X, pp.Y, bb.Max.Z))))
            else:
                geo = el.get_Geometry(opt)
                if geo is not None:
                    for so in solids(geo, []):
                        out.append(conv_s(so))
        except Exception:
            continue
    return out


def auto_member_type(sym, target):
    """Type de la même famille que sym dont la hauteur de section est la plus
    petite >= target (sinon la plus grande)."""
    if sym is None:
        return None
    cands = []
    for x in family_symbols(sym.Family):
        h = section_height(x, 0.0)
        if h > 1e-6:
            cands.append((h, x))
    if not cands:
        return sym
    cands.sort(key=lambda t: t[0])
    for h, x in cands:
        if h >= target - 1e-6:
            return x
    return cands[-1][1]


def set_door_material(dtype, mat):
    """Affecte le matériau aux paramètres « matériau » du type de porte :
    ceux du tablier / panneau en priorité, sinon tous."""
    params = []
    for prm in dtype.Parameters:
        try:
            if prm.StorageType != DB.StorageType.ElementId or prm.IsReadOnly:
                continue
            nm = prm.Definition.Name.lower()
            if "mat" in nm:
                params.append((nm, prm))
        except Exception:
            pass
    keys = ("panneau", "panel", "tablier", "porte", "door", "leaf", "vantail", "lame")
    chosen = [prm for nm, prm in params if any(k in nm for k in keys)] or [prm for nm, prm in params]
    for prm in chosen:
        try:
            prm.Set(mat.Id)
        except Exception:
            pass
    return len(chosen)


FOOT_W = ["Width", "Largeur", "Largeur de la fondation", "b", "B"]
FOOT_L = ["Length", "Longueur", "Longueur de la fondation", "a", "A"]
FOOT_T = ["Foundation Thickness", "Épaisseur de la fondation", "Epaisseur de la fondation",
          "Épaisseur", "Epaisseur", "Thickness", "h", "H", "Hauteur"]
PIER_B = ["b", "Width", "Largeur", "B"]
PIER_H = ["h", "Depth", "Profondeur", "Hauteur de section", "H"]


def find_pier_entry(col_symbols, lib_cols):
    """Famille de poteau béton rectangulaire (chargée ou en bibliothèque)."""
    def is_concrete(txt):
        t = txt.upper()
        return any(k in t for k in PIER_KW)
    for sy in col_symbols:
        if is_concrete(sy.FamilyName) or is_concrete(elem_name(sy)):
            return ('sym', sy, symbol_label(sy))
    cands = [f for f in lib_cols if is_concrete(f)]
    if cands:
        i = pick_preferred([os.path.basename(f) for f in cands], ["RECTANG", "CARR", "SQUARE"])
        return ('file', cands[max(0, i)], LIB_TAG + os.path.basename(cands[max(0, i)]))
    return None


def symbol_label(s):
    return u"{0} : {1}".format(s.FamilyName, elem_name(s))


def tag_element(el):
    try:
        p = el.get_Parameter(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        if p is not None and not p.IsReadOnly:
            p.Set(TAG)
    except Exception:
        pass


def find_existing_ids():
    ids = []
    try:
        pid = DB.ElementId(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        rule = DB.ParameterFilterRuleFactory.CreateEqualsRule(pid, TAG)
        flt = DB.ElementParameterFilter(rule)
        for e in DB.FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(flt):
            ids.append(e.Id)
    except Exception:
        for e in DB.FilteredElementCollector(doc).WhereElementIsNotElementType():
            try:
                p = e.get_Parameter(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
                if p is not None and p.AsString() == TAG:
                    ids.append(e.Id)
            except Exception:
                pass
    for rp in DB.FilteredElementCollector(doc).OfClass(DB.ReferencePlane).ToElements():
        try:
            if rp.Name.startswith(RP_NAME):
                ids.append(rp.Id)
        except Exception:
            pass
    for lv in DB.FilteredElementCollector(doc).OfClass(DB.Level).ToElements():
        try:
            if lv.Name.startswith(LVL_PASS):
                ids.append(lv.Id)
        except Exception:
            pass
    return ids


def delete_existing():
    n = 0
    for eid in find_existing_ids():
        if doc.GetElement(eid) is None:
            continue  # déjà supprimé par dépendance
        try:
            doc.Delete(eid)
            n += 1
        except Exception:
            pass
    return n


def plan_view_for_refplane():
    v = None
    try:
        v = uidoc.ActiveView if uidoc is not None else doc.ActiveView
    except Exception:
        v = None
    if v is not None and not v.IsTemplate:
        return v
    for pv in DB.FilteredElementCollector(doc).OfClass(DB.ViewPlan).ToElements():
        if not pv.IsTemplate:
            return pv
    return None


def curve_list(points, closed=True):
    lst = List[DB.Curve]()
    n = len(points)
    rng = n if closed else n - 1
    for i in range(rng):
        lst.Add(DB.Line.CreateBound(points[i], points[(i + 1) % n]))
    return lst


# --------------------------------------------------------------------------
# Familles de structure : poteaux et barres de ferme
# --------------------------------------------------------------------------
def collect_framing_symbols():
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_StructuralFraming)
               .OfClass(DB.FamilySymbol).ToElements())
    res.sort(key=lambda s: (s.FamilyName, elem_name(s)))
    return res


def library_rfa():
    """Cherche dans la bibliothèque Revit les familles de poteaux et d'ossature."""
    roots = []
    try:
        for kv in doc.Application.GetLibraryPaths():
            roots.append(str(kv.Value))
    except Exception:
        pass
    for r in (r"C:\ProgramData\Autodesk\RVT 2026\Libraries",):
        if r not in roots:
            roots.append(r)
    col_kw = ("poteaux porteurs", "structural columns", "poteaux")
    frm_kw = ("ossature", "structural framing", "charpente")
    fnd_kw = ("fondation", "structural foundation", "foundation")
    prof_kw = ("profils", "profiles")
    prof_name_kw = ("couvertine", "coping", "chaperon", "acrot")
    profs = []
    win_kw = ("fenêtres", "fenetres", "windows")
    win_name_kw = ("toit", "skylight", "lanterneau", "dome", "dôme", "exutoire", "lucarne", "velux", "roof")
    wins = []
    door_kw = ("portes", "doors")
    door_name_kw = ("section", "overhead", "garage", "bascul", "enroul", "rolling", "industri")
    cols, frms, fnds, drs, seen, visited = [], [], [], [], set(), 0
    for root in roots:
        if not root or not os.path.isdir(root):
            continue
        for dirpath, dirs, files in os.walk(root):
            visited += len(files)
            if visited > 30000:
                break
            low = dirpath.lower()
            for f in files:
                if not f.lower().endswith('.rfa'):
                    continue
                full = os.path.join(dirpath, f)
                if full in seen:
                    continue
                seen.add(full)
                if any(k in low for k in prof_kw) and any(k in f.lower() for k in prof_name_kw):
                    profs.append(full)
                elif any(k in low for k in win_kw):
                    if any(k in f.lower() for k in win_name_kw):
                        wins.append(full)
                elif any(k in low for k in door_kw):
                    if any(k in f.lower() for k in door_name_kw):
                        drs.append(full)
                elif any(k in low for k in fnd_kw):
                    fnds.append(full)
                elif any(k in low for k in col_kw):
                    cols.append(full)
                elif any(k in low for k in frm_kw):
                    frms.append(full)
    key = lambda p: os.path.basename(p).lower()
    library_rfa.foundations = sorted(fnds, key=key)[:80]
    library_rfa.doors = sorted(drs, key=key)[:80]
    library_rfa.skylights = sorted(wins, key=key)[:80]
    library_rfa.profiles = sorted(profs, key=key)[:80]
    return sorted(cols, key=key)[:80], sorted(frms, key=key)[:80]


def find_family(name):
    for f in DB.FilteredElementCollector(doc).OfClass(DB.Family).ToElements():
        if f.Name == name:
            return f
    return None


def family_symbols(fam):
    if fam is None:
        return []
    return [doc.GetElement(i) for i in fam.GetFamilySymbolIds()]


def pick_preferred(names, prefs):
    norm = [n.upper().replace(' ', '') for n in names]
    for p in prefs:
        pp = p.upper().replace(' ', '')
        for i, n in enumerate(norm):
            if pp in n:
                return i
    return 0 if names else -1


def catalog_types(rfa_path):
    """Noms de types du catalogue (.txt) associé à une famille, s'il existe."""
    cat = os.path.splitext(rfa_path)[0] + '.txt'
    if not os.path.isfile(cat):
        return []
    with open(cat, 'rb') as f:
        raw = f.read()
    txt = None
    for enc in ('utf-16', 'utf-8-sig', 'latin-1'):
        try:
            txt = raw.decode(enc)
            if ',' in txt:
                break
        except Exception:
            continue
    if not txt:
        return []
    names = []
    for line in txt.splitlines()[1:]:
        line = line.strip()
        if line:
            names.append(line.split(',')[0].strip().strip('"'))
    return names


def load_family_symbol(path, prefs):
    """Charge une famille .rfa (si besoin) et renvoie un de ses types."""
    name = os.path.splitext(os.path.basename(path))[0]
    fam = find_family(name)
    if fam is None:
        try:
            doc.LoadFamily(path)
        except Exception:
            pass
        fam = find_family(name)
    syms = family_symbols(fam)
    if not syms:
        types = catalog_types(path)
        if types:
            i = pick_preferred(types, prefs)
            try:
                doc.LoadFamilySymbol(path, types[i])
            except Exception:
                pass
            fam = find_family(name)
            syms = family_symbols(fam)
    if not syms:
        return None
    i = pick_preferred([elem_name(x) for x in syms], prefs)
    return syms[i]


def resolve_entry(entry, prefs):
    if entry is None or entry[0] == 'none':
        return None
    if entry[0] == 'sym':
        return entry[1]
    return load_family_symbol(entry[1], prefs)


def arc_geom(W, He, Hr):
    """Cercle passant par les deux appuis (0, He), (W, He) et la clé (W/2, Hr) :
    (abscisse du centre, rayon, altitude du centre)."""
    c = W / 2.0
    f = max(Hr - He, 1e-6)
    R = (c * c + f * f) / (2.0 * f)
    return c, R, Hr - R


def arc_z(y, W, He, Hr, off=0.0):
    """Altitude de l'arc (ou de l'arc concentrique décalé de off) en y."""
    c, R, zc = arc_geom(W, He, Hr)
    r = R + off
    d = y - c
    return zc + math.sqrt(max(r * r - d * d, 0.0))


def arc_angle(y, W, He, Hr):
    """Pente signée de la tangente à l'arc en y (positive côté y < W/2)."""
    c, R, zc = arc_geom(W, He, Hr)
    d = y - c
    return math.atan2(-d, math.sqrt(max(R * R - d * d, 1e-9)))


def truss_members(W, He, Hr, npan, kind):
    """Barres d'une ferme triangulaire dans le plan (y, z), y de 0 à W.
    Renvoie une liste ((y1, z1), (y2, z2), rôle) ; rôle = 'membrure' ou 'treillis'."""
    yc = W / 2.0
    slope = (Hr - He) / yc
    arc = kind == 4 and Hr - He > 1e-6

    def top(y):
        if arc:
            return arc_z(y, W, He, Hr)
        return He + slope * (yc - abs(y - yc))

    npan = max(2, int(npan))
    if npan % 2:
        npan += 1
    ys = [W * k / float(npan) for k in range(npan + 1)]
    mid = npan // 2
    if kind in (3, 5):
        # Portique : deux traverses (poutres) seulement ; les pannes sont
        # posées directement dessus.
        if Hr - He < 1e-6:
            return [((0.0, He), (W, He), 'membrure')]
        return [((0.0, He), (yc, Hr), 'membrure'), ((yc, Hr), (W, He), 'membrure')]
    if arc:
        # Ferme en arc (bowstring) : membrure supérieure cintrée, en segments
        # entre nœuds sur l'arc ; tirant (entrait) droit ; treillis Pratt.
        npan = max(4, int(npan))
        if npan % 2:
            npan += 1
        ys = [W * k / float(npan) for k in range(npan + 1)]
        bars = [((0.0, He), (W, He), 'membrure')]
        for k in range(npan):
            bars.append(((ys[k], top(ys[k])), (ys[k + 1], top(ys[k + 1])), 'membrure'))
        for k in range(1, npan):
            bars.append(((ys[k], He), (ys[k], top(ys[k])), 'treillis'))
        mid = npan // 2
        for k in range(1, npan - 1):
            a, b = ys[k], ys[k + 1]
            if k < mid:
                bars.append(((a, top(a)), (b, He), 'treillis'))
            else:
                bars.append(((a, He), (b, top(b)), 'treillis'))
        return bars
    bars = [((0.0, He), (W, He), 'membrure'),
            ((0.0, He), (yc, Hr), 'membrure'),
            ((yc, Hr), (W, He), 'membrure')]
    # Montants (sauf Warren) ; pas aux appuis où la hauteur est nulle
    if kind != 2:
        for k in range(1, npan):
            bars.append(((ys[k], He), (ys[k], top(ys[k])), 'treillis'))
    # Diagonales
    for k in range(npan):
        left = k < mid
        a, b = ys[k], ys[k + 1]
        if kind == 2:      # Warren : alternées
            if k % 2 == 0:
                d = ((a, He), (b, top(b)))
            else:
                d = ((a, top(a)), (b, He))
        elif kind == 0:    # Pratt : diagonales descendant vers le centre
            d = ((a, top(a)), (b, He)) if left else ((a, He), (b, top(b)))
        else:              # Howe : diagonales montant vers le centre
            d = ((a, He), (b, top(b))) if left else ((a, top(a)), (b, He))
        (y1, z1), (y2, z2) = d
        if abs(z1 - z2) > 1e-6 or abs(y1 - y2) > 1e-6:
            if abs(z1 - He) < 1e-6 and abs(z2 - He) < 1e-6:
                continue   # se confond avec l'entrait
            bars.append((d[0], d[1], 'treillis'))
    return bars


def purlin_positions(W, He, Hr, spacing, ridge_off=0.0):
    """Positions (y, z) des pannes sur la ligne d'appui des fermes : sablière,
    intermédiaires régulières (entraxe <= spacing) et faîtières.
    Avec ridge_off > 0 (et une pente), deux pannes faîtières jumelles sont
    posées de part et d'autre du faîtage, à ridge_off (en plan) de l'axe,
    chacune sur son versant ; sinon une seule panne au faîtage."""
    yc = W / 2.0
    rise = Hr - He
    if ARC['on'] and rise > 1e-6:
        # pannes régulières le long de l'arc (entraxe mesuré sur l'arc)
        c, R, zc = arc_geom(W, He, Hr)
        phi = math.asin(min(1.0, c / R))
        n = max(2, int(math.ceil(2.0 * R * phi / max(spacing, 0.1) - 1e-9)))
        out = []
        for j in range(n + 1):
            f_ = -phi + 2.0 * phi * j / float(n)
            out.append((c + R * math.sin(f_), zc + R * math.cos(f_)))
        return out
    slope_len = math.hypot(yc, rise)
    twin = ridge_off > 0 and rise > 1e-6 and ridge_off < yc * 0.5
    y_top = yc - ridge_off if twin else yc        # dernière panne du versant gauche
    n = max(1, int(math.ceil((slope_len * y_top / yc) / max(spacing, 0.1) - 1e-9)))
    left = []
    for j in range(n + 1):
        t = j / float(n)
        y = y_top * t
        left.append((y, He + rise * y / yc))
    if twin:
        right = [(W - y, z) for (y, z) in reversed(left)]
    else:
        right = [(W - y, z) for (y, z) in reversed(left[:-1])]
    return left + right


def gable_post_positions(W, spacing, door_w=0.0, clear=0.0):
    """Abscisses (le long du pignon, 0..W) des potelets de pignon : répartis
    régulièrement (entraxe <= spacing). S'il y a une porte centrée de largeur
    door_w, les potelets qui tomberaient dans la baie sont remplacés par deux
    potelets d'encadrement. clear = distance mini aux angles et à la baie."""
    n = max(1, int(math.ceil(W / max(spacing, 1e-3) - 1e-9)))
    ys = [W * k / float(n) for k in range(1, n)]
    if door_w > 0:
        yc = W / 2.0
        d0, d1 = yc - door_w / 2.0, yc + door_w / 2.0
        ys = [y for y in ys if y < d0 - clear or y > d1 + clear]
        for y in (d0, d1):
            if clear <= y <= W - clear:
                ys.append(y)
    ys = sorted(y for y in ys if clear <= y <= W - clear)
    out = []
    for y in ys:              # pas de doublons
        if not out or y - out[-1] > 1e-6:
            out.append(y)
    return out


def girt_levels(zb, zt, spacing):
    """Niveaux des lisses entre zb et zt inclus (entraxe <= spacing) ;
    renvoie (niveaux, pas réel)."""
    if zt - zb < 1e-6:
        return [zb], max(spacing, 1e-3)
    n = max(1, int(math.ceil((zt - zb) / max(spacing, 1e-3) - 1e-9)))
    step = (zt - zb) / float(n)
    return [zb + step * k for k in range(n + 1)], step


def gable_girt_spans(W, He, Hr, z, margin, door=None):
    """Tronçons (y1, y2) d'une lisse de pignon au niveau z : limitée par les
    rampants (marge 'margin' sous la toiture) et interrompue par la porte
    door = (largeur, hauteur) centrée."""
    yc = W / 2.0
    slope = (Hr - He) / yc if yc > 0 else 0.0
    if ARC['on'] and Hr - He > 1e-6 and z + margin > He:
        c, R, zc = arc_geom(W, He, Hr)
        zt = z + margin
        if zt >= Hr:
            return []
        hw = math.sqrt(max(R * R - (zt - zc) ** 2, 0.0)) - margin
        if hw <= margin:
            return []
        a, b = yc - hw, yc + hw
    elif z + margin <= He:
        a, b = 0.0, W
    elif slope > 1e-9:
        hw = yc - (z + margin - He) / slope
        if hw <= margin:
            return []
        a, b = yc - hw, yc + hw
    else:
        return []
    spans = [(a, b)]
    if door is not None and z < door[1] + margin:
        d0, d1 = yc - door[0] / 2.0, yc + door[0] / 2.0
        spans = [(a, min(b, d0)), (max(a, d1), b)]
    return [(p, q) for p, q in spans if q - p > margin]


def braced_bays(n, mode):
    """Indices des travées contreventées (travée i entre portiques i et i+1)."""
    if mode == 2:
        return list(range(n))
    bays = [0, n - 1]
    if mode == 1 and n >= 3:
        bays.append(n // 2)
    return sorted(set(b for b in bays if 0 <= b < n))


def section_width(sym, default):
    """Largeur de semelle d'un profil (paramètre b / largeur), sinon default."""
    p = None
    try:
        p = sym.get_Parameter(DB.BuiltInParameter.STRUCTURAL_SECTION_COMMON_WIDTH)
    except Exception:
        p = None
    if p is None or not p.HasValue:
        for nm in ("b", "B", "bf", "Largeur", "Width"):
            p = sym.LookupParameter(nm)
            if p is not None and p.HasValue:
                break
            p = None
    try:
        if p is not None and p.AsDouble() > 0:
            return p.AsDouble()
    except Exception:
        pass
    return default


def section_height(sym, default):
    p = None
    try:
        p = sym.get_Parameter(DB.BuiltInParameter.STRUCTURAL_SECTION_COMMON_HEIGHT)
    except Exception:
        p = None
    if p is None or not p.HasValue:
        for nm in ("h", "d", "H", "Hauteur", "Height", "Depth"):
            p = sym.LookupParameter(nm)
            if p is not None and p.HasValue:
                break
            p = None
    try:
        if p is not None and p.AsDouble() > 0:
            return p.AsDouble()
    except Exception:
        pass
    return default


def center_justify(fi):
    """Cale la barre sur son axe (justification Y et Z au centre) pour que
    les axes des membrures et du treillis se coupent aux noeuds."""
    for bip, val in ((DB.BuiltInParameter.Z_JUSTIFICATION, 1),    # Centre
                     (DB.BuiltInParameter.Y_JUSTIFICATION, 1)):    # Centre
        try:
            p = fi.get_Parameter(bip)
            if p is not None and not p.IsReadOnly:
                p.Set(val)
        except Exception:
            pass
    for bip in (DB.BuiltInParameter.START_EXTENSION, DB.BuiltInParameter.END_EXTENSION):
        try:
            p = fi.get_Parameter(bip)
            if p is not None and not p.IsReadOnly:
                p.Set(0.0)
        except Exception:
            pass


def rotate_section(fi, angle, normal):
    """Fait pivoter la section de la barre autour de son axe pour que son
    « haut » suive la normale du versant. Le sens de rotation de Revit est
    vérifié sur la transformation obtenue ; il est inversé au besoin."""
    if abs(angle) < 1e-6:
        return
    p = fi.get_Parameter(DB.BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE)
    if p is None or p.IsReadOnly:
        return

    def score():
        try:
            doc.Regenerate()
            t = fi.GetTransform()
            return t.BasisZ.DotProduct(normal)
        except Exception:
            return None

    p.Set(angle)
    s1 = score()
    if s1 is None or s1 >= math.cos(abs(angle)) - 0.02:
        return
    p.Set(-angle)
    s2 = score()
    if s2 is not None and s2 < s1:
        p.Set(angle)


def place_member(p1, p2, sym, level, as_brace, free_ends=False):
    """Crée une barre d'ossature ; renvoie None en cas d'échec."""
    if abs(p1.X - p2.X) < 1e-6 and abs(p1.Y - p2.Y) < 1e-6:
        # une poutre ne peut pas être strictement verticale
        p2 = DB.XYZ(p2.X, p2.Y + 0.003, p2.Z)
    line = DB.Line.CreateBound(p1, p2)
    order = (StructuralType.Brace, StructuralType.Beam) if as_brace else (StructuralType.Beam, StructuralType.Brace)
    for st in order:
        try:
            fi = doc.Create.NewFamilyInstance(line, sym, level, st)
        except Exception:
            continue
        if free_ends:
            for end_i in (0, 1):
                try:
                    StructuralFramingUtils.DisallowJoinAtEnd(fi, end_i)
                except Exception:
                    pass
        tag_element(fi)
        return fi
    return None


# --------------------------------------------------------------------------
# Enveloppe : bardage et couverture
# --------------------------------------------------------------------------
def get_material(name, rgb):
    mat = None
    for m in DB.FilteredElementCollector(doc).OfClass(DB.Material).ToElements():
        if m.Name == name:
            mat = m
            break
    if mat is None:
        mat = doc.GetElement(DB.Material.Create(doc, name))
    r, g, b = [max(0, min(255, int(c))) for c in rgb]
    col = DB.Color(System.Byte(r), System.Byte(g), System.Byte(b))
    mat.Color = col
    try:
        mat.UseRenderAppearanceForShading = False
    except Exception:
        pass
    for attr in ('SurfaceForegroundPatternColor', 'CutForegroundPatternColor'):
        try:
            setattr(mat, attr, col)
        except Exception:
            pass
    return mat


def single_layer_type(cls, base_type, name, thickness, mat):
    """Type à une couche (épaisseur, matériau), créé ou mis à jour."""
    t = None
    for e in DB.FilteredElementCollector(doc).OfClass(cls).ToElements():
        if elem_name(e) == name:
            t = e
            break
    if t is None:
        t = base_type.Duplicate(name)
    cs = DB.CompoundStructure.CreateSingleLayerCompoundStructure(
        DB.MaterialFunctionAssignment.Structure, thickness, mat.Id)
    t.SetCompoundStructure(cs)
    return t


def has_layers(t):
    try:
        return t.GetCompoundStructure() is not None
    except Exception:
        return False


def resolve_envelope(entry, kind, v, wall_types, roof_types):
    """entry = ('none'|'create'|'type', type, libellé). Renvoie (type, message)."""
    if entry is None or entry[0] == 'none':
        return None, None
    if entry[0] == 'type':
        # type du projet : copie avec couche extérieure à motif d'ondes
        try:
            if kind == 'wall':
                sp = ONDE_STYLES[int(v.get('onde_bardage', 0))][1]
                return corrugated_type(entry[1], DB.WallType, sp, 90.0), None
            sp = ONDE_STYLES[int(v.get('onde_couverture', 0))][1]
            ang_r = 90.0 if int(v.get('onde_sens', 0)) == 0 else 0.0
            return corrugated_type(entry[1], DB.RoofType, sp, ang_r), None
        except Exception:
            return entry[1], None
    if kind == 'wall':
        bases = [w for w in wall_types if has_layers(w)]
        mm = v.get('ep_bardage', 80.0)
        name = u"Bardage bac acier {0:g} mm (hangar)".format(mm)
        sp = ONDE_STYLES[int(v.get('onde_bardage', 0))][1]
        mat = patterned_material(u"Hangar - bardage acier", v.get('couleur_bardage', DEF_COL_BARD), sp, 90.0)
        cls = DB.WallType
    else:
        bases = [r for r in roof_types if has_layers(r)]
        mm = v.get('ep_couverture', 80.0)
        name = u"Couverture bac acier {0:g} mm (hangar)".format(mm)
        sp = ONDE_STYLES[int(v.get('onde_couverture', 0))][1]
        ang_r = 90.0 if int(v.get('onde_sens', 0)) == 0 else 0.0
        mat = patterned_material(u"Hangar - couverture acier", v.get('couleur_couverture', DEF_COL_ROOF), sp, ang_r)
        cls = DB.RoofType
    if not bases:
        return None, u"ATTENTION : aucun type de base pour créer « {0} »".format(name)
    t = single_layer_type(cls, bases[0], name, m2ft(mm / 1000.0), mat)
    return t, None


def roof_eave_refs(roof, y_south, y_north, tol=0.05):
    """Références des arêtes supérieures d'égout (parallèles à X) de la toiture,
    côté sud (y_south) et nord (y_north), pour poser de vraies gouttières."""
    opt = DB.Options()
    opt.ComputeReferences = True
    found = {u"sud": [], u"nord": []}
    for obj in roof.get_Geometry(opt):
        edges = None
        try:
            edges = obj.Edges
        except Exception:
            edges = None
        if edges is None:
            continue
        for e in edges:
            try:
                c = e.AsCurve()
                p, q = c.GetEndPoint(0), c.GetEndPoint(1)
            except Exception:
                continue
            if abs(p.Y - q.Y) > tol or abs(p.Z - q.Z) > tol or abs(p.X - q.X) < tol:
                continue
            for side, yv in ((u"sud", y_south), (u"nord", y_north)):
                if abs(p.Y - yv) < tol and e.Reference is not None:
                    found[side].append((p.Z, e.Reference))
    out = {}
    for side, lst in found.items():
        if lst:
            zmax = max(z for z, _r in lst)
            out[side] = [rf for z, rf in lst if abs(z - zmax) < tol]
    return out


def make_pipe_run(pts, pipe_type, level, diameter):
    """Canalisations Revit le long de la polyligne pts (descente EP), avec
    coudes si les préférences de routage le permettent."""
    from Autodesk.Revit.DB.Plumbing import Pipe
    system = pick_pipe_system()
    if system is None:
        raise Exception(u"aucun type de réseau de canalisation dans le projet")
    pipes = []
    for a, b in zip(pts[:-1], pts[1:]):
        if a.DistanceTo(b) < 0.05:
            continue
        pp = Pipe.Create(doc, system.Id, pipe_type.Id, level.Id, a, b)
        try:
            pp.get_Parameter(DB.BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(diameter)
        except Exception:
            pass
        tag_element(pp)
        pipes.append((pp, a, b))
    for (p1, a1, b1), (p2, a2, b2) in zip(pipes[:-1], pipes[1:]):
        try:
            c1 = closest_connector(p1, b1)
            c2 = closest_connector(p2, a2)
            if c1 is not None and c2 is not None:
                el = doc.Create.NewElbowFitting(c1, c2)
                tag_element(el)
        except Exception:
            pass      # pas de coude disponible : tronçons laissés bout à bout
    return len(pipes) > 0


def closest_connector(pipe, pt):
    best, dmin = None, None
    for c in pipe.ConnectorManager.Connectors:
        d = c.Origin.DistanceTo(pt)
        if dmin is None or d < dmin:
            best, dmin = c, d
    return best


def downpipe_positions(xs, count, margin):
    """Abscisses des descentes : au droit des portiques, réparties régulièrement."""
    count = max(1, int(count))
    if count >= len(xs):
        picks = list(xs)
    elif count == 1:
        picks = [xs[len(xs) // 2]]
    else:
        picks = [xs[int(round(i * (len(xs) - 1) / float(count - 1)))] for i in range(count)]
    lo, hi = xs[0] + margin, xs[-1] - margin
    out = []
    for x in picks:
        x = min(hi, max(lo, x)) if hi > lo else (xs[0] + xs[-1]) / 2.0
        if all(abs(x - o) > 1e-6 for o in out):
            out.append(x)
    return out


def wall_width(wt, default):
    try:
        w = wt.Width
        if w > 0:
            return w
    except Exception:
        pass
    return default


# --------------------------------------------------------------------------
# Paramètres mémorisés
# --------------------------------------------------------------------------
def load_settings():
    try:
        with open(SETTINGS_FILE, 'r') as f:
            return json.load(f)
    except Exception:
        return {}


def save_settings(data):
    try:
        if not os.path.isdir(SETTINGS_DIR):
            os.makedirs(SETTINGS_DIR)
        with open(SETTINGS_FILE, 'w') as f:
            json.dump(data, f, indent=2)
    except Exception:
        pass


# --------------------------------------------------------------------------
# Lecture / validation des valeurs saisies
# --------------------------------------------------------------------------
def parse_num(txt):
    return float(str(txt).strip().replace(',', '.').replace(' ', ''))


def validate(v):
    """Retourne une liste de messages d'erreur (vide si tout est correct)."""
    err = []
    if v['longueur'] <= 0 or v['largeur'] <= 0:
        err.append(u"La longueur et la largeur doivent être > 0.")
    if v['longueur'] > 1000 or v['largeur'] > 500:
        err.append(u"Dimensions hors limites (longueur ≤ 1000 m, largeur ≤ 500 m).")
    if v['h_sabliere'] <= 0:
        err.append(u"La hauteur des poteaux doit être > 0.")
    if v['h_faitage'] < v['h_sabliere']:
        err.append(u"Le relèvement du faîtage ne peut pas être négatif.")
    if v['entraxe'] <= 0:
        err.append(u"L'entraxe des portiques doit être > 0.")
    if v['debord'] < 0:
        err.append(u"Le débord de toiture doit être ≥ 0.")
    if v['door_mode'] != 0:
        if v['porte_l'] <= 0 or v['porte_h'] <= 0:
            err.append(u"Les dimensions de porte doivent être > 0.")
        if v['porte_l'] > v['largeur'] - 0.4:
            err.append(u"La porte est trop large pour le pignon.")
        if v['porte_h'] > v['h_sabliere'] - 0.1:
            err.append(u"La porte doit rester sous la hauteur sablière.")
    if v.get('avec_bardage'):
        if not (0 <= v.get('soubassement', 0) <= v['h_sabliere'] - 0.5):
            err.append(u"Soubassement : entre 0 et la hauteur sablière moins 0,50 m.")
        if not (10 <= v.get('ep_bardage', 80) <= 500):
            err.append(u"Épaisseur de bardage : entre 10 et 500 mm.")
    if v.get('avec_eaux'):
        if False:
            err.append(u"Gouttière : largeur entre 50 et 500 mm.")
        if not (1 <= v.get('descentes', 2) <= 50):
            err.append(u"Descentes : entre 1 et 50 par long-pan.")
        if not (40 <= v.get('desc_d', 100) <= 300):
            err.append(u"Descentes : diamètre entre 40 et 300 mm.")
    if v.get('avec_couverture') and not (10 <= v.get('ep_couverture', 80) <= 500):
        err.append(u"Épaisseur de couverture : entre 10 et 500 mm.")
    if v.get('avec_pannes') and not (0.3 <= v.get('entraxe_pannes', 1.5) <= 10):
        err.append(u"Pannes : entraxe entre 0,30 m et 10 m.")
    if v.get('avec_fondations'):
        if not (0.3 <= v.get('fond_a', 1.5) <= 6.0) or not (0.3 <= v.get('fond_b', 0.8) <= 6.0):
            err.append(u"Fondations : côté des semelles entre 0,30 m et 6 m.")
        if not (0.1 <= v.get('fond_h', 0.5) <= 3.0):
            err.append(u"Fondations : épaisseur entre 0,10 m et 3 m.")
        if not (0.0 <= v.get('fond_p', 0.3) <= 3.0):
            err.append(u"Fondations : profondeur d'arase entre 0 et 3 m.")
    if int(v.get('treillis', 0)) == 4 and v['h_faitage'] - v['h_sabliere'] < max(0.5, v['largeur'] / 20.0):
        err.append(u"Ferme en arc : flèche (relèvement du faîtage) d'au moins 1/20 de la portée.")
    if v.get('avec_pr'):
        if not (2.5 <= v.get('pr_h', 6.0) <= v['h_sabliere'] - 0.8):
            err.append(u"Pont roulant : dessus de rail entre 2,50 m et la sablière - 0,80 m.")
        if v['largeur'] - 2 * v.get('pr_excent', 0.6) < 3.0:
            err.append(u"Pont roulant : portée trop faible (largeur - 2 x excentrement < 3 m).")
    if v.get('avec_passerelle'):
        if not (2.2 <= v.get('pass_h', 3.5) <= v['h_sabliere'] - 1.0):
            err.append(u"Passerelle : hauteur entre 2,20 m et la sablière - 1 m.")
        run = (math.ceil(v.get('pass_h', 3.5) / 0.18) - 1) * 0.28
        nb_p = 2 if int(v.get('pass_cote', 0)) == 2 else 1
        if run > v['largeur'] - nb_p * v.get('pass_w', 1.2) - 0.8:
            err.append(u"Escalier : la volée ({0:.1f} m) ne tient pas dans la largeur du hangar.".format(run))
    if v.get('avec_auvent'):
        if int(v.get('auv_cote', 0)) < 3 and v.get('auv_h', 4.0) > v['h_sabliere'] - 0.3:
            err.append(u"Auvent : la hauteur doit rester sous la sablière (- 0,30 m).")
        if int(v.get('auv_cote', 0)) == 3 and v.get('door_mode', 0) != 0 \
                and v.get('auv_h', 4.0) < v.get('porte_h', 4.0) + 0.2:
            err.append(u"Auvent de pignon : plus haut que les portes (+ 0,20 m).")
    if v.get('avec_acro') and not (0.1 <= v.get('acro_h', 0.6) <= 3.0):
        err.append(u"Acrotères : hauteur entre 0,10 et 3 m.")
    if v.get('avec_lant'):
        if not (0.3 <= v.get('lant_l', 1.2) <= 6.0) or not (0.3 <= v.get('lant_h', 2.4) <= 10.0):
            err.append(u"Lanterneaux : dimensions entre 0,30 m et 6 m (largeur) / 10 m (longueur).")
        if v.get('lant_h', 2.4) > math.hypot(v['largeur'] / 2.0, v['h_faitage'] - v['h_sabliere']) - 0.6:
            err.append(u"Lanterneaux : trop longs pour le versant.")
        if v.get('lant_l', 1.2) > v['entraxe'] - 0.4:
            err.append(u"Lanterneaux : plus larges que la travée.")
    if v.get('avec_potelets') and not (1.0 <= v.get('entraxe_potelets', 5.0) <= 15.0):
        err.append(u"Potelets : entraxe entre 1 m et 15 m.")
    if v.get('avec_lisses') and not (0.5 <= v.get('entraxe_lisses', 1.8) <= 5.0):
        err.append(u"Lisses : entraxe entre 0,50 m et 5 m.")
    if v.get('avec_fermes'):
        if v['h_faitage'] - v['h_sabliere'] < 0.3:
            err.append(u"Fermes : le relèvement du faîtage doit être d'au moins 0,30 m.")
        if not (2 <= v.get('panneaux', 8) <= 40):
            err.append(u"Fermes : nombre de panneaux entre 2 et 40.")
    return err


def frame_count(v):
    return max(1, int(round(v['longueur'] / v['entraxe'])))


# --------------------------------------------------------------------------
# Construction du hangar
# --------------------------------------------------------------------------
def attach_top(wall, target):
    """Attache le haut du mur à la toiture (API Revit 2024+)."""
    try:
        wall.AddAttachment(target.Id, DB.AttachmentLocation.Top)
        return True
    except Exception:
        return False


def build_hangar(v, level, wall_type, floor_type, roof_type, col_symbol, truss_symbol=None,
                 purlin_symbol=None, brace_symbol=None, bard_type=None,
                 post_symbol=None, girt_symbol=None, foot_symbol=None, pier_symbol=None,
                 gutter_type=None, pipe_type=None, door_symbol=None, skylight_symbol=None,
                 sweep_type=None, coping_profile=None, fascia_type=None,
                 pass_floor=None, rail_type=None, stair_type=None, crane=None, web_symbol=None,
                 haunch_symbol=None, plate=None):
    log = []
    int_s, int_n = bool(v.get('_int_s')), bool(v.get('_int_n'))   # côtés mitoyens (hangar jumelé)
    nef_tag = u"_NEF{0}".format(int(v.get('_nef', 0))) if v.get('_nef') else u""

    def interior(side):
        return (side in (u"sud", 'sud') and int_s) or (side in (u"nord", 'nord') and int_n)
    ARC['on'] = int(v.get('treillis', 0)) == 4 and v['h_faitage'] - v['h_sabliere'] > 0.05
    col_bases = []          # (poteau, type) pour les platines
    build_hangar.stairs_jobs = []
    x0, y0 = m2ft(v['origine_x']), m2ft(v['origine_y'])
    L, W = m2ft(v['longueur']), m2ft(v['largeur'])
    He, Hr = m2ft(v['h_sabliere']), m2ft(v['h_faitage'])
    ov = m2ft(v['debord'])
    has_ridge = (Hr - He) > 1e-3
    # Les pannes reposent sur les fermes et portent la couverture :
    # la toiture est relevée de la hauteur de panne.
    # Les membrures des fermes sont calées sur leur axe : la panne repose sur
    # le dessus de la membrure supérieure (demi-hauteur de ferme), et elle est
    # perpendiculaire au versant. hp = relevage vertical de la couverture.
    hp_sec = section_height(purlin_symbol, m2ft(0.15)) if purlin_symbol is not None else 0.0
    hc_half = section_height(truss_symbol, m2ft(0.16)) / 2.0 if truss_symbol is not None else 0.0
    roof_ang = math.atan2(Hr - He, W / 2.0)
    lift = hp_sec + hc_half          # distance perpendiculaire au versant
    hp = lift / math.cos(roof_ang)

    def roof_under(yy):
        """Altitude (relative au niveau) de la sous-face de couverture en yy."""
        if ARC['on']:
            return arc_z(yy, W, He, Hr, lift)
        return He + hp + (Hr - He) / (W / 2.0) * (W / 2.0 - abs(yy - W / 2.0))

    def pt(x, y, z=0.0):
        return DB.XYZ(x, y, z)

    # ---- Enveloppe : soubassement + bardage, ou murs pleine hauteur ------
    # Avec bardage, les parois sont posées à l'extérieur des poteaux (face
    # intérieure contre la semelle du poteau). Sans bardage, murs dans l'axe.
    ch = section_height(col_symbol, m2ft(0.30)) / 2.0 if (col_symbol is not None and bard_type is not None) else 0.0
    # Les lisses sont fixées sur la face extérieure des poteaux ; le bardage
    # est posé sur les lisses, donc repoussé de leur hauteur de section.
    chc = section_height(col_symbol, m2ft(0.30)) / 2.0 if col_symbol is not None else 0.0
    gd = section_height(girt_symbol, m2ft(0.12)) if girt_symbol is not None else 0.0
    cg = ch + (gd if bard_type is not None else 0.0)
    H_gable = Hr + hp
    # Acrotères : la paroi de tête (bardage ou mur) monte au-dessus de la
    # couverture ; la couverture s'arrête à l'intérieur (chéneau entre les deux).
    acro = bool(v.get('avec_acro'))
    acro_all = acro and int(v.get('acro_tour', 0)) == 1
    rt_th = roof_thickness(roof_type, m2ft(0.2)) if roof_type is not None else 0.0
    ah = m2ft(v.get('acro_h', 0.6))
    H_acro_long = (Hr if acro_all else He) + hp + rt_th + ah
    H_acro_gable = H_acro_long if acro_all else H_gable
    parapet_sides = (('nord', 'sud', 'ouest', 'est') if acro_all else ('nord', 'sud')) if acro else ()
    parapet_sides = tuple(sd for sd in parapet_sides if not interior(sd))
    layers = []   # (nom, type, base, haut long-pan, haut pignon, décalage d'axe, couche de tête ?)
    if bard_type is not None:
        soub = m2ft(v.get('soubassement', 0.0))
        if soub > 1e-3:
            ws = wall_width(wall_type, m2ft(0.2))
            layers.append(('soubassement', wall_type, 0.0, soub, soub, cg + ws / 2.0, False))
        wb = wall_width(bard_type, m2ft(0.08))
        layers.append(('bardage', bard_type, soub if soub > 1e-3 else 0.0,
                       H_acro_long if acro else He, H_acro_gable, cg + wb / 2.0, True))
        eo = cg + wb          # nu extérieur du bardage
        ei = cg               # nu intérieur du bardage
    else:
        layers.append(('murs', wall_type, 0.0, H_acro_long if acro else He, H_acro_gable, 0.0, True))
        eo = 0.0
        ei = -wall_width(wall_type, m2ft(0.2)) / 2.0
    ovx = ov + eo             # débord mesuré depuis le nu extérieur
    # débords réels de la couverture : ovy côté égouts, ovg côté pignons
    gap = m2ft(v.get('acro_gap', 0.3)) if v.get('avec_eaux') else 0.0
    ovy = (ei - gap) if acro else ovx
    ovy_s = 0.0 if int_s else ovy           # noue : couverture arrêtée sur la file mitoyenne
    ovy_n = 0.0 if int_n else ovy
    ovg = (ei - gap) if acro_all else ovx
    # nu extérieur des parois long-pan, mesuré depuis l'axe des poteaux
    face = eo if bard_type is not None else wall_width(wall_type, m2ft(0.2)) / 2.0

    walls = {}                # (couche, côté) -> (mur, base, haut, décalage)
    top_walls = []
    for name, wt, base, h_long, h_gable, e, is_top in layers:
        xa, xb = x0 - e, x0 + L + e
        ya = y0 if int_s else y0 - e        # côté mitoyen : pignon arrêté sur la file
        yb = y0 + W if int_n else y0 + W + e
        # tracé horaire => face extérieure vers l'extérieur
        sides = (('ouest', pt(xa, ya), pt(xa, yb), h_gable),
                 ('nord', pt(xa, yb), pt(xb, yb), h_long),
                 ('est', pt(xb, yb), pt(xb, ya), h_gable),
                 ('sud', pt(xb, ya), pt(xa, ya), h_long))
        for side, a, b, h in sides:
            if interior(side):
                continue                    # pas de paroi sur une file mitoyenne
            w = DB.Wall.Create(doc, DB.Line.CreateBound(a, b), wt.Id, level.Id, h - base, base, False, False)
            tag_element(w)
            walls[(name, side)] = (w, base, h, e)
            if is_top and side not in parapet_sides:
                top_walls.append((side, w, base))
    doc.Regenerate()

    # Altitude réelle du niveau en coordonnées internes, lue sur un mur posé
    # (évite tout décalage point de base / origine interne).
    first = walls.get((layers[0][0], 'sud')) or walls.get((layers[0][0], 'ouest'))
    z0 = first[0].get_BoundingBox(None).Min.Z - first[1]
    for name, wt, base, h_long, h_gable, e, is_top in layers:
        if name == 'soubassement':
            log.append(u"Soubassement : {0} sur {1:g} m".format(elem_name(wt), round(ft2m(h_long), 2)))
        elif name == 'bardage':
            log.append(u"Bardage : {0} (à l'extérieur des poteaux)".format(elem_name(wt)))
        else:
            log.append(u"Murs : 4 x " + elem_name(wt))
    if acro:
        log.append(u"Acrotères : {0}, {1:g} m au-dessus de la couverture".format(
            u"4 côtés" if acro_all else u"long-pans", round(ft2m(ah), 2)))

    # ---- Dalle (jusqu'au nu intérieur de l'enveloppe) --------------------
    if floor_type is not None:
        fx0, fx1 = x0 - ch, x0 + L + ch
        fy0 = y0 if int_s else y0 - ch
        fy1 = y0 + W if int_n else y0 + W + ch
        corners = [pt(fx0, fy0, z0), pt(fx1, fy0, z0), pt(fx1, fy1, z0), pt(fx0, fy1, z0)]
        loop = DB.CurveLoop()
        for i in range(4):
            loop.Append(DB.Line.CreateBound(corners[i], corners[(i + 1) % 4]))
        loops = List[DB.CurveLoop]()
        loops.Add(loop)
        fl = DB.Floor.Create(doc, loops, floor_type.Id, level.Id)
        tag_element(fl)
        log.append(u"Dalle : " + elem_name(floor_type))

    # ---- Couverture (toiture par extrusion) -------------------------------
    roof = None
    if roof_type is not None:
        view = plan_view_for_refplane()
        rp = doc.Create.NewReferencePlane(pt(x0, y0, z0), pt(x0, y0 + W, z0), DB.XYZ(0, 0, 1), view)
        try:
            rp.Name = RP_NAME + nef_tag
        except Exception:
            pass
        slope = (Hr - He) / (W / 2.0)
        prof = DB.CurveArray()
        a = pt(x0, y0 - ovy_s, z0 + roof_under(-ovy_s))
        c = pt(x0, y0 + W + ovy_n, z0 + roof_under(W + ovy_n))
        if ARC['on']:
            # couverture cintrée : arc concentrique à la membrure, décalé des pannes
            b = pt(x0, y0 + W / 2.0, z0 + roof_under(W / 2.0))
            prof.Append(DB.Arc.Create(a, c, b))
        elif has_ridge:
            b = pt(x0, y0 + W / 2.0, z0 + hp + Hr)
            prof.Append(DB.Line.CreateBound(a, b))
            prof.Append(DB.Line.CreateBound(b, c))
        else:
            prof.Append(DB.Line.CreateBound(a, c))
        # Sens d'extrusion selon la normale réelle du plan de référence
        if rp.Normal.X >= 0:
            s, e = -ovg, L + ovg
        else:
            s, e = -(L + ovg), ovg
        roof = doc.Create.NewExtrusionRoof(prof, rp, level, roof_type, s, e)
        tag_element(roof)
        doc.Regenerate()
        pente = math.degrees(math.atan(slope)) if has_ridge else 0.0
        if ARC['on']:
            c_a, R_a, zc_a = arc_geom(W, He, Hr)
            log.append(u"Couverture cintrée : {0} (flèche {1:.2f} m, rayon {2:.2f} m)".format(
                elem_name(roof_type), ft2m(Hr - He), ft2m(R_a + lift)))
        else:
            log.append(u"Couverture : {0} (pente {1:.1f}°)".format(elem_name(roof_type), pente))

        failed = [side for side, w, base in top_walls if not attach_top(w, roof)]
        if not top_walls:
            failed = []
        if failed:
            log.append(u"ATTENTION : parois non attachées à la couverture : {0}. "
                       u"Sélectionnez-les puis « Attacher haut/base » sur le toit.".format(", ".join(failed)))
        else:
            log.append(u"Parois attachées à la couverture (pignons découpés aux pentes)")
    else:
        # Sans couverture : pignons arasés à la sablière
        for side, w, base in top_walls:
            if side in ('ouest', 'est') and side not in parapet_sides:
                p = w.get_Parameter(DB.BuiltInParameter.WALL_USER_HEIGHT_PARAM)
                if p is not None and not p.IsReadOnly:
                    p.Set(He - base)
        log.append(u"Sans couverture : pignons arasés à la hauteur sablière")

    # ---- Portes (ouverture dans chaque paroi du pignon) -------------------
    dm = v['door_mode']
    if dm != 0:
        dw, dh = m2ft(v['porte_l']), m2ft(v['porte_h'])
        yc = y0 + W / 2.0
        door_sides = []
        if dm in (1, 3):
            door_sides.append('ouest')
        if dm in (2, 3):
            door_sides.append('est')
        # Famille de porte sectionnelle : type dupliqué à la taille de la baie,
        # tablier au matériau coloré à motif (lisse / ondulé / nervuré / rainuré)
        dtype = None
        if door_symbol is not None:
            st_i = max(0, min(len(DOOR_STYLES) - 1, int(v.get('porte_style', 1))))
            st_lbl, st_sp = DOOR_STYLES[st_i]
            col_d = v.get('couleur_porte', DEF_COL_PORTE)
            nm = u"Hangar {0:.0f}x{1:.0f} {2}".format(ft2m(dw) * 1000, ft2m(dh) * 1000,
                                                      st_lbl.split(u" (")[0].lower())
            try:
                dtype, ok_d = sized_type(door_symbol, nm, [(DOOR_W, dw, (DB.BuiltInParameter.DOOR_WIDTH,
                                                                         DB.BuiltInParameter.FAMILY_WIDTH_PARAM)),
                                                           (DOOR_H, dh, (DB.BuiltInParameter.DOOR_HEIGHT,
                                                                         DB.BuiltInParameter.FAMILY_HEIGHT_PARAM))])
                mat_d = patterned_material(u"Hangar - porte " + st_lbl.split(u" (")[0].lower(), col_d, st_sp)
                n_mat = set_door_material(dtype, mat_d)
                if not dtype.IsActive:
                    dtype.Activate()
                    doc.Regenerate()
                if not ok_d:
                    log.append(u"ATTENTION : largeur / hauteur du type de porte non modifiables, vérifier les dimensions")
                if n_mat == 0:
                    log.append(u"ATTENTION : la famille de porte n'a pas de paramètre de matériau de type : aspect non appliqué")
            except Exception as ex:
                log.append(u"Type de porte non préparé : {0}".format(ex))
                dtype = None
        for side in door_sides:
            ok = True
            placed = False
            outward = DB.XYZ(-1, 0, 0) if side == 'ouest' else DB.XYZ(1, 0, 0)
            for name, wt, base, h_long, h_gable, e, is_top in layers:
                w, wbase, wtop, e = walls[(name, side)]
                x = (x0 - e) if side == 'ouest' else (x0 + L + e)
                if is_top and dtype is not None:
                    try:
                        di = doc.Create.NewFamilyInstance(pt(x, yc, z0), dtype, w, level,
                                                          StructuralType.NonStructural)
                        set_double(di, [], 0.0, (DB.BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM,))
                        doc.Regenerate()
                        try:
                            if di.FacingOrientation.DotProduct(outward) < 0:
                                di.flipFacing()
                        except Exception:
                            pass
                        tag_element(di)
                        placed = True
                        if wbase < 1e-3:
                            continue        # la porte découpe seule sa paroi
                    except Exception as ex:
                        log.append(u"Porte {0} (famille) non posée, simple ouverture : {1}".format(side, ex))
                # baie découpée (paroi sans porte, ou partie basse sous le bardage)
                zb = max(0.0, wbase)
                zt = dh if (is_top and not placed) else min(dh, wtop)
                if is_top and placed:
                    continue
                if zt - zb < 1e-3:
                    continue
                try:
                    doc.Create.NewOpening(w, pt(x, yc - dw / 2.0, z0 + zb), pt(x, yc + dw / 2.0, z0 + zt))
                except Exception as ex:
                    ok = False
                    log.append(u"Baie pignon {0} ({1}) non créée : {2}".format(side, name, ex))
            if placed:
                log.append(u"Porte sectionnelle pignon {0} : {1} ({2})".format(
                    side, symbol_label(dtype), DOOR_STYLES[max(0, min(3, int(v.get('porte_style', 1))))][0]))
            elif ok:
                log.append(u"Baie pignon {0} (sans porte)".format(side))

    # ---- Poteaux de portiques ----------------------------------------
    n = frame_count(v)
    xs = [x0 + L * i / float(n) for i in range(n + 1)]
    if col_symbol is not None:
        if not col_symbol.IsActive:
            col_symbol.Activate()
            doc.Regenerate()
        nb = 0
        for x in xs:
            for y in ((y0 + W,) if int_s else (y0, y0 + W)):     # file mitoyenne : posée par la nef voisine
                fi = doc.Create.NewFamilyInstance(DB.XYZ(x, y, z0), col_symbol, level, StructuralType.Column)
                col_bases.append((fi, col_symbol))
                try:
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(level.Id)
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set(He)
                except Exception:
                    pass
                tag_element(fi)
                nb += 1
        log.append(u"Poteaux : {0} x {1} ({2} portiques)".format(nb, symbol_label(col_symbol), n + 1))

    # ---- Fermes en treillis à chaque portique -------------------------
    if truss_symbol is not None:
        if not truss_symbol.IsActive:
            truss_symbol.Activate()
            doc.Regenerate()
        bars = truss_members(W, He, Hr, int(v.get('panneaux', 8)), int(v.get('treillis', 0)))
        wsym = web_symbol or truss_symbol
        if not wsym.IsActive:
            wsym.Activate()
            doc.Regenerate()
        nb, fails = 0, 0
        if int(v.get('treillis', 0)) == 5:
            # Âme pleine à inertie variable : chaque traverse est découpée en
            # tronçons dont la hauteur décroît du poteau au faîtage ; les dessus
            # restent alignés sur la ligne d'appui des pannes.
            bars = []
            h_ref = section_height(truss_symbol, m2ft(0.40))
            h1 = m2ft(v.get('iv_h1', 0.0)) or max(m2ft(0.30), W / 30.0)
            h2 = m2ft(v.get('iv_h2', 0.0)) or max(m2ft(0.20), W / 60.0)
            nseg = max(2, int(v.get('iv_seg', 6)))
            cache_iv, exact = {}, True

            def iv_type(h):
                key = int(round(ft2m(h) * 100))          # au centimètre
                if key not in cache_iv:
                    hh = m2ft(key / 100.0)
                    t_, ok_ = sized_type(truss_symbol, u"Hangar PRS h={0}".format(key * 10), [(PRS_H, hh)])
                    if not ok_:
                        t_ = auto_member_type(truss_symbol, hh)
                    if not t_.IsActive:
                        t_.Activate()
                        doc.Regenerate()
                    cache_iv[key] = (t_, ok_)
                return cache_iv[key]
            yc_ = W / 2.0
            ang_ = math.atan2(Hr - He, yc_)
            for x in xs:
                for side in (0, 1):
                    for i in range(nseg):
                        t0, t1 = i / float(nseg), (i + 1) / float(nseg)
                        hseg = h1 + (h2 - h1) * (t0 + t1) / 2.0
                        typ, ok_ = iv_type(hseg)
                        exact = exact and ok_
                        hs_ = section_height(typ, hseg)
                        dn = h_ref / 2.0 - hs_ / 2.0     # abaissement perpendiculaire de l'axe
                        pts_ = []
                        for t_ in (t0, t1):
                            yy = yc_ * t_
                            zz = He + (Hr - He) * t_
                            pts_.append((yy + math.sin(ang_) * dn, zz - math.cos(ang_) * dn))
                        if side == 1:
                            pts_ = [(W - a_, b_) for a_, b_ in pts_]
                        fi = place_member(DB.XYZ(x, y0 + pts_[0][0], z0 + pts_[0][1]),
                                          DB.XYZ(x, y0 + pts_[1][0], z0 + pts_[1][1]), typ, level, False, False)
                        if fi is None:
                            fails += 1
                        else:
                            center_justify(fi)
                            nb += 1
            log.append(u"Traverses à inertie variable : {0} tronçons, hauteur {1:.0f} mm au poteau → {2:.0f} mm "
                       u"au faîtage ({3} par traverse){4}".format(
                           nb, ft2m(h1) * 1000, ft2m(h2) * 1000, nseg,
                           u"" if exact else u" — hauteurs approchées par les types existants de la famille"))
        for x in xs:
            for (ya, za), (yb, zb), role in bars:
                fi = place_member(DB.XYZ(x, y0 + ya, z0 + za), DB.XYZ(x, y0 + yb, z0 + zb),
                                  wsym if role == 'treillis' else truss_symbol, level,
                                  role == 'treillis', role == 'treillis')
                if fi is None:
                    fails += 1
                else:
                    center_justify(fi)
                    nb += 1
        kind = TRUSS_KINDS[int(v.get('treillis', 0))]
        if int(v.get('treillis', 0)) in (3, 5):
            log.append(u"Portiques : {0} traverses ({1} portiques) en {2}, pannes posées sur les traverses".format(
                nb, len(xs), symbol_label(truss_symbol)))
        else:
            log.append(u"Fermes {0} : {1} barres ({2} fermes), membrures {3}{4}".format(
                kind, nb, len(xs), symbol_label(truss_symbol),
                u", treillis " + symbol_label(wsym) if wsym.Id != truss_symbol.Id else u""))
        if fails:
            log.append(u"ATTENTION : {0} barres de ferme non créées".format(fails))

        # ---- Jarrets (portique) / jambes de force (ferme) ------------------
        # Barre inclinée sous la traverse (ou l'entrait), du nu intérieur du
        # poteau jusqu'à la sous-face de la traverse à la longueur du jarret.
        if v.get('avec_jarrets'):
            portal = int(v.get('treillis', 0)) in (3, 5)
            jsym = haunch_symbol or truss_symbol
            if not jsym.IsActive:
                jsym.Activate()
                doc.Regenerate()
            hr = section_height(truss_symbol, m2ft(0.30))
            hs = section_height(jsym, m2ft(0.30))
            jl = m2ft(v.get('jar_l', 0.0)) or W / 10.0
            jl = min(jl, W / 2.0 - chc - m2ft(0.2))
            jd = m2ft(v.get('jar_h', 0.0)) or hr
            sl_ = ((Hr - He) / (W / 2.0)) if portal else 0.0
            ca_ = math.cos(math.atan(sl_))

            def under(yy):      # sous-face de la traverse / de l'entrait
                return He + sl_ * yy - hr / (2.0 * ca_)
            nb_j = 0
            for x in xs:
                for side in (0, 1):
                    ya, yb = chc, chc + jl
                    za = under(ya) - jd              # pied du jarret contre le poteau
                    zb = under(yb) - hs / 2.0        # tête contre la sous-face de traverse
                    if side == 1:
                        ya, yb = W - ya, W - yb
                    fi = place_member(DB.XYZ(x, y0 + ya, z0 + za), DB.XYZ(x, y0 + yb, z0 + zb),
                                      jsym, level, False, True)
                    if fi is not None:
                        center_justify(fi)
                        nb_j += 1
            log.append(u"{0} : {1} x {2} (longueur {3:.2f} m, hauteur au poteau {4:.2f} m)".format(
                u"Jarrets" if portal else u"Jambes de force", nb_j, symbol_label(jsym), ft2m(jl), ft2m(jd)))

    # ---- Pannes ----------------------------------------------------------
    if purlin_symbol is not None:
        if not purlin_symbol.IsActive:
            purlin_symbol.Activate()
            doc.Regenerate()
        nb, fails = 0, 0
        # faîtières jumelles : bord à bord de part et d'autre du faîtage
        pw_sec = section_width(purlin_symbol, m2ft(0.075))
        ridge_off = 0.0 if ARC['on'] else (pw_sec / 2.0 + m2ft(0.03)) * math.cos(roof_ang)
        pos = purlin_positions(W, He, Hr, m2ft(v.get('entraxe_pannes', 1.5)), ridge_off)
        yc = W / 2.0
        sa, ca = math.sin(roof_ang), math.cos(roof_ang)
        for (yy, zz) in pos:
            # Normale au versant : vers -Y côté sud, vers +Y côté nord,
            # verticale pour la panne faîtière.
            if ARC['on']:
                # normale à l'arc au droit de la panne
                ang = arc_angle(yy, W, He, Hr)
                ny, nz = -math.sin(ang), math.cos(ang)
            elif abs(yy - yc) < 1e-6 or roof_ang < 1e-6:
                ny, nz, ang = 0.0, 1.0, 0.0
            elif yy < yc:
                ny, nz, ang = -sa, ca, roof_ang
            else:
                ny, nz, ang = sa, ca, -roof_ang
            # ligne de calage = dessus de panne = sous-face de couverture,
            # décalée perpendiculairement au versant depuis l'axe de la membrure
            dy, dz = ny * lift, nz * lift
            if ang == 0.0 and not ARC['on']:
                dz = hp    # faîtière : sous la ligne de faîtage de la couverture
            fi = place_member(DB.XYZ(x0 - ovg, y0 + yy + dy, z0 + zz + dz),
                              DB.XYZ(x0 + L + ovg, y0 + yy + dy, z0 + zz + dz),
                              purlin_symbol, level, False)
            if fi is None:
                fails += 1
            else:
                rotate_section(fi, ang, DB.XYZ(0.0, ny, nz))
                nb += 1
        log.append(u"Pannes : {0} files en {1} (hauteur {2:.0f} mm, perpendiculaires au versant ; toiture relevée de {3:.0f} mm)".format(
            nb, symbol_label(purlin_symbol), ft2m(hp_sec) * 1000.0, ft2m(hp) * 1000.0))
        if fails:
            log.append(u"ATTENTION : {0} pannes non créées".format(fails))

    # ---- Contreventements -----------------------------------------------
    if brace_symbol is not None and (v.get('cv_toiture') or v.get('cv_longpans')):
        if not brace_symbol.IsActive:
            brace_symbol.Activate()
            doc.Regenerate()
        bays = braced_bays(n, int(v.get('cv_travees', 0)))
        nb, fails = 0, 0
        yc = W / 2.0
        for b in bays:
            xa, xb = xs[b], xs[b + 1]
            crosses = []
            if v.get('cv_toiture'):
                # poutre au vent : croix de Saint-André dans chaque versant
                for ye in (0.0, W):
                    crosses.append(((xa, ye, He), (xb, yc, Hr)))
                    crosses.append(((xb, ye, He), (xa, yc, Hr)))
            if v.get('cv_longpans'):
                # palées de stabilité dans les long-pans extérieurs
                for ye in [yy_ for yy_, sd_ in ((0.0, 'sud'), (W, 'nord')) if not interior(sd_)]:
                    crosses.append(((xa, ye, 0.0), (xb, ye, He)))
                    crosses.append(((xb, ye, 0.0), (xa, ye, He)))
            for (ax, ay, az), (bx, by, bz) in crosses:
                fi = place_member(DB.XYZ(ax, y0 + ay, z0 + az), DB.XYZ(bx, y0 + by, z0 + bz),
                                  brace_symbol, level, True, True)
                if fi is None:
                    fails += 1
                else:
                    nb += 1
        where = []
        if v.get('cv_toiture'):
            where.append(u"toiture")
        if v.get('cv_longpans'):
            where.append(u"long-pans")
        log.append(u"Contreventements ({0}) : {1} barres dans {2} travée(s) en {3}".format(
            u" + ".join(where), nb, len(bays), symbol_label(brace_symbol)))
        if fails:
            log.append(u"ATTENTION : {0} barres de contreventement non créées".format(fails))

    # ---- Potelets de pignon -------------------------------------------
    yc_w = W / 2.0
    slope_w = (Hr - He) / yc_w if yc_w > 0 else 0.0

    def roof_line(y):
        """Altitude (relative) de l'axe de la membrure supérieure en y."""
        if ARC['on']:
            return arc_z(y, W, He, Hr)
        return He + slope_w * (yc_w - abs(y - yc_w))

    # sous-face de la membrure supérieure (fermes calées sur leur axe)
    under = hc_half / math.cos(roof_ang) if truss_symbol is not None else 0.0
    gable_door = {}
    if v['door_mode'] != 0:
        dmode = v['door_mode']
        if dmode in (1, 3):
            gable_door['ouest'] = (m2ft(v['porte_l']), m2ft(v['porte_h']))
        if dmode in (2, 3):
            gable_door['est'] = (m2ft(v['porte_l']), m2ft(v['porte_h']))
    if post_symbol is not None:
        if not post_symbol.IsActive:
            post_symbol.Activate()
            doc.Regenerate()
        pw = section_height(post_symbol, m2ft(0.20))
        nb = 0
        for side, xg in (('ouest', x0), ('est', x0 + L)):
            dw = gable_door.get(side, (0.0, 0.0))[0]
            for yy in gable_post_positions(W, m2ft(v.get('entraxe_potelets', 5.0)), dw,
                                           max(pw, m2ft(0.30))):
                ht = roof_line(yy) - under
                if ht <= m2ft(0.5):
                    continue
                fi = doc.Create.NewFamilyInstance(DB.XYZ(xg, y0 + yy, z0), post_symbol, level,
                                                  StructuralType.Column)
                col_bases.append((fi, post_symbol))
                try:
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(level.Id)
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set(ht)
                except Exception:
                    pass
                tag_element(fi)
                nb += 1
        log.append(u"Potelets de pignon : {0} x {1} (entraxe maxi {2:g} m)".format(
            nb, symbol_label(post_symbol), v.get('entraxe_potelets', 5.0)))

    # ---- Platines de pied de poteau ---------------------------------------
    # 1) connexion acier Revit (StructuralConnectionHandler) si un type existe ;
    # 2) sinon famille de semelle rectangulaire dupliquée à la taille du
    #    poteau + débord, épaisseur de platine, matériau acier, dessus au niveau.
    plate = plate or {}
    if v.get('avec_platines') and col_bases:
        deb = m2ft(v.get('plat_deb', 75) / 1000.0)
        ep = m2ft(v.get('plat_ep', 25) / 1000.0)
        nb_p, fails_p = 0, 0
        if plate.get('conn') is not None:
            from Autodesk.Revit.DB.Structure import StructuralConnectionHandler
            for fi, _sy in col_bases:
                try:
                    ids_ = List[DB.ElementId]()
                    ids_.Add(fi.Id)
                    ch_ = StructuralConnectionHandler.Create(doc, ids_, plate['conn'].Id)
                    tag_element(ch_)
                    nb_p += 1
                except Exception as ex:
                    fails_p += 1
                    if fails_p == 1:
                        log.append(u"Platine (connexion) non créée : {0}".format(ex))
            log.append(u"Platines : {0} connexions « {1} »".format(nb_p, elem_name(plate['conn'])))
        elif plate.get('sym') is not None:
            psym = plate['sym']
            steel = get_material(u"Hangar - acier platines", [110, 112, 118])
            cache = {}
            for fi, sy in col_bases:
                try:
                    key = sy.Id.IntegerValue
                    if key not in cache:
                        bw = section_width(sy, m2ft(0.20)) + 2.0 * deb
                        bl = section_height(sy, m2ft(0.30)) + 2.0 * deb
                        nm = u"Hangar platine {0:.0f}x{1:.0f}x{2:.0f}".format(
                            ft2m(bw) * 1000, ft2m(bl) * 1000, ft2m(ep) * 1000)
                        pt_, ok_ = sized_type(psym, nm, [(FOOT_W, bw), (FOOT_L, bl), (FOOT_T, ep)])
                        for bip in (DB.BuiltInParameter.STRUCTURAL_MATERIAL_PARAM,
                                    DB.BuiltInParameter.MATERIAL_ID_PARAM):
                            try:
                                pm = pt_.get_Parameter(bip)
                                if pm is not None and not pm.IsReadOnly:
                                    pm.Set(steel.Id)
                                    break
                            except Exception:
                                pass
                        if not pt_.IsActive:
                            pt_.Activate()
                            doc.Regenerate()
                        cache[key] = (pt_, ok_)
                    pt_, ok_ = cache[key]
                    lp_ = fi.Location.Point
                    is_found = pt_.Category is not None and pt_.Category.Id.IntegerValue == int(
                        DB.BuiltInCategory.OST_StructuralFoundation)
                    pl_ = doc.Create.NewFamilyInstance(DB.XYZ(lp_.X, lp_.Y, z0), pt_, level,
                                                       StructuralType.Footing if is_found else StructuralType.NonStructural)
                    set_double(pl_, [u"Décalage", u"Offset", u"Hauteur de décalage"], 0.0,
                               (DB.BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM,
                                DB.BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM))
                    rot = 0.0
                    try:
                        rot = fi.Location.Rotation
                    except Exception:
                        pass
                    if abs(rot) > 1e-6:
                        DB.ElementTransformUtils.RotateElement(
                            doc, pl_.Id, DB.Line.CreateBound(DB.XYZ(lp_.X, lp_.Y, z0), DB.XYZ(lp_.X, lp_.Y, z0 + 1.0)), rot)
                    tag_element(pl_)
                    nb_p += 1
                except Exception as ex:
                    fails_p += 1
                    if fails_p == 1:
                        log.append(u"Platine non créée : {0}".format(ex))
            log.append(u"Platines : {0} (famille {1}, épaisseur {2:g} mm, débord {3:g} mm, acier)".format(
                nb_p, psym.FamilyName, v.get('plat_ep', 25), v.get('plat_deb', 75)))
            if any(not c[1] for c in cache.values()):
                log.append(u"ATTENTION : dimensions de platine non modifiables dans la famille, vérifier")
        else:
            log.append(u"Platines non créées : aucune connexion acier ni famille de semelle rectangulaire")

    # ---- Fondations : semelles isolées + fûts ----------------------------
    # Une semelle carrée centrée sous chaque poteau de portique et chaque
    # potelet de pignon. Le dessus de semelle (arase) est à fond_p sous le
    # niveau ; un fût en béton remonte de l'arase jusqu'au niveau.
    if v.get('avec_fondations'):
        fh = m2ft(v.get('fond_h', 0.5))
        fp = m2ft(v.get('fond_p', 0.3))
        supports = []          # (x, y, côté semelle, côté fût, libellé)
        if col_symbol is not None:
            pier_c = max(m2ft(0.40), 2.0 * chc + m2ft(0.20))
            for x in xs:
                for yy in ((y0 + W,) if int_s else (y0, y0 + W)):
                    supports.append((x, yy, m2ft(v.get('fond_a', 1.5)), pier_c, u"poteau"))
        if post_symbol is not None:
            pier_p = max(m2ft(0.30), section_height(post_symbol, m2ft(0.20)) + m2ft(0.20))
            pw_f = section_height(post_symbol, m2ft(0.20))
            for side, xg in (('ouest', x0), ('est', x0 + L)):
                dw = gable_door.get(side, (0.0, 0.0))[0]
                for yy in gable_post_positions(W, m2ft(v.get('entraxe_potelets', 5.0)), dw,
                                               max(pw_f, m2ft(0.30))):
                    if roof_line(yy) - under > m2ft(0.5):
                        supports.append((xg, y0 + yy, m2ft(v.get('fond_b', 0.8)), pier_p, u"potelet"))
        if not supports:
            log.append(u"Fondations non créées : il faut des poteaux ou des potelets")
        elif foot_symbol is None:
            log.append(u"Fondations non créées : aucune famille de semelle isolée "
                       u"(en charger une, par exemple depuis la bibliothèque Revit : Fondations).")
        else:
            nb_f, fails_f, nb_p = 0, 0, 0
            vol = 0.0
            foot_cache, pier_cache = {}, {}
            for (fx, fy, a, c, what) in supports:
                try:
                    # --- semelle : famille de fondation isolée Revit ---
                    key_f = (round(a, 4), round(fh, 4))
                    if key_f not in foot_cache:
                        nm = u"Hangar {0:.0f}x{0:.0f}x{1:.0f}".format(ft2m(a) * 1000, ft2m(fh) * 1000)
                        foot_cache[key_f] = sized_type(foot_symbol, nm,
                                                       [(FOOT_W, a), (FOOT_L, a), (FOOT_T, fh)])
                    sym_f = foot_cache[key_f][0]
                    if not sym_f.IsActive:
                        sym_f.Activate()
                        doc.Regenerate()
                    fi = doc.Create.NewFamilyInstance(DB.XYZ(fx, fy, z0), sym_f, level,
                                                      StructuralType.Footing)
                    # dessus de semelle à l'arase (-fp sous le niveau)
                    set_double(fi, ["Height Offset From Level", "Décalage de hauteur par rapport au niveau"],
                               -fp, (DB.BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM,
                                     DB.BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM))
                    tag_element(fi)
                    vol += ft2m(a) * ft2m(a) * ft2m(fh)
                    nb_f += 1
                except Exception as ex:
                    fails_f += 1
                    log.append(u"Semelle sous {0} non créée : {1}".format(what, ex))
                    continue
                # --- fût : famille de poteau béton Revit ---
                if fp > m2ft(0.01) and pier_symbol is not None:
                    try:
                        hc_ = min(c, a)
                        key_p = round(hc_, 4)
                        if key_p not in pier_cache:
                            nm = u"Hangar fût {0:.0f}x{0:.0f}".format(ft2m(hc_) * 1000)
                            pier_cache[key_p] = sized_type(pier_symbol, nm, [(PIER_B, hc_), (PIER_H, hc_)])
                        sym_p = pier_cache[key_p][0]
                        if not sym_p.IsActive:
                            sym_p.Activate()
                            doc.Regenerate()
                        pc = doc.Create.NewFamilyInstance(DB.XYZ(fx, fy, z0), sym_p, level,
                                                          StructuralType.Column)
                        try:
                            pc.get_Parameter(DB.BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM).Set(-fp)
                            pc.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(level.Id)
                            pc.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set(0.0)
                        except Exception:
                            pass
                        tag_element(pc)
                        vol += ft2m(hc_) * ft2m(hc_) * ft2m(fp)
                        nb_p += 1
                    except Exception as ex:
                        log.append(u"Fût sous {0} non créé : {1}".format(what, ex))
            txt = (u"Fondations : {0} semelles isolées {1} ({2:g} m sous poteau, {3:g} m sous potelet, "
                   u"ép. {4:g} m, arase à -{5:g} m)").format(
                nb_f, symbol_label(foot_symbol), v.get('fond_a', 1.5), v.get('fond_b', 0.8),
                v.get('fond_h', 0.5), v.get('fond_p', 0.3))
            if fp > m2ft(0.01):
                if pier_symbol is not None:
                    txt += u" ; {0} fûts {1}".format(nb_p, symbol_label(pier_symbol))
                else:
                    txt += u" ; fûts non créés : aucune famille de poteau béton (chargée ou en bibliothèque)"
            txt += u" ; béton ≈ {0:.1f} m³".format(vol)
            log.append(txt)
            if any(not ok for (_t, ok) in foot_cache.values()):
                log.append(u"ATTENTION : cotes du type de semelle non modifiables, vérifier les dimensions")
            if fails_f:
                log.append(u"ATTENTION : {0} semelles non créées".format(fails_f))

    # ---- Couvertines : relief de mur Revit en tête des acrotères ----------
    if acro and v.get('avec_couv'):
        if sweep_type is None:
            log.append(u"Couvertines non créées : aucun type de relief de mur dans le projet "
                       u"(Architecture → Mur → Relief : créer un type, ou Transférer les normes du projet).")
        else:
            ctype = sweep_type
            try:
                nm = u"Hangar - couvertine"
                same = [t for t in collect_sweep_types() if elem_name(t) == nm]
                ctype = same[0] if same else sweep_type.Duplicate(nm)
                mat_c = get_material(u"Hangar - couvertine", v.get('couleur_eaux', DEF_COL_EAUX))
                for pn in ("Material", "Matériau"):
                    pm = ctype.LookupParameter(pn)
                    if pm is not None and not pm.IsReadOnly:
                        pm.Set(mat_c.Id)
                        break
                if coping_profile is not None:
                    pp = ctype.get_Parameter(DB.BuiltInParameter.PROFILE_PARAM) if hasattr(
                        DB.BuiltInParameter, 'PROFILE_PARAM') else None
                    if pp is None:
                        pp = ctype.LookupParameter("Profile") or ctype.LookupParameter("Profil")
                    if pp is not None and not pp.IsReadOnly:
                        pp.Set(coping_profile.Id)
            except Exception:
                ctype = sweep_type
            doc.Regenerate()
            nb_c, fails_c = 0, 0
            top_name = [ly[0] for ly in layers if ly[6]][0]
            for side in parapet_sides:
                wpar = walls.get((top_name, side))
                if wpar is None:
                    continue
                try:
                    info = DB.WallSweepInfo(DB.WallSweepType.Sweep, False)
                    if coping_profile is not None:
                        info.ProfileId = coping_profile.Id
                    info.DistanceMeasuredFrom = DB.WallSweepDistanceMeasuredFrom.Top
                    info.Distance = 0.0
                    info.WallSide = DB.WallSide.Exterior
                    info.WallOffset = 0.0
                    sw = DB.WallSweep.Create(wpar[0], ctype.Id, info)
                    tag_element(sw)
                    nb_c += 1
                except Exception as ex:
                    fails_c += 1
                    if fails_c == 1:
                        log.append(u"Couvertine non créée ({0}) : {1}".format(side, ex))
            log.append(u"Couvertines : {0} (type {1}{2})".format(
                nb_c, elem_name(ctype),
                u", profil " + symbol_label(coping_profile) if coping_profile is not None else u""))

    # ---- Auvents : toits Revit (type de la couverture) + consoles ---------
    if v.get('avec_auvent'):
        if roof_type is None:
            log.append(u"Auvents non créés : il faut un type de toit (couverture)")
        else:
            mode_a = int(v.get('auv_cote', 0))
            za = z0 + m2ft(v.get('auv_h', 4.0))
            dep = m2ft(v.get('auv_p', 2.0))
            drop = dep * math.tan(math.radians(v.get('auv_pente', 8)))
            la = m2ft(v.get('auv_l', 0.0))
            view_a = plan_view_for_refplane()
            cons_sym = truss_symbol or purlin_symbol
            rt_a = roof_thickness(roof_type, m2ft(0.2))
            ch_a = section_height(cons_sym, m2ft(0.2)) if cons_sym is not None else 0.0
            jobs = []      # (côté, axe 'y' ou 'x', position du nu, sens, début, fin)
            if mode_a in (0, 2) and not int_s:
                jobs.append((u"sud", 'y', y0 - face, -1.0))
            if mode_a in (1, 2) and not int_n:
                jobs.append((u"nord", 'y', y0 + W + face, 1.0))
            if mode_a == 3:
                gsides = []
                if v['door_mode'] in (1, 3):
                    gsides.append(u"ouest")
                if v['door_mode'] in (2, 3):
                    gsides.append(u"est")
                if not gsides:
                    gsides = [u"ouest", u"est"]
                for gs in gsides:
                    jobs.append((gs, 'x', (x0 - face) if gs == u"ouest" else (x0 + L + face),
                                 -1.0 if gs == u"ouest" else 1.0))
            nb_a, nb_k = 0, 0
            for k_a, (side, ax, f0, sg) in enumerate(jobs):
                try:
                    if ax == 'y':
                        full0, full1 = x0 - face, x0 + L + face
                    else:
                        full0, full1 = y0 - face, y0 + W + face
                    if la > 1e-3:
                        mid = (full0 + full1) / 2.0
                        a0, a1 = mid - la / 2.0, mid + la / 2.0
                    elif ax == 'x' and v['door_mode'] != 0:
                        mid = y0 + W / 2.0
                        hw = m2ft(v['porte_l']) / 2.0 + m2ft(0.6)
                        a0, a1 = mid - hw, mid + hw
                    else:
                        a0, a1 = full0, full1
                    # plan vertical perpendiculaire à l'auvent, profil = une pente
                    if ax == 'y':
                        rpa = doc.Create.NewReferencePlane(pt(a0, y0, z0), pt(a0, y0 + W, z0), DB.XYZ(0, 0, 1), view_a)
                        q1 = pt(a0, f0, za)
                        q2 = pt(a0, f0 + sg * dep, za - drop)
                        nrm = rpa.Normal.X
                    else:
                        rpa = doc.Create.NewReferencePlane(pt(x0, a0, z0), pt(x0 + L, a0, z0), DB.XYZ(0, 0, 1), view_a)
                        q1 = pt(f0, a0, za)
                        q2 = pt(f0 + sg * dep, a0, za - drop)
                        nrm = rpa.Normal.Y
                    try:
                        rpa.Name = RP_NAME + nef_tag + u"_AUVENT_{0}".format(k_a)
                    except Exception:
                        pass
                    prof_a = DB.CurveArray()
                    prof_a.Append(DB.Line.CreateBound(q1, q2))
                    ln = a1 - a0
                    s_a, e_a = (0.0, ln) if nrm >= 0 else (-ln, 0.0)
                    ra = doc.Create.NewExtrusionRoof(prof_a, rpa, level, roof_type, s_a, e_a)
                    tag_element(ra)
                    nb_a += 1
                    # consoles : une par poteau (long-pan) ou tous les 3 m environ
                    if cons_sym is not None:
                        if ax == 'y':
                            cx = [x for x in xs if a0 - 1e-3 <= x <= a1 + 1e-3] or [a0 + 0.3, a1 - 0.3]
                        else:
                            n_c = max(1, int(math.ceil(ln / m2ft(3.0))))
                            cx = [a0 + m2ft(0.2) + (ln - m2ft(0.4)) * i / float(n_c) for i in range(n_c + 1)]
                        zc = za - ch_a / 2.0
                        for c_ in cx:
                            if ax == 'y':
                                pa, pb = DB.XYZ(c_, f0, zc), DB.XYZ(c_, f0 + sg * (dep - m2ft(0.05)), zc - drop)
                            else:
                                pa, pb = DB.XYZ(f0, c_, zc), DB.XYZ(f0 + sg * (dep - m2ft(0.05)), c_, zc - drop)
                            if place_member(pa, pb, cons_sym, level, False, True) is not None:
                                nb_k += 1
                except Exception as ex:
                    log.append(u"Auvent {0} non créé : {1}".format(side, ex))
            log.append(u"Auvents : {0} ({1}, avancée {2:g} m, pente {3:g}°), consoles : {4}{5}".format(
                nb_a, AUV_MODES[mode_a], v.get('auv_p', 2.0), v.get('auv_pente', 8), nb_k,
                u" (" + symbol_label(cons_sym) + u")" if cons_sym is not None else
                u" (aucun profil : choisir un profil de ferme ou de panne)"))

    # ---- Bandeaux de rive : bordures de toit Revit ------------------------
    if v.get('avec_bandeau'):
        if roof is None:
            log.append(u"Bandeaux de rive non créés : il faut une couverture")
        elif fascia_type is None:
            log.append(u"Bandeaux de rive non créés : aucun type de bordure de toit dans le projet "
                       u"(Toit → Bordure de toit pour en créer un, ou Transférer les normes du projet).")
        else:
            btype = fascia_type
            try:
                nm = u"Hangar - bandeau de rive"
                same = [t for t in collect_fascia_types() if elem_name(t) == nm]
                btype = same[0] if same else fascia_type.Duplicate(nm)
                mat_b = get_material(u"Hangar - bandeau", v.get('couleur_bardage', DEF_COL_BARD))
                for pn in ("Material", "Matériau"):
                    pm = btype.LookupParameter(pn)
                    if pm is not None and not pm.IsReadOnly:
                        pm.Set(mat_b.Id)
                        break
            except Exception:
                btype = fascia_type
            doc.Regenerate()
            nb_b = 0
            groups = []
            if acro_all:
                log.append(u"Bandeaux de rive : aucune rive visible (acrotères sur les 4 côtés)")
            else:
                rakes = roof_rake_refs(roof, [x0 - ovg, x0 + L + ovg], y0 + W / 2.0)
                for xv in (x0 - ovg, x0 + L + ovg):
                    if rakes.get(xv):
                        groups.append(rakes[xv])
                    else:
                        log.append(u"Bandeau de rive {0} : rive introuvable".format(
                            u"ouest" if xv < x0 else u"est"))
                if int(v.get('band_mode', 0)) == 1:
                    if acro:
                        log.append(u"Bandeaux d'égout non créés : égouts derrière les acrotères")
                    else:
                        eav = roof_eave_refs(roof, y0 - ovy_s, y0 + W + ovy_n)
                        for sd_ in (u"sud", u"nord"):
                            if eav.get(sd_) and not interior(sd_):
                                groups.append(eav[sd_])
            for refs in groups:
                try:
                    ra = DB.ReferenceArray()
                    for rf in refs:
                        ra.Append(rf)
                    fa = doc.Create.NewFascia(btype, ra)
                    tag_element(fa)
                    nb_b += 1
                except Exception:
                    for rf in refs:     # une arête à la fois
                        try:
                            fa = doc.Create.NewFascia(btype, rf)
                            tag_element(fa)
                            nb_b += 1
                        except Exception as ex:
                            log.append(u"Bandeau non créé : {0}".format(ex))
            if groups:
                log.append(u"Bandeaux : {0} ({1}, type {2})".format(
                    nb_b, BAND_MODES[int(v.get('band_mode', 0))], elem_name(fascia_type)))

    # ---- Ponts roulants : corbeaux + poutres de roulement + pont ---------
    # Calage (tout est déduit des sections réelles des types choisis) :
    #   dessus de rail = pr_h ; dessus de poutre de roulement = pr_h - rail ;
    #   axe de poutre de roulement à pr_excent de l'axe des poteaux (ajusté
    #   pour que la semelle ne touche pas le poteau) ; corbeau sous la poutre,
    #   du nu intérieur du poteau jusqu'au nu extérieur de la poutre ;
    #   sommiers posés sur le rail ; poutre(s) du pont posée(s) sur les
    #   sommiers ; contrôle du gabarit sous les fermes.
    crane = crane or {}
    if v.get('avec_pr'):
        rw_sym, brk_sym = crane.get('rw'), crane.get('brk')
        pg_sym, ec_sym, cr_sym = crane.get('pg'), crane.get('ec'), crane.get('family')
        for sy_ in (rw_sym, brk_sym, pg_sym, ec_sym, cr_sym):
            if sy_ is not None and not sy_.IsActive:
                sy_.Activate()
        doc.Regenerate()
        h_rail = m2ft(v.get('pr_rail', 50) / 1000.0)
        z_rail = z0 + m2ft(v.get('pr_h', 6.0))          # dessus de rail
        z_rw_top = z_rail - h_rail                       # dessus de poutre de roulement
        rw_h = section_height(rw_sym, m2ft(0.30)) if rw_sym is not None else 0.0
        rw_b = section_width(rw_sym, m2ft(0.30)) if rw_sym is not None else 0.0
        bk_h = section_height(brk_sym, m2ft(0.20)) if brk_sym is not None else 0.0
        bk_b = section_width(brk_sym, m2ft(0.20)) if brk_sym is not None else 0.0
        exc = m2ft(v.get('pr_excent', 0.6))
        exc_min = chc + rw_b / 2.0 + m2ft(0.03)
        if exc < exc_min:
            log.append(u"Pont roulant : excentrement porté de {0:.3f} à {1:.3f} m "
                       u"(la semelle de la poutre de roulement touchait le poteau)".format(
                           ft2m(exc), ft2m(exc_min)))
            exc = exc_min
        y_rw = (y0 + exc, y0 + W - exc)                  # axes des poutres de roulement
        span = W - 2.0 * exc                             # portée du pont
        nb_rw, nb_bk = 0, 0
        if rw_sym is None:
            log.append(u"Poutres de roulement non créées : aucun profil choisi")
        else:
            z_rw = z_rw_top - rw_h / 2.0
            for yr in y_rw:
                for i in range(len(xs) - 1):
                    fi = place_member(DB.XYZ(xs[i], yr, z_rw), DB.XYZ(xs[i + 1], yr, z_rw),
                                      rw_sym, level, False, False)
                    if fi is not None:
                        center_justify(fi)
                        nb_rw += 1
            log.append(u"Poutres de roulement : {0} x {1} (dessus à {2:.3f} m, axe à {3:.3f} m des files, "
                       u"portée du pont {4:.3f} m)".format(nb_rw, symbol_label(rw_sym),
                                                           ft2m(z_rw_top - z0), ft2m(exc), ft2m(span)))
        if brk_sym is None:
            log.append(u"Corbeaux non créés : aucun profil choisi")
        elif rw_sym is not None:
            z_bk = z_rw_top - rw_h - bk_h / 2.0         # dessus de corbeau = dessous de poutre
            for k_, yr in enumerate(y_rw):
                sg = 1.0 if k_ == 0 else -1.0
                ya_b = (y0 if k_ == 0 else y0 + W) + sg * chc            # nu intérieur du poteau
                yb_b = yr + sg * (rw_b / 2.0 + m2ft(0.02))               # nu extérieur de la poutre
                for x_ in xs:
                    fi = place_member(DB.XYZ(x_, ya_b, z_bk), DB.XYZ(x_, yb_b, z_bk),
                                      brk_sym, level, False, True)
                    if fi is not None:
                        center_justify(fi)
                        nb_bk += 1
            log.append(u"Corbeaux : {0} x {1} (longueur {2:.3f} m)".format(
                nb_bk, symbol_label(brk_sym), ft2m(abs(yb_b - ya_b))))
        # Contreventement de roulement : palées en croix dans le plan des files,
        # du pied des poteaux au dessous des corbeaux (efforts longitudinaux de
        # freinage), et poutre de freinage horizontale au niveau du rail.
        mode_cv = int(v.get('pr_cv', 1))
        if (mode_cv or v.get('pr_frein')) and brace_symbol is None:
            log.append(u"Contreventement de roulement non créé : choisir un profil de contreventement")
        elif rw_sym is not None:
            if not brace_symbol.IsActive:
                brace_symbol.Activate()
                doc.Regenerate()
            nb_cv, nb_fr = 0, 0
            if mode_cv:
                bays_r = braced_bays(len(xs) - 1, mode_cv - 1)
                z_lo = z0 + m2ft(0.30)
                z_hi = z_rw_top - rw_h - bk_h - m2ft(0.05)
                for yl in ((y0 + W,) if int_s else (y0, y0 + W)):
                    for b_ in bays_r:
                        xa_c, xb_c = xs[b_], xs[b_ + 1]
                        for p_, q_ in ((DB.XYZ(xa_c, yl, z_lo), DB.XYZ(xb_c, yl, z_hi)),
                                       (DB.XYZ(xb_c, yl, z_lo), DB.XYZ(xa_c, yl, z_hi))):
                            if place_member(p_, q_, brace_symbol, level, True, True) is not None:
                                nb_cv += 1
                if v.get('avec_cv') and v.get('cv_longpans'):
                    log.append(u"NOTE : palées de long-pan et de roulement dans le même plan : "
                               u"vérifier les travées en commun")
            if v.get('pr_frein'):
                z_fr = z_rw_top - m2ft(0.02) - section_height(brace_symbol, m2ft(0.08)) / 2.0
                for k_, yr in enumerate(y_rw):
                    yl = y0 if k_ == 0 else y0 + W
                    for i in range(len(xs) - 1):
                        xm_ = (xs[i] + xs[i + 1]) / 2.0
                        for xa_f, xb_f in ((xs[i], xm_), (xm_, xs[i + 1])):
                            ya_f, yb_f = (yl, yr) if (xa_f == xs[i]) else (yr, yl)
                            if place_member(DB.XYZ(xa_f, ya_f, z_fr), DB.XYZ(xb_f, yb_f, z_fr),
                                            brace_symbol, level, True, True) is not None:
                                nb_fr += 1
            log.append(u"Contreventement de roulement : {0} diagonales de palées ({1}), "
                       u"{2} barres de poutre de freinage ({3})".format(
                           nb_cv, PRCV_MODES[mode_cv], nb_fr, symbol_label(brace_symbol)))
        # Pont : position le long du hangar, sans dépasser les butées
        emp = m2ft(v.get('pr_emp', 2.5))
        x_lo, x_hi = x0 + emp / 2.0 + m2ft(0.3), x0 + L - emp / 2.0 - m2ft(0.3)
        x_c = x_lo + (x_hi - x_lo) * max(0.0, min(1.0, v.get('pr_pos', 50) / 100.0))
        bip_ = int(v.get('pr_type', 0)) == 1
        top_bridge = z_rail
        if cr_sym is not None:
            try:
                ctype, ok_c = sized_type(cr_sym, u"Hangar pont {0:.2f} m".format(ft2m(span)), [
                    ([u"Portée", u"Portee", u"Span", u"Span Length", u"Longueur portée", u"L"], span)])
                if not ctype.IsActive:
                    ctype.Activate()
                    doc.Regenerate()
                fi = doc.Create.NewFamilyInstance(DB.XYZ(x_c, y0 + W / 2.0, z0), ctype, level,
                                                  StructuralType.NonStructural)
                set_double(fi, [u"Décalage", u"Offset", u"Élévation depuis le niveau", u"Elevation from Level"],
                           z_rail - z0, (DB.BuiltInParameter.INSTANCE_ELEVATION_PARAM,
                                         DB.BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM))
                tag_element(fi)
                doc.Regenerate()
                bb = fi.get_BoundingBox(None)
                if bb is not None:
                    top_bridge = bb.Max.Z
                    # la famille doit porter sur les deux rails : sinon on la tourne
                    if (bb.Max.Y - bb.Min.Y) < (bb.Max.X - bb.Min.X) and span > emp:
                        DB.ElementTransformUtils.RotateElement(
                            doc, fi.Id, DB.Line.CreateBound(DB.XYZ(x_c, y0 + W / 2.0, z0),
                                                            DB.XYZ(x_c, y0 + W / 2.0, z0 + 1.0)),
                            math.pi / 2.0)
                log.append(u"Pont roulant : famille {0} à {1:.2f} m du pignon ouest{2}".format(
                    symbol_label(ctype), ft2m(x_c - x0),
                    u"" if ok_c else u" (ATTENTION : portée non réglable dans la famille, vérifier)"))
            except Exception as ex:
                log.append(u"Pont roulant (famille) non posé : {0}".format(ex))
        else:
            ec_h = section_height(ec_sym, m2ft(0.20)) if ec_sym is not None else 0.0
            ec_b = section_width(ec_sym, m2ft(0.08)) if ec_sym is not None else 0.0
            pg_h = section_height(pg_sym, m2ft(0.40)) if pg_sym is not None else 0.0
            pg_b = section_width(pg_sym, m2ft(0.20)) if pg_sym is not None else 0.0
            n_parts = 0
            if ec_sym is not None:
                z_ec = z_rail + ec_h / 2.0                       # sommier posé sur le rail
                for yr in y_rw:
                    fi = place_member(DB.XYZ(x_c - emp / 2.0, yr, z_ec), DB.XYZ(x_c + emp / 2.0, yr, z_ec),
                                      ec_sym, level, False, True)
                    if fi is not None:
                        center_justify(fi)
                        n_parts += 1
            top_ec = z_rail + ec_h
            if pg_sym is not None:
                # poutre posée sur les sommiers : elle passe au-dessus des rails
                # et des poutres de roulement sans les toucher
                z_pg = top_ec + pg_h / 2.0 if ec_sym is not None else z_rail + m2ft(0.02) + pg_h / 2.0
                gx = [x_c] if not bip_ else [x_c - (emp / 2.0 - pg_b / 2.0 - m2ft(0.15)),
                                             x_c + (emp / 2.0 - pg_b / 2.0 - m2ft(0.15))]
                for gx_ in gx:
                    fi = place_member(DB.XYZ(gx_, y_rw[0] - ec_b / 2.0, z_pg),
                                      DB.XYZ(gx_, y_rw[1] + ec_b / 2.0, z_pg), pg_sym, level, False, True)
                    if fi is not None:
                        center_justify(fi)
                        n_parts += 1
                top_bridge = max(top_ec, z_pg + pg_h / 2.0)
            else:
                top_bridge = top_ec
            log.append(u"Pont roulant {0} : {1} profilés (poutre {2}, sommiers {3}), portée {4:.3f} m, "
                       u"à {5:.2f} m du pignon ouest".format(
                           PR_MODES[1 if bip_ else 0], n_parts,
                           symbol_label(pg_sym) if pg_sym is not None else u"-",
                           symbol_label(ec_sym) if ec_sym is not None else u"-", ft2m(span), ft2m(x_c - x0)))
        # Gabarit : le pont doit passer sous les fermes (membrure inférieure)
        tr_h = section_height(truss_symbol, m2ft(0.2)) if truss_symbol is not None else 0.0
        z_low = z0 + He - tr_h / 2.0
        marge = z_low - top_bridge
        if marge < m2ft(0.10):
            log.append(u"ATTENTION : le pont roulant touche les fermes (marge {0:.0f} mm, "
                       u"100 mm mini) : baisser le dessus de rail".format(ft2m(marge) * 1000))
        else:
            log.append(u"Gabarit pont / fermes : {0:.0f} mm".format(ft2m(marge) * 1000))
        if v.get('avec_passerelle') and abs(v.get('pass_h', 3.5) - v.get('pr_h', 6.0)) < 2.2:
            log.append(u"ATTENTION : passerelle et poutres de roulement dans la même zone, vérifier")

    # ---- Passerelles : niveau + sol + ossature + garde-corps (Revit) -----
    if v.get('avec_passerelle'):
        hpas = m2ft(v.get('pass_h', 3.5))
        wp = m2ft(v.get('pass_w', 1.2))
        ew = m2ft(v.get('esc_w', 1.0))
        lvp = None
        try:
            lvp = DB.Level.Create(doc, level.Elevation + hpas)
            try:
                lvp.Name = LVL_PASS + u" +{0:.2f}{1}".format(ft2m(hpas), nef_tag)
            except Exception:
                pass
        except Exception as ex:
            log.append(u"Niveau de passerelle non créé : {0}".format(ex))
        mode_p = int(v.get('pass_cote', 0))
        sides_p = [u"sud", u"nord"] if mode_p == 2 else ([u"nord"] if mode_p == 1 else [u"sud"])
        sides_p = [sd for sd in sides_p if not interior(sd)]
        ft_p = pass_floor if pass_floor is not None else floor_type
        ft_th = roof_thickness(ft_p, m2ft(0.05)) if ft_p is not None else 0.0
        bsym = purlin_symbol or truss_symbol
        bh = section_height(bsym, m2ft(0.15)) if bsym is not None else 0.0
        psym = post_symbol or col_symbol
        lp = m2ft(v.get('pass_l', 0.0))
        xa_, xb_ = x0 + chc, x0 + L - chc
        if lp > 1e-3 and lp < xb_ - xa_:
            xm_ = (xa_ + xb_) / 2.0
            xa_, xb_ = xm_ - lp / 2.0, xm_ + lp / 2.0
        riser, tread = stair_rules(stair_type)
        nr = int(math.ceil(hpas / riser - 1e-6))
        run_len = (nr - 1) * tread
        nb_f, nb_r, nb_s = 0, 0, 0
        zf = z0 + hpas
        for k_p, side in enumerate(sides_p):
            if side == u"sud":
                yw, ye, sg = y0 + chc, y0 + chc + wp, 1.0      # mur -> bord libre
            else:
                yw, ye, sg = y0 + W - chc, y0 + W - chc - wp, -1.0
            ya_, yb_ = min(yw, ye), max(yw, ye)
            # escalier : côté choisi, l'autre passerelle à l'opposé
            west = (int(v.get('esc_pos', 0)) == 0) != (k_p == 1)
            xs_c = (xa_ + ew / 2.0 + m2ft(0.15)) if west else (xb_ - ew / 2.0 - m2ft(0.15))
            # sol
            if ft_p is None or lvp is None:
                log.append(u"Passerelle {0} : sol non créé (aucun type de sol / niveau)".format(side))
            else:
                try:
                    cs_ = [pt(xa_, ya_, zf), pt(xb_, ya_, zf), pt(xb_, yb_, zf), pt(xa_, yb_, zf)]
                    lp_ = DB.CurveLoop()
                    for i in range(4):
                        lp_.Append(DB.Line.CreateBound(cs_[i], cs_[(i + 1) % 4]))
                    ll_ = List[DB.CurveLoop]()
                    ll_.Add(lp_)
                    fl_ = DB.Floor.Create(doc, ll_, ft_p.Id, lvp.Id)
                    tag_element(fl_)
                    nb_f += 1
                except Exception as ex:
                    log.append(u"Passerelle {0} : sol non créé : {1}".format(side, ex))
            # ossature : poutres transversales + longrine de rive + poteaux
            if bsym is not None:
                zb = zf - ft_th - bh / 2.0
                xb_list = [x for x in xs if xa_ - 1e-3 <= x <= xb_ + 1e-3]
                for x_ in sorted(set([xa_, xb_] + xb_list)):
                    place_member(DB.XYZ(x_, yw, zb), DB.XYZ(x_, ye, zb), bsym, level, False, True)
                place_member(DB.XYZ(xa_, ye, zb), DB.XYZ(xb_, ye, zb), bsym, level, False, True)
                if psym is not None:
                    for x_ in sorted(set([xa_, xb_] + xb_list)):
                        try:
                            fi = doc.Create.NewFamilyInstance(DB.XYZ(x_, ye - sg * m2ft(0.1), z0), psym, level,
                                                              StructuralType.Column)
                            fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(level.Id)
                            fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set(
                                hpas - ft_th - bh)
                            tag_element(fi)
                        except Exception:
                            pass
            # garde-corps : bord libre (interrompu à l'arrivée de l'escalier) + extrémités
            if rail_type is None or lvp is None:
                if k_p == 0:
                    log.append(u"Garde-corps non créés : aucun type de garde-corps dans le projet")
            else:
                g0, g1 = xs_c - ew / 2.0, xs_c + ew / 2.0
                runs_r = [[pt(xa_, yw, zf), pt(xa_, ye, zf), pt(g0, ye, zf)],
                          [pt(g1, ye, zf), pt(xb_, ye, zf), pt(xb_, yw, zf)]]
                for pts_r in runs_r:
                    try:
                        cl_ = DB.CurveLoop()
                        for i in range(len(pts_r) - 1):
                            if pts_r[i].DistanceTo(pts_r[i + 1]) > m2ft(0.05):
                                cl_.Append(DB.Line.CreateBound(pts_r[i], pts_r[i + 1]))
                        from Autodesk.Revit.DB.Architecture import Railing
                        rl_ = Railing.Create(doc, cl_, rail_type.Id, lvp.Id)
                        tag_element(rl_)
                        nb_r += 1
                    except Exception as ex:
                        log.append(u"Garde-corps {0} non créé : {1}".format(side, ex))
            # escalier : volée perpendiculaire, arrivée sur le bord libre
            if lvp is not None:
                p1 = DB.XYZ(xs_c, ye, z0)
                p0 = DB.XYZ(xs_c, ye + sg * run_len, z0)
                build_hangar.stairs_jobs.append({'base': level, 'top': lvp, 'p0': p0, 'p1': p1, 'w': ew,
                                                 'type': stair_type, 'rail': rail_type, 'side': side,
                                                 'len': run_len, 'nr': nr})
                nb_s += 1
        log.append(u"Passerelles : {0} ({1}, plancher à {2:g} m, largeur {3:g} m{4})".format(
            nb_f, PASS_MODES[mode_p], v.get('pass_h', 3.5), v.get('pass_w', 1.2),
            u", sol " + elem_name(ft_p) if ft_p is not None else u""))
        if rail_type is not None:
            log.append(u"Garde-corps : {0} x {1}".format(nb_r, elem_name(rail_type)))

    # ---- Lanterneaux (fenêtres de toit hébergées par la couverture) -----
    if v.get('avec_lant'):
        if roof is None:
            log.append(u"Lanterneaux non créés : il faut une couverture")
        elif skylight_symbol is None:
            log.append(u"Lanterneaux non créés : aucune famille de lanterneau / fenêtre de toit "
                       u"(en charger une, par exemple depuis la bibliothèque Revit : Fenêtres).")
        else:
            ll, lh = m2ft(v.get('lant_l', 1.2)), m2ft(v.get('lant_h', 2.4))
            nm = u"Hangar lanterneau {0:.0f}x{1:.0f}".format(ft2m(ll) * 1000, ft2m(lh) * 1000)
            ltype, ok_l = sized_type(skylight_symbol, nm, [
                (["Width", "Largeur", "Largeur brute", "Rough Width"], ll,
                 (DB.BuiltInParameter.WINDOW_WIDTH, DB.BuiltInParameter.FAMILY_WIDTH_PARAM)),
                (["Height", "Hauteur", "Longueur", "Length", "Hauteur brute", "Rough Height"], lh,
                 (DB.BuiltInParameter.WINDOW_HEIGHT, DB.BuiltInParameter.FAMILY_HEIGHT_PARAM))])
            if not ltype.IsActive:
                ltype.Activate()
                doc.Regenerate()
            rangs = max(1, int(v.get('lant_rangs', 1)))
            pas = max(1, int(v.get('lant_pas', 1)))
            slope_l = (Hr - He) / (W / 2.0)
            nb_l, fails_l = 0, 0
            for i in range(0, len(xs) - 1, pas):
                xm = (xs[i] + xs[i + 1]) / 2.0
                for k in range(1, rangs + 1):
                    t = k / float(rangs + 1)          # position dans le versant
                    for yy in (W / 2.0 * t, W - W / 2.0 * t):
                        zz = z0 + roof_under(yy)
                        try:
                            fi = doc.Create.NewFamilyInstance(DB.XYZ(xm, y0 + yy, zz), ltype, roof,
                                                              level, StructuralType.NonStructural)
                            tag_element(fi)
                            nb_l += 1
                        except Exception:
                            try:
                                fi = doc.Create.NewFamilyInstance(DB.XYZ(xm, y0 + yy, zz), ltype, roof,
                                                                  StructuralType.NonStructural)
                                tag_element(fi)
                                nb_l += 1
                            except Exception as ex:
                                fails_l += 1
                                if fails_l == 1:
                                    log.append(u"Lanterneau non posé : {0}".format(ex))
            log.append(u"Lanterneaux : {0} x {1} ({2:g} x {3:g} m, {4} rangée(s) par versant, une travée sur {5})".format(
                nb_l, symbol_label(ltype), v.get('lant_l', 1.2), v.get('lant_h', 2.4), rangs, pas))
            if not ok_l:
                log.append(u"ATTENTION : dimensions du type de lanterneau non modifiables, vérifier")
            if fails_l:
                log.append(u"ATTENTION : {0} lanterneaux non posés (la famille doit être hébergée par un toit)".format(fails_l))

    # ---- Lisses de bardage ---------------------------------------------
    if girt_symbol is not None:
        if not girt_symbol.IsActive:
            girt_symbol.Activate()
            doc.Regenerate()
        soub_m = v.get('soubassement', 0.0) if bard_type is not None else 0.0
        zb = m2ft(soub_m + 0.15) if soub_m > 0.05 else m2ft(0.30)
        zt = He - m2ft(0.15)
        levels_l, step = girt_levels(zb, zt, m2ft(v.get('entraxe_lisses', 1.8)))
        off = chc + gd / 2.0          # axe de la lisse depuis l'axe des poteaux
        margin = m2ft(0.20)
        nb, fails = 0, 0

        def girt(p1, p2, normal):
            fi = place_member(p1, p2, girt_symbol, level, False, True)
            if fi is None:
                return 0
            center_justify(fi)
            # âme perpendiculaire à la paroi : la lisse travaille au vent
            rotate_section(fi, math.pi / 2.0, normal)
            return 1

        # long-pans (sud, nord) : une file continue par niveau
        for zz in levels_l:
            for yy, ny in [(y_, n_) for y_, n_, sd_ in ((y0 - off, -1.0, 'sud'), (y0 + W + off, 1.0, 'nord'))
                           if not interior(sd_)]:
                k = girt(DB.XYZ(x0, yy, z0 + zz), DB.XYZ(x0 + L, yy, z0 + zz), DB.XYZ(0.0, ny, 0.0))
                nb += k
                fails += 1 - k
        # pignons : niveaux prolongés sous les rampants, interrompus par la porte
        levels_g = list(levels_l)
        zz = levels_l[-1] + step
        while zz < Hr - margin:
            levels_g.append(zz)
            zz += step
        for side, xx, nx in (('ouest', x0 - off, -1.0), ('est', x0 + L + off, 1.0)):
            door = gable_door.get(side)
            for zz in levels_g:
                for ya, yb in gable_girt_spans(W, He - under, Hr - under, zz, margin, door):
                    k = girt(DB.XYZ(xx, y0 + ya, z0 + zz), DB.XYZ(xx, y0 + yb, z0 + zz),
                             DB.XYZ(nx, 0.0, 0.0))
                    nb += k
                    fails += 1 - k
            if door is not None:
                # chevêtre au-dessus de la porte
                k = girt(DB.XYZ(xx, y0 + yc_w - door[0] / 2.0, z0 + door[1] + gd / 2.0),
                         DB.XYZ(xx, y0 + yc_w + door[0] / 2.0, z0 + door[1] + gd / 2.0),
                         DB.XYZ(nx, 0.0, 0.0))
                nb += k
                fails += 1 - k
        log.append(u"Lisses de bardage : {0} barres en {1} ({2} niveaux en long-pan, pas {3:.2f} m{4})".format(
            nb, symbol_label(girt_symbol), len(levels_l), ft2m(step),
            u", bardage repoussé de {0:.0f} mm".format(ft2m(gd) * 1000.0) if bard_type is not None else u""))
        if fails:
            log.append(u"ATTENTION : {0} lisses non créées".format(fails))

    # ---- Gouttières et descentes d'eaux pluviales -------------------------
    # Uniquement des éléments Revit : gouttières (famille système Gouttière,
    # posée sur les arêtes d'égout) et descentes en canalisations.
    if v.get('avec_eaux'):
        if roof is None:
            log.append(u"Gouttières et descentes non créées : il faut une couverture")
        else:
            mat = get_material(u"Hangar - zinc", v.get('couleur_eaux', DEF_COL_EAUX))
            r = m2ft(v.get('desc_d', 100) / 2000.0)
            slope = (Hr - He) / (W / 2.0)
            z_edge = z0 + roof_under(-ovy)               # arête d'égout de la couverture
            downs = downpipe_positions(xs, v.get('descentes', 2), m2ft(0.4))
            nb_g, nb_d = 0, 0
            gut_type, edges = None, {}
            evac = int(v.get('evac_mode', 0))
            what_g = u"Chéneaux" if evac == 1 else u"Gouttières"
            if gutter_type is None:
                log.append(what_g + u" non créés : aucun type de gouttière dans le projet "
                           u"(Gérer → Transférer les normes du projet → Types de gouttière, "
                           u"ou Toit → Gouttière pour en créer un).")
            else:
                gut_type = gutter_type
                try:
                    nm = u"Hangar - chéneau" if evac == 1 else u"Hangar - gouttière"
                    same = [gt for gt in collect_gutter_types() if elem_name(gt) == nm]
                    gut_type = same[0] if same else gutter_type.Duplicate(nm)
                    for pn in ("Material", "Matériau"):
                        pm = gut_type.LookupParameter(pn)
                        if pm is not None and not pm.IsReadOnly:
                            pm.Set(mat.Id)
                            break
                except Exception:
                    gut_type = gutter_type
                doc.Regenerate()
                edges = roof_eave_refs(roof, y0 - ovy_s, y0 + W + ovy_n)
            if pipe_type is None:
                log.append(u"Descentes non créées : aucun type de canalisation dans le projet "
                           u"(Gérer → Transférer les normes du projet depuis un gabarit plomberie : "
                           u"types de canalisation et types de réseau de canalisation).")
            for side, sgn, yedge, yface in ((u"sud", -1.0, y0 - ovy_s, y0 - face),
                                            (u"nord", 1.0, y0 + W + ovy_n, y0 + W + face)):
                if side == u"sud" and int_s:
                    continue          # noue traitée par la nef voisine
                # position du fond de gouttière (lue sur la gouttière posée)
                g_bot, g_mid = z_edge - m2ft(0.12), yedge + sgn * m2ft(0.06)
                if gut_type is not None:
                    if not edges.get(side):
                        log.append(u"Gouttière {0} non créée : arête d'égout introuvable".format(side))
                    else:
                        try:
                            ra = DB.ReferenceArray()
                            for rf in edges[side]:
                                ra.Append(rf)
                            gu = doc.Create.NewGutter(gut_type, ra)
                            tag_element(gu)
                            doc.Regenerate()
                            bb = gu.get_BoundingBox(None)
                            if bb is not None:
                                g_bot = bb.Min.Z
                                g_mid = (bb.Min.Y + bb.Max.Y) / 2.0
                            nb_g += 1
                        except Exception as ex:
                            log.append(u"Gouttière {0} non créée : {1}".format(side, ex))
                # Descentes : canalisation verticale contre la paroi puis
                # dévoiement jusqu'au fond de la gouttière
                if pipe_type is None:
                    continue
                if side == u"nord" and int_n:
                    log.append(u"Chéneau de noue posé ; descentes de noue à prévoir (intérieures)")
                    continue
                y_pipe = yface + sgn * (r + m2ft(0.03))
                z_kink = g_bot - m2ft(0.30)
                for x in downs:
                    try:
                        pts = [DB.XYZ(x, y_pipe, z0 + m2ft(0.10)), DB.XYZ(x, y_pipe, z_kink)]
                        if abs(g_mid - y_pipe) > m2ft(0.01):
                            pts.append(DB.XYZ(x, g_mid, g_bot))
                        else:
                            pts.append(DB.XYZ(x, y_pipe, g_bot))
                        if make_pipe_run(pts, pipe_type, level, 2.0 * r):
                            nb_d += 1
                    except Exception as ex:
                        log.append(u"Descente {0} non créée : {1}".format(side, ex))
            if gut_type is not None:
                log.append(u"{0} : {1} (type {2})".format(what_g, nb_g, elem_name(gutter_type)))
            if pipe_type is not None:
                log.append(u"Descentes : {0} canalisations {1} (Ø {2:g} mm)".format(
                    nb_d, elem_name(pipe_type), v.get('desc_d', 100)))

    return log


# --------------------------------------------------------------------------
# Interface graphique
# --------------------------------------------------------------------------
def show_dialog(levels, wall_types, floor_types, roof_types, col_symbols, frm_symbols,
                lib_cols, lib_frms, saved, existing_count, extra=None):
    extra = extra or {}
    state = {'action': None, 'values': None}
    boxes = {}

    form = WF.Form()
    form.Text = u"Hangar paramétrique"
    form.FormBorderStyle = WF.FormBorderStyle.FixedDialog
    form.MaximizeBox = False
    form.MinimizeBox = False
    form.StartPosition = WF.FormStartPosition.CenterScreen
    form.ClientSize = SD.Size(1240, 800)
    form.TopMost = True
    form.Font = SD.Font("Segoe UI", 9.0)

    def add_label(parent, text, x, y, w=170):
        lb = WF.Label()
        lb.Text = text
        lb.Location = SD.Point(x, y + 3)
        lb.Size = SD.Size(w, 20)
        parent.Controls.Add(lb)
        return lb

    def add_combo(parent, label, items, saved_label, x, y, with_none=False, none_default=False):
        add_label(parent, label, x, y, 95)
        cb = WF.ComboBox()
        cb.DropDownStyle = WF.ComboBoxStyle.DropDownList
        cb.Location = SD.Point(x + 100, y)
        cb.Size = SD.Size(240, 23)
        labels = []
        if with_none:
            labels.append(NONE_LABEL)
        labels.extend(items)
        for s in labels:
            cb.Items.Add(s)
        idx = 0
        if saved_label in labels:
            idx = labels.index(saved_label)
        elif with_none and not none_default and len(labels) > 1:
            idx = 1
        if labels:
            cb.SelectedIndex = idx
        parent.Controls.Add(cb)
        return cb

    # ================= Thème sombre ================================
    BG = SD.Color.FromArgb(24, 24, 24)
    CARD = SD.Color.FromArgb(30, 30, 30)
    FIELD = SD.Color.FromArgb(44, 44, 44)
    TRACK = SD.Color.FromArgb(52, 52, 52)
    TXT = SD.Color.FromArgb(235, 235, 235)
    MUTED = SD.Color.FromArgb(165, 165, 165)
    ACCENT = SD.Color.FromArgb(46, 160, 90)
    KEEP = "keep"          # Tag : contrôle déjà stylé, ignoré par theme()
    form.BackColor = BG
    form.ForeColor = TXT

    def guard(fn):
        # protège les gestionnaires des curseurs (une exception .NET non
        # interceptée ferait planter Revit)
        def w(sender=None, args=None):
            try:
                fn(sender, args)
            except Exception:
                pass
        return w

    def fmt_num(val):
        return (u"%g" % round(float(val), 3)).replace('.', ',')

    # --- Colonne gauche : « Configuration structurelle » (défilante) ---
    cfg = WF.Panel()
    cfg.Location = SD.Point(12, 8)
    cfg.Size = SD.Size(400, 738)
    cfg.AutoScroll = True
    cfg.BackColor = CARD
    cfg.Tag = KEEP
    form.Controls.Add(cfg)
    X0, CW = 16, 352          # marge gauche, largeur utile (place pour l'ascenseur)
    cur = {'y': 14}

    def lbl(text, x, y, w, h=22, size=10.0, color=None, family="Segoe UI"):
        lb = WF.Label()
        lb.Text = text
        lb.Location = SD.Point(x, y)
        lb.Size = SD.Size(w, h)
        lb.Font = SD.Font(family, size)
        lb.BackColor = CARD
        lb.ForeColor = color if color is not None else TXT
        lb.Tag = KEEP
        cfg.Controls.Add(lb)
        return lb

    def section(title):
        cur['y'] += 6
        lbl(title, X0, cur['y'], CW, 24, 11.0, TXT, "Segoe UI Semibold")
        cur['y'] += 32

    def add_slider(key, label, unit, default, lo, hi, step):
        """Ligne « libellé ............ valeur unité » + curseur à pastille.
        La case valeur reste modifiable au clavier ; boxes[key] la référence."""
        y = cur['y']
        lbl(label, X0, y, CW - 110, 22, 10.0)
        tb = WF.TextBox()
        tb.BorderStyle = getattr(WF.BorderStyle, 'None')
        tb.Location = SD.Point(X0 + CW - 104, y + 2)
        tb.Size = SD.Size(70, 20)
        tb.TextAlign = WF.HorizontalAlignment.Right
        tb.Font = SD.Font("Segoe UI", 10.0)
        tb.BackColor = CARD
        tb.ForeColor = TXT
        tb.Tag = KEEP
        tb.Text = fmt_num(saved.get(key, default))
        cfg.Controls.Add(tb)
        lbl(unit, X0 + CW - 30, y + 2, 34, 20, 10.0)
        tr = WF.PictureBox()
        tr.Location = SD.Point(X0, y + 27)
        tr.Size = SD.Size(CW, 30)
        tr.BackColor = CARD
        tr.Cursor = WF.Cursors.Hand
        tr.Tag = KEEP
        cfg.Controls.Add(tr)
        R = 11.0                      # rayon de la pastille
        st = {'drag': False}

        def frac():
            try:
                x = parse_num(tb.Text)
            except Exception:
                x = lo
            return max(0.0, min(1.0, (x - lo) / float(hi - lo)))

        def thumb_x():
            return R + 2.0 + frac() * (tr.Width - 2.0 * R - 4.0)

        def paint(sender, e):
            g = e.Graphics
            g.SmoothingMode = D2D.SmoothingMode.AntiAlias
            w, h = float(tr.Width), float(tr.Height)
            th = 18.0                       # épaisseur de la piste
            top = h / 2.0 - th / 2.0
            on = bool(tb.Enabled)
            b_tr = SD.SolidBrush(TRACK)
            g.FillEllipse(b_tr, SD.RectangleF(1.0, top, th, th))
            g.FillEllipse(b_tr, SD.RectangleF(w - th - 1.0, top, th, th))
            g.FillRectangle(b_tr, SD.RectangleF(1.0 + th / 2.0, top, w - th - 2.0, th))
            x = thumb_x()
            if on and x > 1.0 + th / 2.0:   # partie active, discrète
                b_ac = SD.SolidBrush(SD.Color.FromArgb(90, ACCENT.R, ACCENT.G, ACCENT.B))
                g.FillEllipse(b_ac, SD.RectangleF(1.0, top, th, th))
                g.FillRectangle(b_ac, SD.RectangleF(1.0 + th / 2.0, top, x - 1.0 - th / 2.0, th))
                b_ac.Dispose()
            b_th = SD.SolidBrush(SD.Color.White if on else SD.Color.FromArgb(110, 110, 110))
            g.FillEllipse(b_th, SD.RectangleF(x - R, h / 2.0 - R, 2.0 * R, 2.0 * R))
            b_th.Dispose()
            b_tr.Dispose()

        def set_from_x(px):
            f = (px - R - 2.0) / float(tr.Width - 2.0 * R - 4.0)
            f = max(0.0, min(1.0, f))
            val = lo + f * (hi - lo)
            val = max(lo, min(hi, round(val / step) * step))
            txt = fmt_num(val)
            if tb.Text != txt:
                tb.Text = txt          # déclenche le recalcul et l'aperçu

        def down(sender, e):
            if not tb.Enabled:
                return
            st['drag'] = True
            tr.Capture = True
            set_from_x(float(e.X))
            tr.Invalidate()

        def move(sender, e):
            if st['drag']:
                set_from_x(float(e.X))

        def up(sender, e):
            st['drag'] = False
            tr.Capture = False

        def repaint(sender, e):
            tr.Invalidate()

        tr.Paint += guard(paint)
        tr.MouseDown += guard(down)
        tr.MouseMove += guard(move)
        tr.MouseUp += guard(up)
        tb.TextChanged += guard(repaint)
        tb.EnabledChanged += guard(repaint)
        boxes[key] = tb
        cur['y'] += 66
        return tb

    def left_combo(items, idx):
        cb = WF.ComboBox()
        cb.DropDownStyle = WF.ComboBoxStyle.DropDownList
        cb.Location = SD.Point(X0, cur['y'])
        cb.Size = SD.Size(CW, 24)
        cb.Font = SD.Font("Segoe UI", 9.5)
        for it in items:
            cb.Items.Add(it)
        if items:
            cb.SelectedIndex = max(0, min(len(items) - 1, idx))
        cfg.Controls.Add(cb)
        cur['y'] += 36
        return cb

    def family_entries(symbols, files, fallback_label):
        entries = []
        loaded = set()
        for sy in symbols:
            entries.append(('sym', sy, symbol_label(sy)))
            loaded.add(sy.FamilyName)
        for f in files:
            if os.path.splitext(os.path.basename(f))[0] not in loaded:
                entries.append(('file', f, LIB_TAG + os.path.basename(f)))
        return entries or [('none', None, fallback_label)]

    def left_family_combo(title, entries, saved_label, prefs, browse=True):
        lbl(title, X0, cur['y'], CW, 20, 9.5, MUTED)
        cur['y'] += 22
        labels = [e[2] for e in entries]
        if saved_label in labels:
            idx = labels.index(saved_label)
        else:
            idx = max(0, pick_preferred(labels, prefs))
        cb = WF.ComboBox()
        cb.DropDownStyle = WF.ComboBoxStyle.DropDownList
        cb.Location = SD.Point(X0, cur['y'])
        cb.Size = SD.Size(CW - (92 if browse else 0), 24)
        cb.Font = SD.Font("Segoe UI", 9.5)
        for it in labels:
            cb.Items.Add(it)
        cb.SelectedIndex = idx
        cfg.Controls.Add(cb)
        bt = None
        if browse:
            bt = WF.Button()
            bt.Text = u"Parcourir…"
            bt.Location = SD.Point(X0 + CW - 86, cur['y'] - 1)
            bt.Size = SD.Size(86, 26)
            cfg.Controls.Add(bt)

            def do_browse(sender, args):
                dlg = WF.OpenFileDialog()
                dlg.Filter = u"Familles Revit (*.rfa)|*.rfa"
                dlg.Title = title
                if dlg.ShowDialog() == WF.DialogResult.OK:
                    f = dlg.FileName
                    entries.append(('file', f, LIB_TAG + os.path.basename(f)))
                    cb.Items.Add(entries[-1][2])
                    cb.SelectedIndex = len(entries) - 1
            bt.Click += guard(do_browse)
        cur['y'] += 36
        return cb

    def color_button(rgb, x, y):
        bt = WF.Button()
        bt.Text = u"Couleur…"
        bt.Location = SD.Point(x, y)
        bt.Size = SD.Size(110, 26)
        bt.FlatStyle = WF.FlatStyle.Flat
        bt.FlatAppearance.BorderColor = SD.Color.FromArgb(90, 90, 90)
        bt.ForeColor = SD.Color.Black
        bt.BackColor = SD.Color.FromArgb(int(rgb[0]), int(rgb[1]), int(rgb[2]))
        bt.Tag = KEEP
        cfg.Controls.Add(bt)
        return bt

    # En-tête
    lbl(u"Hangar paramétrique", X0, cur['y'], 220, 22, 10.0, MUTED)
    badge = lbl(u"Revit 2026", X0 + CW - 90, cur['y'], 90, 22, 9.0, ACCENT, "Segoe UI Semibold")
    badge.TextAlign = SD.ContentAlignment.MiddleCenter
    badge.BackColor = SD.Color.FromArgb(22, 52, 34)
    cur['y'] += 32
    lbl(u"Configuration structurelle", X0, cur['y'], CW, 36, 17.0, TXT, "Segoe UI Semibold")
    cur['y'] += 44

    # Géométrie
    section(u"Géométrie")
    add_slider('largeur',    u"Portée transversale",     u"m", 20.0, 5.0, 60.0, 0.5)
    add_slider('longueur',   u"Longueur",                u"m", 40.0, 5.0, 150.0, 0.5)
    add_slider('h_sabliere', u"Hauteur des poteaux",     u"m", 7.0, 2.0, 20.0, 0.1)
    # Relèvement du faîtage = hauteur du faîtage au-dessus des poteaux ;
    # la hauteur au faîtage s'en déduit (sablière + relèvement).
    rel0 = saved.get('releve')
    if rel0 is None:
        rel0 = max(0.0, float(saved.get('h_faitage', 9.0)) - float(saved.get('h_sabliere', 7.0)))
    add_slider('releve',     u"Relèvement du faîtage",   u"m", rel0, 0.0, 10.0, 0.1)
    add_slider('entraxe',    u"Entraxe des portiques",   u"m", 5.0, 2.0, 12.0, 0.1)
    add_slider('debord',     u"Débord de toiture",       u"m", 0.5, 0.0, 2.0, 0.05)
    add_slider('nefs',       u"Nombre de nefs (jumelé)", u"", 1, 1, 6, 1)

    # Ossature
    section(u"Ossature")
    add_slider('panneaux',       u"Panneaux par ferme",  u"",  8, 2, 24, 2)
    add_slider('entraxe_pannes', u"Entraxe des pannes",  u"m", 1.5, 0.5, 4.0, 0.05)
    add_slider('entraxe_potelets', u"Entraxe des potelets de pignon", u"m", 5.0, 2.0, 10.0, 0.1)
    add_slider('entraxe_lisses',   u"Entraxe des lisses de bardage",  u"m", 1.8, 0.8, 3.0, 0.05)

    # Portes
    colors = {}
    section(u"Portes de hangar")
    cb_door = left_combo(DOOR_MODES, int(saved.get('door_mode', 3)))
    add_slider('porte_l', u"Largeur de porte", u"m", 6.0, 1.0, 30.0, 0.1)
    add_slider('porte_h', u"Hauteur de porte", u"m", 5.0, 1.0, 15.0, 0.1)
    door_entries = family_entries(extra.get('door_symbols', []), extra.get('lib_doors', []), NO_DOOR)
    if door_entries[0][0] != 'none':
        # sans famille sectionnelle reconnue, « simple ouverture » par défaut
        if any(is_sectional(e[2]) for e in door_entries):
            door_entries.append(('none', None, NO_DOOR))
        else:
            door_entries.insert(0, ('none', None, NO_DOOR))
    cb_dfam = left_family_combo(u"Famille de porte sectionnelle", door_entries, saved.get('type_porte'), DOOR_PREF)
    lbl(u"Aspect du tablier", X0, cur['y'] + 3, 150, 22, 10.0)
    colors['porte'] = list(saved.get('couleur_porte', DEF_COL_PORTE))
    bt_cporte = color_button(colors['porte'], X0 + CW - 110, cur['y'])
    cur['y'] += 34
    cb_dstyle = left_combo([d[0] for d in DOOR_STYLES], int(saved.get('porte_style', 1)))

    def pick_porte(sender, args):
        dlg = WF.ColorDialog()
        c1 = colors['porte']
        dlg.Color = SD.Color.FromArgb(int(c1[0]), int(c1[1]), int(c1[2]))
        if dlg.ShowDialog() == WF.DialogResult.OK:
            c = dlg.Color
            colors['porte'] = [int(c.R), int(c.G), int(c.B)]
            bt_cporte.BackColor = c
            panel.Invalidate()

    # Enveloppe
    section(u"Enveloppe")
    colors.update({'bardage': list(saved.get('couleur_bardage', DEF_COL_BARD)),
                   'couverture': list(saved.get('couleur_couverture', DEF_COL_ROOF))})
    add_slider('soubassement', u"Soubassement maçonné", u"m", saved.get('soubassement', 1.0), 0.0, 3.0, 0.05)

    def env_block(title, key, create_label, types, saved_label, ep_key, ep_label):
        y = cur['y']
        lbl(title, X0, y + 3, 150, 22, 10.0)
        bt = color_button(colors[key], X0 + CW - 110, y)
        cur['y'] += 34
        entries = [('none', None, NONE_LABEL), ('create', None, create_label)]
        for t in types:
            entries.append(('type', t, elem_name(t)))
        labels = [e[2] for e in entries]
        cb = left_combo(labels, labels.index(saved_label) if saved_label in labels else 1)
        add_slider(ep_key, ep_label, u"mm", saved.get(ep_key, 80.0), 20, 300, 5)

        def pick_color(sender, args):
            dlg = WF.ColorDialog()
            c1 = colors[key]
            dlg.Color = SD.Color.FromArgb(int(c1[0]), int(c1[1]), int(c1[2]))
            if dlg.ShowDialog() == WF.DialogResult.OK:
                c = dlg.Color
                colors[key] = [int(c.R), int(c.G), int(c.B)]
                bt.BackColor = c
                panel.Invalidate()

        def on_type(sender=None, args=None):
            creating = entries[cb.SelectedIndex][0] == 'create'
            bt.Enabled = creating
            boxes[ep_key].Enabled = creating
        return cb, entries, bt, pick_color, on_type

    cb_bard, bard_entries, bt_cbard, pick_bard, on_bard = env_block(
        u"Bardage", 'bardage', CREATE_BARD, wall_types, saved.get('type_bardage'),
        'ep_bardage', u"Épaisseur du bardage")
    cb_rt, roof_entries, bt_croof, pick_roof, on_roof = env_block(
        u"Couverture", 'couverture', CREATE_ROOF, roof_types, saved.get('type_couverture'),
        'ep_couverture', u"Épaisseur de couverture")
    lbl(u"Profil du bardage (ondes)", X0, cur['y'], CW, 20, 9.5, MUTED)
    cur['y'] += 22
    cb_ob = left_combo([o[0] for o in ONDE_STYLES], int(saved.get('onde_bardage', 1)))
    lbl(u"Profil de la couverture (ondes)", X0, cur['y'], CW, 20, 9.5, MUTED)
    cur['y'] += 22
    cb_oc = left_combo([o[0] for o in ONDE_STYLES], int(saved.get('onde_couverture', 3)))
    cb_os = left_combo(ONDE_SENS, int(saved.get('onde_sens', 0)))

    # Gouttières et descentes
    section(u"Gouttières et descentes")
    colors['eaux'] = list(saved.get('couleur_eaux', DEF_COL_EAUX))
    ck_eaux = WF.CheckBox()
    ck_eaux.Text = u"Créer gouttières et descentes"
    ck_eaux.Location = SD.Point(X0, cur['y'] + 2)
    ck_eaux.Size = SD.Size(230, 24)
    ck_eaux.Font = SD.Font("Segoe UI", 10.0)
    ck_eaux.ForeColor = TXT
    ck_eaux.Checked = bool(saved.get('avec_eaux', True))
    cfg.Controls.Add(ck_eaux)
    bt_ceau = color_button(colors['eaux'], X0 + CW - 110, cur['y'])
    cur['y'] += 36
    gut_entries = [('type', t, elem_name(t)) for t in extra.get('gutter_types', [])] or [('none', None, NO_GUT)]
    cb_gut = left_family_combo(u"Gouttière (type Revit)", gut_entries, saved.get('type_gouttiere'), [], False)
    lbl(u"Évacuation en rive", X0, cur['y'], CW, 20, 9.5, MUTED)
    cur['y'] += 22
    cb_evac = left_combo(EVAC_MODES, int(saved.get('evac_mode', 0)))
    chen_entries = sorted(gut_entries, key=lambda e: 0 if any(k in e[2].upper() for k in CHEN_PREF) else 1)
    cb_chen = left_family_combo(u"Chéneau (type de gouttière caisson)", chen_entries, saved.get('type_cheneau'),
                                CHEN_PREF, False)
    pip_entries = [('type', t, elem_name(t)) for t in extra.get('pipe_types', [])] or [('none', None, NO_PIPE)]
    cb_pip = left_family_combo(u"Descentes (type de canalisation)", pip_entries, saved.get('type_descente'),
                               ["PVC", "ZINC", "PLUVI"], False)
    add_slider('descentes', u"Descentes par long-pan",  u"",   2, 1, 20, 1)
    add_slider('desc_d',    u"Diamètre des descentes",  u"mm", 100, 40, 300, 5)

    def pick_eau(sender, args):
        dlg = WF.ColorDialog()
        c1 = colors['eaux']
        dlg.Color = SD.Color.FromArgb(int(c1[0]), int(c1[1]), int(c1[2]))
        if dlg.ShowDialog() == WF.DialogResult.OK:
            c = dlg.Color
            colors['eaux'] = [int(c.R), int(c.G), int(c.B)]
            bt_ceau.BackColor = c
            panel.Invalidate()

    def on_eaux(sender=None, args=None):
        on = bool(ck_eaux.Checked)
        for k in ('descentes', 'desc_d'):
            boxes[k].Enabled = on
        bt_ceau.Enabled = on
        cb_gut.Enabled = on
        cb_pip.Enabled = on
        cb_evac.Enabled = on
        cb_chen.Enabled = on

    # Acrotères et couvertines
    section(u"Acrotères et couvertines")
    ck_acro = WF.CheckBox()
    ck_acro.Text = u"Créer des acrotères"
    ck_acro.Location = SD.Point(X0, cur['y'] + 2)
    ck_acro.Size = SD.Size(CW, 24)
    ck_acro.Font = SD.Font("Segoe UI", 10.0)
    ck_acro.ForeColor = TXT
    ck_acro.Checked = bool(saved.get('avec_acro', False))
    cfg.Controls.Add(ck_acro)
    cur['y'] += 32
    cb_acro = left_combo(ACRO_MODES, int(saved.get('acro_tour', 0)))
    add_slider('acro_h', u"Hauteur au-dessus de la couverture", u"m", 0.6, 0.2, 2.0, 0.05)
    add_slider('acro_gap', u"Largeur réservée au chéneau", u"m", 0.3, 0.0, 1.0, 0.05)
    ck_couv = WF.CheckBox()
    ck_couv.Text = u"Couvertines en tête d'acrotère"
    ck_couv.Location = SD.Point(X0, cur['y'] + 2)
    ck_couv.Size = SD.Size(CW, 24)
    ck_couv.Font = SD.Font("Segoe UI", 10.0)
    ck_couv.ForeColor = TXT
    ck_couv.Checked = bool(saved.get('avec_couv', True))
    cfg.Controls.Add(ck_couv)
    cur['y'] += 32
    couv_entries = [('type', t, elem_name(t)) for t in extra.get('sweep_types', [])] or [('none', None, NO_COUV)]
    cb_couv = left_family_combo(u"Couvertine (type de relief de mur)", couv_entries,
                                saved.get('type_couvertine'), COUV_PREF, False)
    prof_entries = [('none', None, NO_PROF)] + family_entries(extra.get('profile_symbols', []),
                                                              extra.get('lib_profiles', []), NO_PROF)
    prof_entries = [e for i, e in enumerate(prof_entries) if e[0] != 'none' or i == 0]
    cb_prof = left_family_combo(u"Profil de couvertine (famille de profil)", prof_entries,
                                saved.get('profil_couvertine'), COUV_PREF)

    def on_acro(sender=None, args=None):
        on = bool(ck_acro.Checked)
        for k in ('acro_h', 'acro_gap'):
            boxes[k].Enabled = on
        cb_acro.Enabled = on
        ck_couv.Enabled = on
        cb_couv.Enabled = on and bool(ck_couv.Checked)
        cb_prof.Enabled = on and bool(ck_couv.Checked)

    # Auvents et bandeaux de rive
    section(u"Auvents et bandeaux de rive")
    ck_auv = WF.CheckBox()
    ck_auv.Text = u"Créer des auvents"
    ck_auv.Location = SD.Point(X0, cur['y'] + 2)
    ck_auv.Size = SD.Size(CW, 24)
    ck_auv.Font = SD.Font("Segoe UI", 10.0)
    ck_auv.ForeColor = TXT
    ck_auv.Checked = bool(saved.get('avec_auvent', False))
    cfg.Controls.Add(ck_auv)
    cur['y'] += 32
    cb_auv = left_combo(AUV_MODES, int(saved.get('auv_cote', 0)))
    add_slider('auv_h', u"Hauteur sous auvent (côté mur)", u"m", 4.0, 2.2, 12.0, 0.1)
    add_slider('auv_p', u"Avancée", u"m", 2.0, 0.5, 6.0, 0.1)
    add_slider('auv_pente', u"Pente", u"°", 8, 0, 30, 1)
    add_slider('auv_l', u"Longueur (0 = toute la façade)", u"m", 0.0, 0.0, 120.0, 0.5)
    lbl(u"Consoles : profil des fermes (sinon des pannes) ; toit : type de la couverture",
        X0, cur['y'], CW, 34, 8.5, MUTED)
    cur['y'] += 38
    ck_band = WF.CheckBox()
    ck_band.Text = u"Créer les bandeaux de rive"
    ck_band.Location = SD.Point(X0, cur['y'] + 2)
    ck_band.Size = SD.Size(CW, 24)
    ck_band.Font = SD.Font("Segoe UI", 10.0)
    ck_band.ForeColor = TXT
    ck_band.Checked = bool(saved.get('avec_bandeau', False))
    cfg.Controls.Add(ck_band)
    cur['y'] += 32
    cb_bmode = left_combo(BAND_MODES, int(saved.get('band_mode', 0)))
    band_entries = [('type', t, elem_name(t)) for t in extra.get('fascia_types', [])] or [('none', None, NO_BAND)]
    cb_band = left_family_combo(u"Bandeau (type de bordure de toit Revit)", band_entries,
                                saved.get('type_bandeau'), BAND_PREF, False)

    def on_auv(sender=None, args=None):
        on = bool(ck_auv.Checked)
        for k in ('auv_h', 'auv_p', 'auv_pente', 'auv_l'):
            boxes[k].Enabled = on
        cb_auv.Enabled = on
        cb_bmode.Enabled = bool(ck_band.Checked)
        cb_band.Enabled = bool(ck_band.Checked)

    # Âme pleine à inertie variable
    section(u"Âme pleine à inertie variable (treillis : dernier choix)")
    add_slider('iv_h1', u"Hauteur au poteau (0 = portée / 30)", u"m", 0.0, 0.0, 2.0, 0.01)
    add_slider('iv_h2', u"Hauteur au faîtage (0 = portée / 60)", u"m", 0.0, 0.0, 1.5, 0.01)
    add_slider('iv_seg', u"Tronçons par traverse", u"", 6, 2, 12, 1)

    # Jarrets et platines
    section(u"Jarrets et platines de pied de poteau")
    ck_jar = WF.CheckBox()
    ck_jar.Text = u"Jarrets (portique) / jambes de force (ferme)"
    ck_jar.Location = SD.Point(X0, cur['y'] + 2)
    ck_jar.Size = SD.Size(CW, 24)
    ck_jar.Font = SD.Font("Segoe UI", 10.0)
    ck_jar.ForeColor = TXT
    ck_jar.Checked = bool(saved.get('avec_jarrets', True))
    cfg.Controls.Add(ck_jar)
    cur['y'] += 32
    add_slider('jar_l', u"Longueur du jarret (0 = portée / 10)", u"m", 0.0, 0.0, 6.0, 0.05)
    add_slider('jar_h', u"Hauteur au poteau (0 = hauteur de traverse)", u"m", 0.0, 0.0, 2.0, 0.01)
    jar_entries = [('none', None, NO_JAR)] + family_entries(frm_symbols, lib_frms, NO_JAR)
    jar_entries = [e for i, e in enumerate(jar_entries) if e[0] != 'none' or i == 0]
    cb_jar = left_family_combo(u"Profil des jarrets", jar_entries, saved.get('type_jarret'), [])
    ck_plat = WF.CheckBox()
    ck_plat.Text = u"Platines de pied de poteau"
    ck_plat.Location = SD.Point(X0, cur['y'] + 2)
    ck_plat.Size = SD.Size(CW, 24)
    ck_plat.Font = SD.Font("Segoe UI", 10.0)
    ck_plat.ForeColor = TXT
    ck_plat.Checked = bool(saved.get('avec_platines', True))
    cfg.Controls.Add(ck_plat)
    cur['y'] += 32
    add_slider('plat_ep', u"Épaisseur de platine", u"mm", 25, 10, 80, 1)
    add_slider('plat_deb', u"Débord autour du poteau", u"mm", 75, 20, 250, 5)
    plat_entries = [('conn', t, u"Connexion acier : " + elem_name(t)) for t in extra.get('conn_types', [])]
    plat_entries += family_entries(extra.get('foot_symbols', []), extra.get('lib_foots', []), NO_PLAT)
    cb_plat = left_family_combo(u"Platine (connexion acier ou famille de semelle)", plat_entries,
                                saved.get('type_platine'), PLAT_PREF + ["RECTANG"])
    lbl(u"Aperçu 3D dans Dynamo", X0, cur['y'], CW, 20, 9.5, MUTED)
    cur['y'] += 22
    cb_apercu = left_combo(APERCU_MODES, int(saved.get('apercu', 2)))

    def on_jar(sender=None, args=None):
        for k in ('jar_l', 'jar_h'):
            boxes[k].Enabled = bool(ck_jar.Checked)
        cb_jar.Enabled = bool(ck_jar.Checked)
        for k in ('plat_ep', 'plat_deb'):
            boxes[k].Enabled = bool(ck_plat.Checked)
        cb_plat.Enabled = bool(ck_plat.Checked)

    # Ponts roulants
    section(u"Ponts roulants et poutres de roulement")
    ck_pr = WF.CheckBox()
    ck_pr.Text = u"Créer pont roulant et poutres de roulement"
    ck_pr.Location = SD.Point(X0, cur['y'] + 2)
    ck_pr.Size = SD.Size(CW, 24)
    ck_pr.Font = SD.Font("Segoe UI", 10.0)
    ck_pr.ForeColor = TXT
    ck_pr.Checked = bool(saved.get('avec_pr', False))
    cfg.Controls.Add(ck_pr)
    cur['y'] += 32
    cb_prt = left_combo(PR_MODES, int(saved.get('pr_type', 0)))
    add_slider('pr_h', u"Dessus de rail", u"m", 6.0, 2.5, 30.0, 0.05)
    add_slider('pr_excent', u"Axe poteau → axe poutre de roulement", u"m", 0.6, 0.2, 2.0, 0.01)
    add_slider('pr_rail', u"Hauteur du rail", u"mm", 50, 0, 150, 5)
    add_slider('pr_pos', u"Position du pont le long du hangar", u"%", 50, 0, 100, 1)
    add_slider('pr_emp', u"Empattement des sommiers", u"m", 2.5, 1.0, 6.0, 0.05)
    lbl(u"Contreventement de roulement (profil des contreventements)", X0, cur['y'], CW, 20, 9.5, MUTED)
    cur['y'] += 22
    cb_prcv = left_combo(PRCV_MODES, int(saved.get('pr_cv', 1)))
    ck_frein = WF.CheckBox()
    ck_frein.Text = u"Poutre de freinage (treillis horizontal)"
    ck_frein.Location = SD.Point(X0, cur['y'] + 2)
    ck_frein.Size = SD.Size(CW, 24)
    ck_frein.Font = SD.Font("Segoe UI", 10.0)
    ck_frein.ForeColor = TXT
    ck_frein.Checked = bool(saved.get('pr_frein', True))
    cfg.Controls.Add(ck_frein)
    cur['y'] += 32
    rw_entries = family_entries(frm_symbols, lib_frms, u"(aucun profil de poutre)")
    cb_rw = left_family_combo(u"Poutres de roulement (profil)", rw_entries, saved.get('type_rw'), RW_PREF)
    brk_entries = family_entries(frm_symbols, lib_frms, u"(aucun profil de poutre)")
    cb_brk = left_family_combo(u"Corbeaux / consoles (profil)", brk_entries, saved.get('type_brk'), BRK_PREF)
    pg_entries = family_entries(frm_symbols, lib_frms, u"(aucun profil de poutre)")
    cb_pg = left_family_combo(u"Poutre(s) du pont (profil)", pg_entries, saved.get('type_pg'), PG_PREF)
    ec_entries = family_entries(frm_symbols, lib_frms, u"(aucun profil de poutre)")
    cb_ec = left_family_combo(u"Sommiers du pont (profil)", ec_entries, saved.get('type_ec'), EC_PREF)
    cr_entries = [('none', None, NO_CRANE)] + [('sym', sy, symbol_label(sy))
                                               for sy in extra.get('crane_symbols', [])]
    cb_cr = left_family_combo(u"Famille Revit de pont roulant (facultatif)", cr_entries,
                              saved.get('type_pont'), [])

    def on_pr(sender=None, args=None):
        on = bool(ck_pr.Checked)
        for k in ('pr_h', 'pr_excent', 'pr_rail', 'pr_pos', 'pr_emp'):
            boxes[k].Enabled = on
        for c in (cb_prt, cb_rw, cb_brk, cb_pg, cb_ec, cb_cr, cb_prcv, ck_frein):
            c.Enabled = on

    # Passerelles et escaliers
    section(u"Passerelles et escaliers")
    ck_pass = WF.CheckBox()
    ck_pass.Text = u"Créer passerelles et escaliers"
    ck_pass.Location = SD.Point(X0, cur['y'] + 2)
    ck_pass.Size = SD.Size(CW, 24)
    ck_pass.Font = SD.Font("Segoe UI", 10.0)
    ck_pass.ForeColor = TXT
    ck_pass.Checked = bool(saved.get('avec_passerelle', False))
    cfg.Controls.Add(ck_pass)
    cur['y'] += 32
    cb_pass = left_combo(PASS_MODES, int(saved.get('pass_cote', 0)))
    add_slider('pass_h', u"Hauteur du plancher", u"m", 3.5, 2.2, 12.0, 0.1)
    add_slider('pass_w', u"Largeur de passerelle", u"m", 1.2, 0.6, 3.0, 0.05)
    add_slider('pass_l', u"Longueur (0 = toute la longueur)", u"m", 0.0, 0.0, 120.0, 0.5)
    cb_esc = left_combo(ESC_POS, int(saved.get('esc_pos', 0)))
    add_slider('esc_w', u"Largeur de volée d'escalier", u"m", 1.0, 0.6, 2.0, 0.05)
    pfl_entries = sorted([('type', t, elem_name(t)) for t in floor_types],
                         key=lambda e: 0 if any(k in e[2].upper() for k in PASS_PREF) else 1) \
        or [('none', None, u"(aucun type de sol)")]
    cb_pfl = left_family_combo(u"Sol de passerelle (type de sol Revit)", pfl_entries,
                               saved.get('type_plancher_pass'), PASS_PREF, False)
    rail_entries = [('type', t, elem_name(t)) for t in extra.get('railing_types', [])] or [('none', None, NO_RAIL)]
    cb_rail = left_family_combo(u"Garde-corps (type Revit)", rail_entries, saved.get('type_garde_corps'),
                                RAIL_PREF, False)
    stair_entries = [('none', None, NO_STAIR)] + [('type', t, elem_name(t)) for t in extra.get('stairs_types', [])]
    cb_stair = left_family_combo(u"Escalier (type Revit)", stair_entries, saved.get('type_escalier'),
                                 STAIR_PREF, False)

    def on_pass(sender=None, args=None):
        on = bool(ck_pass.Checked)
        for k in ('pass_h', 'pass_w', 'pass_l', 'esc_w'):
            boxes[k].Enabled = on
        for c in (cb_pass, cb_esc, cb_pfl, cb_rail, cb_stair):
            c.Enabled = on

    # Lanterneaux
    section(u"Lanterneaux (toiture)")
    ck_lant = WF.CheckBox()
    ck_lant.Text = u"Créer les lanterneaux"
    ck_lant.Location = SD.Point(X0, cur['y'] + 2)
    ck_lant.Size = SD.Size(CW, 24)
    ck_lant.Font = SD.Font("Segoe UI", 10.0)
    ck_lant.ForeColor = TXT
    ck_lant.Checked = bool(saved.get('avec_lant', True))
    cfg.Controls.Add(ck_lant)
    cur['y'] += 36
    lant_entries = family_entries(extra.get('skylight_symbols', []), extra.get('lib_skylights', []), NO_LANT)
    cb_lant = left_family_combo(u"Famille de lanterneau / fenêtre de toit", lant_entries,
                                saved.get('type_lanterneau'), LANT_PREF)
    add_slider('lant_l', u"Largeur (le long de l'égout)", u"m", 1.2, 0.5, 4.0, 0.05)
    add_slider('lant_h', u"Longueur dans la pente", u"m", 2.4, 0.5, 6.0, 0.05)
    add_slider('lant_rangs', u"Rangées par versant", u"", 1, 1, 3, 1)
    add_slider('lant_pas', u"Une travée sur… (1 = toutes)", u"", 1, 1, 4, 1)

    def on_lant(sender=None, args=None):
        on = bool(ck_lant.Checked)
        for k in ('lant_l', 'lant_h', 'lant_rangs', 'lant_pas'):
            boxes[k].Enabled = on
        cb_lant.Enabled = on

    # Fondations
    section(u"Fondations")
    ck_fond = WF.CheckBox()
    ck_fond.Text = u"Créer les semelles isolées"
    ck_fond.Location = SD.Point(X0, cur['y'] + 2)
    ck_fond.Size = SD.Size(CW, 24)
    ck_fond.Font = SD.Font("Segoe UI", 10.0)
    ck_fond.ForeColor = TXT
    ck_fond.Checked = bool(saved.get('avec_fondations', True))
    cfg.Controls.Add(ck_fond)
    cur['y'] += 36
    foot_entries = family_entries(extra.get('foot_symbols', []), extra.get('lib_foots', []), NO_FOOT)
    cb_foot = left_family_combo(u"Famille de semelle isolée", foot_entries, saved.get('type_semelle'), FOOT_PREF)
    add_slider('fond_a', u"Semelle sous poteau (côté)",  u"m", 1.5, 0.5, 4.0, 0.05)
    add_slider('fond_b', u"Semelle sous potelet (côté)", u"m", 0.8, 0.4, 3.0, 0.05)
    add_slider('fond_h', u"Épaisseur des semelles",      u"m", 0.5, 0.2, 1.5, 0.05)
    add_slider('fond_p', u"Profondeur d'arase",          u"m", 0.3, 0.0, 1.5, 0.05)

    def on_fond(sender=None, args=None):
        on = bool(ck_fond.Checked)
        for k in ('fond_a', 'fond_b', 'fond_h', 'fond_p'):
            boxes[k].Enabled = on
        cb_foot.Enabled = on

    # Position
    section(u"Position dans le projet")
    add_slider('origine_x', u"Origine X", u"m", 0.0, -200.0, 200.0, 0.5)
    add_slider('origine_y', u"Origine Y", u"m", 0.0, -200.0, 200.0, 0.5)
    spacer = lbl(u"", X0, cur['y'], 10, 10)

    # --- Groupe types Revit (colonne droite) ---------------------------
    g_typ = WF.GroupBox()
    g_typ.Text = u"Types Revit"
    g_typ.Location = SD.Point(424, 8)
    g_typ.Size = SD.Size(804, 112)
    form.Controls.Add(g_typ)
    lvl_labels = [level_name(l) for l in levels]
    wt_labels = [elem_name(w) for w in wall_types]
    ft_labels = [elem_name(f) for f in floor_types]
    cb_lvl = add_combo(g_typ, u"Niveau", lvl_labels, saved.get('niveau'), 10, 24)
    cb_wt = add_combo(g_typ, u"Maçonnerie", wt_labels, saved.get('type_mur'), 10, 52)
    cb_ft = add_combo(g_typ, u"Dalle", ft_labels, saved.get('type_dalle'), 10, 80, True)

    # --- Groupe structure : poteaux + fermes ---------------------------
    g_str = WF.GroupBox()
    g_str.Text = u"Structure (poteaux, fermes, pannes, contreventements, potelets, lisses)"
    g_str.Location = SD.Point(424, 124)
    g_str.Size = SD.Size(804, 256)
    form.Controls.Add(g_str)

    def struct_combo(label, symbols, files, saved_label, y, prefs):
        add_label(g_str, label, 10, y, 95)
        cb = WF.ComboBox()
        cb.DropDownStyle = WF.ComboBoxStyle.DropDownList
        cb.Location = SD.Point(110, y)
        cb.Size = SD.Size(570, 23)
        entries = [('none', None, NONE_LABEL)]
        loaded_names = set()
        for sy in symbols:
            entries.append(('sym', sy, symbol_label(sy)))
            loaded_names.add(sy.FamilyName)
        for f in files:
            nm = os.path.splitext(os.path.basename(f))[0]
            if nm not in loaded_names:
                entries.append(('file', f, LIB_TAG + os.path.basename(f)))
        for e in entries:
            cb.Items.Add(e[2])
        labels = [e[2] for e in entries]
        if saved_label in labels:
            cb.SelectedIndex = labels.index(saved_label)
        else:
            # proposition par défaut : un profil adapté s'il existe
            cand = [i for i, e in enumerate(entries) if e[0] != 'none']
            if cand:
                names = [entries[i][2] for i in cand]
                cb.SelectedIndex = cand[pick_preferred(names, prefs)]
            else:
                cb.SelectedIndex = 0
        g_str.Controls.Add(cb)
        bt = WF.Button()
        bt.Text = u"Parcourir…"
        bt.Location = SD.Point(692, y - 1)
        bt.Size = SD.Size(100, 25)
        g_str.Controls.Add(bt)

        def browse(sender, args):
            dlg = WF.OpenFileDialog()
            dlg.Filter = u"Familles Revit (*.rfa)|*.rfa"
            dlg.Title = label
            if dlg.ShowDialog() == WF.DialogResult.OK:
                f = dlg.FileName
                entries.append(('file', f, LIB_TAG + os.path.basename(f)))
                cb.Items.Add(entries[-1][2])
                cb.SelectedIndex = len(entries) - 1
        return cb, entries, bt, browse

    cb_col, col_entries, bt_col, browse_col = struct_combo(
        u"Poteaux", col_symbols, lib_cols, saved.get('type_poteau'), 24, COL_PREF)
    cb_trs, trs_entries, bt_trs, browse_trs = struct_combo(
        u"Fermes (barres)", frm_symbols, lib_frms, saved.get('type_ferme'), 52, TRUSS_PREF)
    add_label(g_str, u"Treillis", 10, 80, 95)
    cb_kind = WF.ComboBox()
    cb_kind.DropDownStyle = WF.ComboBoxStyle.DropDownList
    cb_kind.Location = SD.Point(110, 80)
    cb_kind.Size = SD.Size(110, 23)
    for k in TRUSS_KINDS:
        cb_kind.Items.Add(k)
    cb_kind.Size = SD.Size(170, 23)
    cb_kind.SelectedIndex = min(len(TRUSS_KINDS) - 1, max(0, int(saved.get('treillis', 0))))
    g_str.Controls.Add(cb_kind)
    ck_auto = WF.CheckBox()
    ck_auto.Text = u"Types et panneaux auto selon la portée"
    ck_auto.Location = SD.Point(292, 80)
    ck_auto.Size = SD.Size(300, 23)
    ck_auto.Checked = bool(saved.get('fermes_auto', False))
    g_str.Controls.Add(ck_auto)

    cb_pur, pur_entries, bt_pur, browse_pur = struct_combo(
        u"Pannes", frm_symbols, lib_frms, saved.get('type_panne'), 110, PURLIN_PREF)

    cb_brc, brc_entries, bt_brc, browse_brc = struct_combo(
        u"Contrevent.", frm_symbols, lib_frms, saved.get('type_cv'), 138, BRACE_PREF)
    cb_bays = WF.ComboBox()
    cb_bays.DropDownStyle = WF.ComboBoxStyle.DropDownList
    cb_bays.Location = SD.Point(110, 166)
    cb_bays.Size = SD.Size(170, 23)
    for k in BRACE_BAYS:
        cb_bays.Items.Add(k)
    cb_bays.SelectedIndex = min(2, max(0, int(saved.get('cv_travees', 0))))
    g_str.Controls.Add(cb_bays)
    ck_roof = WF.CheckBox()
    ck_roof.Text = u"Poutre au vent (toiture)"
    ck_roof.Location = SD.Point(292, 167)
    ck_roof.Size = SD.Size(165, 22)
    ck_roof.Checked = bool(saved.get('cv_toiture', True))
    g_str.Controls.Add(ck_roof)
    ck_wall = WF.CheckBox()
    ck_wall.Text = u"Palées (long-pans)"
    ck_wall.Location = SD.Point(462, 167)
    ck_wall.Size = SD.Size(150, 22)
    ck_wall.Checked = bool(saved.get('cv_longpans', True))
    g_str.Controls.Add(ck_wall)
    cb_pot, pot_entries, bt_pot, browse_pot = struct_combo(
        u"Potelets", col_symbols, lib_cols, saved.get('type_potelet'), 196, POST_PREF)
    cb_lis, lis_entries, bt_lis, browse_lis = struct_combo(
        u"Lisses", frm_symbols, lib_frms, saved.get('type_lisse'), 224, GIRT_PREF)

    # --- Aperçu ---------------------------------------------------------
    g_prev = WF.GroupBox()
    g_prev.Text = u"Aperçu interactif : faites glisser les poignées  (coupe pignon  |  plan)"
    g_prev.Location = SD.Point(424, 386)
    g_prev.Size = SD.Size(804, 318)
    form.Controls.Add(g_prev)
    # PictureBox : double tampon natif, pas de scintillement pendant le glisser
    panel = WF.PictureBox()
    panel.Location = SD.Point(8, 20)
    panel.Size = SD.Size(788, 290)
    panel.BackColor = SD.Color.White
    panel.Tag = KEEP
    panel.BorderStyle = WF.BorderStyle.FixedSingle
    g_prev.Controls.Add(panel)

    # --- Infos + état -------------------------------------------------
    lb_info = WF.Label()
    lb_info.Location = SD.Point(424, 708)
    lb_info.Size = SD.Size(804, 42)
    lb_info.Tag = KEEP
    lb_info.ForeColor = SD.Color.FromArgb(210, 210, 210)
    form.Controls.Add(lb_info)

    lb_state = WF.Label()
    lb_state.Location = SD.Point(424, 752)
    lb_state.Size = SD.Size(490, 40)
    lb_state.Tag = KEEP
    form.Controls.Add(lb_state)
    if existing_count:
        lb_state.Text = u"Un hangar existe déjà dans le modèle ({0} éléments) : il sera remplacé.".format(existing_count)
        lb_state.ForeColor = SD.Color.FromArgb(255, 170, 60)
    else:
        lb_state.Text = u"Aucun hangar dans le modèle : il sera créé."
        lb_state.ForeColor = SD.Color.FromArgb(90, 200, 120)

    # --- Boutons --------------------------------------------------------
    bt_ok = WF.Button()
    bt_ok.Text = u"Générer / Mettre à jour"
    bt_ok.Location = SD.Point(930, 756)
    bt_ok.Size = SD.Size(180, 32)
    form.Controls.Add(bt_ok)
    form.AcceptButton = bt_ok

    bt_cancel = WF.Button()
    bt_cancel.Text = u"Annuler"
    bt_cancel.Location = SD.Point(1118, 756)
    bt_cancel.Size = SD.Size(110, 32)
    form.Controls.Add(bt_cancel)
    form.CancelButton = bt_cancel

    bt_del = WF.Button()
    bt_del.Text = u"Supprimer le hangar"
    bt_del.Location = SD.Point(12, 756)
    bt_del.Size = SD.Size(160, 32)
    bt_del.Enabled = existing_count > 0
    form.Controls.Add(bt_del)

    # --- Logique --------------------------------------------------------
    # Une exception non interceptée dans un gestionnaire d'événement .NET
    # fait planter Revit : chaque gestionnaire est donc protégé.
    def safe(fn):
        def wrapper(sender=None, args=None):
            try:
                fn(sender, args)
            except Exception as ex:
                try:
                    lb_info.ForeColor = SD.Color.FromArgb(255, 120, 110)
                    lb_info.Text = u"Erreur interne : {0}".format(ex)
                except Exception:
                    pass
        return wrapper

    def polyline(g, pen, pts, closed=False):
        n = len(pts)
        for i in range(n if closed else n - 1):
            g.DrawLine(pen, pts[i], pts[(i + 1) % n])

    def text(g, s, font, brush, pt):
        try:
            g.DrawString(s, font, brush, pt.X, pt.Y)
        except Exception:
            pass

    def read_values():
        v = {}
        for k in list(boxes.keys()):
            v[k] = parse_num(boxes[k].Text)
        v['h_faitage'] = v['h_sabliere'] + v['releve']
        v['door_mode'] = int(cb_door.SelectedIndex)
        v['onde_bardage'] = int(cb_ob.SelectedIndex)
        v['onde_couverture'] = int(cb_oc.SelectedIndex)
        v['onde_sens'] = int(cb_os.SelectedIndex)
        v['fermes_auto'] = bool(ck_auto.Checked)
        v['avec_jarrets'] = bool(ck_jar.Checked)
        v['avec_platines'] = bool(ck_plat.Checked)
        v['apercu'] = int(cb_apercu.SelectedIndex)
        v['pr_cv'] = int(cb_prcv.SelectedIndex)
        v['pr_frein'] = bool(ck_frein.Checked)
        v['avec_poteaux'] = cb_col.SelectedIndex > 0
        v['avec_fermes'] = cb_trs.SelectedIndex > 0
        v['treillis'] = int(cb_kind.SelectedIndex)
        v['avec_pannes'] = cb_pur.SelectedIndex > 0
        v['avec_bardage'] = cb_bard.SelectedIndex > 0
        v['avec_couverture'] = roof_entries[cb_rt.SelectedIndex][0] == 'create'
        v['avec_toiture'] = cb_rt.SelectedIndex > 0
        v['avec_eaux'] = bool(ck_eaux.Checked)
        v['avec_fondations'] = bool(ck_fond.Checked)
        v['avec_lant'] = bool(ck_lant.Checked)
        v['avec_acro'] = bool(ck_acro.Checked)
        v['acro_tour'] = int(cb_acro.SelectedIndex)
        v['avec_couv'] = bool(ck_couv.Checked)
        v['avec_auvent'] = bool(ck_auv.Checked)
        v['auv_cote'] = int(cb_auv.SelectedIndex)
        v['avec_bandeau'] = bool(ck_band.Checked)
        v['band_mode'] = int(cb_bmode.SelectedIndex)
        v['avec_passerelle'] = bool(ck_pass.Checked)
        v['avec_pr'] = bool(ck_pr.Checked)
        v['pr_type'] = int(cb_prt.SelectedIndex)
        v['pass_cote'] = int(cb_pass.SelectedIndex)
        v['esc_pos'] = int(cb_esc.SelectedIndex)
        v['evac_mode'] = int(cb_evac.SelectedIndex)
        v['avec_cv'] = cb_brc.SelectedIndex > 0
        v['cv_travees'] = int(cb_bays.SelectedIndex)
        v['cv_toiture'] = bool(ck_roof.Checked)
        v['cv_longpans'] = bool(ck_wall.Checked)
        v['avec_potelets'] = cb_pot.SelectedIndex > 0
        v['avec_lisses'] = cb_lis.SelectedIndex > 0
        return v

    def refresh(sender=None, args=None):
        try:
            v = read_values()
            errs = validate(v)
        except Exception:
            v, errs = None, [u"Valeur numérique invalide."]
        if v is not None and not errs:
            n = frame_count(v)
            surf = v['longueur'] * v['largeur']
            vol = surf * (v['h_sabliere'] + (v['h_faitage'] - v['h_sabliere']) / 2.0)
            pente = math.degrees(math.atan((v['h_faitage'] - v['h_sabliere']) / (v['largeur'] / 2.0)))
            lb_info.ForeColor = SD.Color.FromArgb(210, 210, 210)
            lb_info.Text = (u"Surface au sol : {0:.1f} m²    Volume : {1:.0f} m³    Pente toiture : {2:.1f}°\n"
                            u"Portiques : {3} (entraxe réel {4:.2f} m)    Hauteur au faîtage : {5:.2f} m").format(
                surf, vol, pente, n + 1, v['longueur'] / n, v['h_faitage'])
            bt_ok.Enabled = True
        else:
            lb_info.ForeColor = SD.Color.FromArgb(255, 120, 110)
            lb_info.Text = u"\n".join(errs)
            bt_ok.Enabled = False
        panel.Invalidate()

    # ---------------- Aperçu interactif avec poignées ----------------
    HANDLE_R = 6
    SNAP = 0.05          # pas d'accrochage (m)
    HANDLE_INFO = {
        'h_faitage':  (u"Faîtage",        WF.Cursors.SizeNS),
        'h_sabliere': (u"Sablière",       WF.Cursors.SizeNS),
        'largeur':    (u"Largeur",        WF.Cursors.SizeWE),
        'debord':     (u"Débord",         WF.Cursors.SizeWE),
        'porte':      (u"Porte",          WF.Cursors.SizeAll),
        'longueur':   (u"Longueur",       WF.Cursors.SizeWE),
        'largeur_p':  (u"Largeur",        WF.Cursors.SizeNS),
        'entraxe':    (u"Entraxe",        WF.Cursors.SizeWE),
    }
    ui = {'drag': None, 'hover': None, 'lay': None, 'handles': []}

    def read_soft():
        """Valeurs lisibles pour dessiner, même si la saisie n'est pas encore valide."""
        try:
            v = read_values()
        except Exception:
            return None
        if v['longueur'] <= 0 or v['largeur'] <= 0 or v['h_sabliere'] <= 0 or v['entraxe'] <= 0:
            return None
        if v['h_faitage'] < v['h_sabliere']:
            v['h_faitage'] = v['h_sabliere']
        v['debord'] = max(0.0, v['debord'])
        return v

    def layout(v):
        pw, ph = float(panel.Width), float(panel.Height)
        half = pw / 2.0
        W, L, Hr, ov = v['largeur'], v['longueur'], v['h_faitage'], v['debord']
        lay = {'pw': pw, 'ph': ph, 'half': half}
        lay['s'] = min((half - 50.0) / (W + 2 * ov), (ph - 70.0) / Hr)
        lay['cx'] = half / 2.0
        lay['base'] = ph - 30.0
        lay['sp'] = min((half - 50.0) / L, (ph - 70.0) / W)
        lay['ox'] = half + (half - L * lay['sp']) / 2.0
        lay['oy'] = (ph - W * lay['sp']) / 2.0 - 5
        return lay

    def P(x, y):
        return SD.PointF(float(x), float(y))

    def S(lay, v, y, z):
        return P(lay['cx'] + (y - v['largeur'] / 2.0) * lay['s'], lay['base'] - z * lay['s'])

    def Q(lay, v, x, y):
        return P(lay['ox'] + x * lay['sp'], lay['oy'] + (v['largeur'] - y) * lay['sp'])

    def compute_handles(lay, v):
        W, L, He, Hr, ov = v['largeur'], v['longueur'], v['h_sabliere'], v['h_faitage'], v['debord']
        slope = (Hr - He) / (W / 2.0)
        hs = [
            ('h_faitage',  S(lay, v, W / 2.0, Hr)),
            ('h_sabliere', S(lay, v, W, He)),
            ('largeur',    S(lay, v, W, 0)),
            ('debord',     S(lay, v, W + ov, He - ov * slope)),
            ('longueur',   Q(lay, v, L, W / 2.0)),
            ('largeur_p',  Q(lay, v, L / 2.0, 0)),
            ('entraxe',    Q(lay, v, min(v['entraxe'], L), W)),
        ]
        if v['door_mode'] != 0:
            hs.append(('porte', S(lay, v, W / 2.0 + v['porte_l'] / 2.0, v['porte_h'])))
        return hs

    def hit(x, y):
        for key, pt in ui['handles']:
            if abs(pt.X - x) <= HANDLE_R + 2 and abs(pt.Y - y) <= HANDLE_R + 2:
                return key
        return None

    def fmt(val):
        return (u"%g" % round(val, 2)).replace('.', ',')

    def snap(val):
        return round(val / SNAP) * SNAP

    def set_box(key, val):
        txt = fmt(val)
        if boxes[key].Text != txt:
            boxes[key].Text = txt   # déclenche refresh() -> réaffichage

    def on_paint(sender, e):
        v = read_soft()
        if v is None:
            ui['handles'] = []
            return
        lay = ui['drag']['lay'] if ui['drag'] else layout(v)
        ui['lay'] = lay
        g = e.Graphics
        g.SmoothingMode = D2D.SmoothingMode.AntiAlias
        half, ph = lay['half'], lay['ph']
        font = SD.Font("Segoe UI", 8.0)
        font_b = SD.Font("Segoe UI", 8.5, SD.FontStyle.Bold)
        txt = SD.SolidBrush(SD.Color.DimGray)
        pen_wall = SD.Pen(SD.Color.FromArgb(60, 60, 60), 2.0)
        cr = colors['couverture'] if v.get('avec_couverture') else [190, 60, 50]
        pen_roof = SD.Pen(SD.Color.FromArgb(int(cr[0]), int(cr[1]), int(cr[2])), 3.0)
        pen_door = SD.Pen(SD.Color.FromArgb(30, 110, 200), 1.5)
        pen_frame = SD.Pen(SD.Color.FromArgb(150, 150, 150), 1.0)
        pen_frame.DashStyle = D2D.DashStyle.Dash
        pen_sep = SD.Pen(SD.Color.Gainsboro, 1.0)

        W, L, He, Hr, ov = v['largeur'], v['longueur'], v['h_sabliere'], v['h_faitage'], v['debord']
        g.DrawLine(pen_sep, P(half, 5), P(half, ph - 5))

        # Coupe sur pignon
        base = lay['base']
        g.DrawLine(pen_frame, P(10, base), P(half - 10, base))
        polyline(g, pen_wall, [S(lay, v, 0, He), S(lay, v, 0, 0), S(lay, v, W, 0), S(lay, v, W, He)])
        if v.get('avec_bardage'):
            cb_ = colors['bardage']
            pen_bard = SD.Pen(SD.Color.FromArgb(int(cb_[0]), int(cb_[1]), int(cb_[2])), 4.0)
            sb = max(0.0, min(v.get('soubassement', 0.0), He))
            for yy, dxp in ((0.0, -4.0), (W, 4.0)):
                p1, p2 = S(lay, v, yy, sb), S(lay, v, yy, He)
                g.DrawLine(pen_bard, P(p1.X + dxp, p1.Y), P(p2.X + dxp, p2.Y))
            if sb > 0:
                pen_soub = SD.Pen(SD.Color.FromArgb(120, 120, 120), 4.0)
                for yy, dxp in ((0.0, -4.0), (W, 4.0)):
                    p1, p2 = S(lay, v, yy, 0.0), S(lay, v, yy, sb)
                    g.DrawLine(pen_soub, P(p1.X + dxp, p1.Y), P(p2.X + dxp, p2.Y))
        slope = (Hr - He) / (W / 2.0)
        ARC['on'] = int(v.get('treillis', 0)) == 4 and Hr - He > 0.05
        if v.get('avec_pr'):
            # pont roulant en coupe : poutres de roulement, corbeaux, pont
            pen_pr = SD.Pen(SD.Color.FromArgb(250, 200, 40), 3.0)
            hr_ = v.get('pr_h', 6.0) - v.get('pr_rail', 50) / 1000.0
            ex_ = v.get('pr_excent', 0.6)
            for yy, sg_ in ((0.0, 1.0), (W, -1.0)):
                yr_ = yy + sg_ * ex_
                polyline(g, pen_pr, [S(lay, v, yr_ - 0.15, hr_), S(lay, v, yr_ + 0.15, hr_),
                                     S(lay, v, yr_ + 0.15, hr_ - 0.3), S(lay, v, yr_ - 0.15, hr_ - 0.3),
                                     S(lay, v, yr_ - 0.15, hr_)])
                g.DrawLine(pen_pr, S(lay, v, yy, hr_ - 0.4), S(lay, v, yr_ + sg_ * 0.15, hr_ - 0.4))
            zp_ = v.get('pr_h', 6.0) + 0.2
            g.DrawLine(pen_pr, S(lay, v, ex_, zp_), S(lay, v, W - ex_, zp_))
            g.DrawLine(pen_pr, S(lay, v, ex_, zp_ + 0.4), S(lay, v, W - ex_, zp_ + 0.4))
        if v.get('avec_passerelle'):
            # passerelles vues en coupe (plancher + garde-corps)
            pen_pas = SD.Pen(SD.Color.FromArgb(240, 170, 60), 3.0)
            hpp, wpp = v.get('pass_h', 3.5), v.get('pass_w', 1.2)
            mp = int(v.get('pass_cote', 0))
            for yy, sg_, ok_ in ((0.0, 1.0, mp in (0, 2)), (W, -1.0, mp in (1, 2))):
                if ok_:
                    g.DrawLine(pen_pas, S(lay, v, yy, hpp), S(lay, v, yy + sg_ * wpp, hpp))
                    g.DrawLine(pen_pas, S(lay, v, yy + sg_ * wpp, hpp), S(lay, v, yy + sg_ * wpp, hpp + 1.1))
        if v.get('avec_auvent') and int(v.get('auv_cote', 0)) < 3:
            # auvents de long-pan vus en coupe
            ca_ = colors.get('couverture', DEF_COL_ROOF)
            pen_auv = SD.Pen(SD.Color.FromArgb(int(ca_[0]), int(ca_[1]), int(ca_[2])), 3.0)
            ha, da = v.get('auv_h', 4.0), v.get('auv_p', 2.0)
            dr = da * math.tan(math.radians(v.get('auv_pente', 8)))
            md = int(v.get('auv_cote', 0))
            for yy, sg_, ok_ in ((0.0, -1.0, md in (0, 2)), (W, 1.0, md in (1, 2))):
                if ok_:
                    g.DrawLine(pen_auv, S(lay, v, yy, ha), S(lay, v, yy + sg_ * da, ha - dr))
        if v.get('avec_acro'):
            # acrotères : parois prolongées, couverture arrêtée à l'intérieur
            ov = -(v.get('acro_gap', 0.3) if v.get('avec_eaux') else 0.0)
            za = (Hr if int(v.get('acro_tour', 0)) == 1 else He) + 0.2 + v.get('acro_h', 0.6)
            pen_acro = SD.Pen(SD.Color.FromArgb(200, 200, 205), 4.0)
            for yy in (0.0, W):
                p1, p2 = S(lay, v, yy, He), S(lay, v, yy, za)
                g.DrawLine(pen_acro, p1, p2)
                if v.get('avec_couv'):
                    g.DrawLine(pen_frame, P(p2.X - 6, p2.Y), P(p2.X + 6, p2.Y))
        if ARC['on']:
            ca_, Ra_, zca_ = arc_geom(W, He, Hr)
            lim_ = min(Ra_ - 1e-6, ca_ + max(ov, 0.0))
            pts_ = [S(lay, v, ca_ + lim_ * (2.0 * k / 40.0 - 1.0),
                      arc_z(ca_ + lim_ * (2.0 * k / 40.0 - 1.0), W, He, Hr)) for k in range(41)]
            polyline(g, pen_roof, pts_)
        else:
            polyline(g, pen_roof, [S(lay, v, -ov, He - ov * slope), S(lay, v, W / 2.0, Hr),
                                   S(lay, v, W + ov, He - ov * slope)])
        if v.get('avec_eaux') and v.get('avec_toiture'):
            ce = colors['eaux']
            pen_eau = SD.Pen(SD.Color.FromArgb(int(ce[0]), int(ce[1]), int(ce[2])), 2.0)
            gw = max(0.05, v.get('gout_l', 150) / 1000.0)
            ze = He - ov * slope
            for yedge, sg in ((-ov, -1.0), (W + ov, 1.0)):
                yi = yedge - sg * 0.25 * gw
                yo = yi + sg * gw
                polyline(g, pen_eau, [S(lay, v, yi, ze), S(lay, v, yi, ze - 0.7 * gw),
                                      S(lay, v, yo, ze - 0.7 * gw), S(lay, v, yo, ze)])
                ywall = 0.0 if sg < 0 else W
                g.DrawLine(pen_eau, S(lay, v, ywall + sg * 0.15, 0.1),
                           S(lay, v, ywall + sg * 0.15, ze - 0.7 * gw - 0.3))
                g.DrawLine(pen_eau, S(lay, v, ywall + sg * 0.15, ze - 0.7 * gw - 0.3),
                           S(lay, v, (yi + yo) / 2.0, ze - 0.7 * gw))
        if v.get('avec_fermes') and Hr - He > 0.05:
            pen_trs = SD.Pen(SD.Color.FromArgb(120, 90, 40), 1.0)
            for (ya, za), (yb, zb), role in truss_members(W, He, Hr, max(2, int(v.get('panneaux', 8))),
                                                         v.get('treillis', 0)):
                g.DrawLine(pen_trs, S(lay, v, ya, za), S(lay, v, yb, zb))
        if v.get('avec_pannes') and v.get('entraxe_pannes', 0) >= 0.3:
            br_pur = SD.SolidBrush(SD.Color.FromArgb(0, 140, 70))
            for (yy, zz) in purlin_positions(W, He, Hr, v['entraxe_pannes'], 0.12):
                c = S(lay, v, yy, zz)
                g.FillRectangle(br_pur, SD.RectangleF(float(c.X - 2.5), float(c.Y - 5), 5.0, 5.0))
        if v.get('avec_potelets') and v.get('entraxe_potelets', 0) >= 1.0:
            pen_pot = SD.Pen(SD.Color.FromArgb(70, 110, 170), 2.0)
            dl_p = v['porte_l'] if v['door_mode'] != 0 else 0.0
            for yy in gable_post_positions(W, v['entraxe_potelets'], dl_p, 0.3):
                ztop = He + (Hr - He) * (1.0 - abs(yy - W / 2.0) / (W / 2.0))
                g.DrawLine(pen_pot, S(lay, v, yy, 0), S(lay, v, yy, ztop))
        if v.get('avec_lisses') and v.get('entraxe_lisses', 0) >= 0.5:
            br_lis = SD.SolidBrush(SD.Color.FromArgb(200, 120, 30))
            sb_l = v.get('soubassement', 0.0) if v.get('avec_bardage') else 0.0
            zb_l = sb_l + 0.15 if sb_l > 0.05 else 0.3
            for zz in girt_levels(zb_l, He - 0.15, v['entraxe_lisses'])[0]:
                for yy, dxp in ((0.0, -9.0), (W, 4.0)):
                    c = S(lay, v, yy, zz)
                    g.FillRectangle(br_lis, SD.RectangleF(float(c.X + dxp), float(c.Y - 2.5), 5.0, 5.0))
        if v.get('avec_fondations') and (v.get('avec_poteaux') or v.get('avec_potelets')):
            br_f = SD.SolidBrush(SD.Color.FromArgb(185, 180, 170))
            pen_f = SD.Pen(SD.Color.FromArgb(120, 115, 105), 1.0)
            fp_, fh_ = v.get('fond_p', 0.3), v.get('fond_h', 0.5)
            spots = []
            if v.get('avec_poteaux'):
                spots += [(0.0, v.get('fond_a', 1.5)), (W, v.get('fond_a', 1.5))]
            if v.get('avec_potelets') and v.get('entraxe_potelets', 0) >= 1.0:
                dl_f = v['porte_l'] if v['door_mode'] != 0 else 0.0
                spots += [(yy, v.get('fond_b', 0.8))
                          for yy in gable_post_positions(W, v['entraxe_potelets'], dl_f, 0.3)]
            for yy, a in spots:
                p1, p2 = S(lay, v, yy - a / 2.0, -fp_), S(lay, v, yy + a / 2.0, -fp_ - fh_)
                rc = SD.RectangleF(float(p1.X), float(p1.Y), float(max(2.0, p2.X - p1.X)),
                                   float(max(2.0, p2.Y - p1.Y)))
                g.FillRectangle(br_f, rc)
                polyline(g, pen_f, [P(rc.X, rc.Y), P(rc.X + rc.Width, rc.Y),
                                    P(rc.X + rc.Width, rc.Y + rc.Height), P(rc.X, rc.Y + rc.Height)], True)
                if fp_ > 0.01:
                    q1, q2 = S(lay, v, yy - 0.2, 0.0), S(lay, v, yy + 0.2, -fp_)
                    g.FillRectangle(br_f, SD.RectangleF(float(q1.X), float(q1.Y),
                                                         float(max(1.0, q2.X - q1.X)),
                                                         float(max(1.0, q2.Y - q1.Y))))
        if v.get('avec_poteaux'):
            pen_col = SD.Pen(SD.Color.FromArgb(90, 90, 90), 3.0)
            g.DrawLine(pen_col, S(lay, v, 0, 0), S(lay, v, 0, He))
            g.DrawLine(pen_col, S(lay, v, W, 0), S(lay, v, W, He))
        if v['door_mode'] != 0:
            dl, dh = v['porte_l'], v['porte_h']
            polyline(g, pen_door, [S(lay, v, W / 2.0 - dl / 2.0, 0), S(lay, v, W / 2.0 - dl / 2.0, dh),
                                   S(lay, v, W / 2.0 + dl / 2.0, dh), S(lay, v, W / 2.0 + dl / 2.0, 0)])
        text(g, u"Portée {0} m".format(fmt(W)), font, txt, P(lay['cx'] - 30, base + 6))
        top = S(lay, v, W / 2.0, Hr)
        text(g, u"{0} m".format(fmt(Hr)), font, txt, P(top.X + 10, top.Y - 16))
        eave = S(lay, v, 0, He)
        text(g, u"{0} m".format(fmt(He)), font, txt, P(4, eave.Y - 7))

        # Plan
        n = frame_count(v)
        for i in range(n + 1):
            x = L * i / float(n)
            g.DrawLine(pen_frame, Q(lay, v, x, 0), Q(lay, v, x, W))
        polyline(g, pen_wall, [Q(lay, v, 0, 0), Q(lay, v, L, 0), Q(lay, v, L, W), Q(lay, v, 0, W)], closed=True)
        if v.get('avec_cv'):
            pen_cv = SD.Pen(SD.Color.FromArgb(160, 0, 160), 1.0)
            pen_cvw = SD.Pen(SD.Color.FromArgb(160, 0, 160), 3.0)
            for b in braced_bays(n, v.get('cv_travees', 0)):
                xa, xb = L * b / float(n), L * (b + 1) / float(n)
                if v.get('cv_toiture'):
                    for ye in (0.0, W):
                        g.DrawLine(pen_cv, Q(lay, v, xa, ye), Q(lay, v, xb, W / 2.0))
                        g.DrawLine(pen_cv, Q(lay, v, xb, ye), Q(lay, v, xa, W / 2.0))
                if v.get('cv_longpans'):
                    for ye in (0.0, W):
                        g.DrawLine(pen_cvw, Q(lay, v, xa, ye), Q(lay, v, xb, ye))
        if v.get('avec_poteaux'):
            br_col = SD.SolidBrush(SD.Color.FromArgb(70, 70, 70))
            for i in range(n + 1):
                x = L * i / float(n)
                for yy in (0, W):
                    c = Q(lay, v, x, yy)
                    g.FillRectangle(br_col, SD.RectangleF(float(c.X - 3), float(c.Y - 3), 6.0, 6.0))
        if v['door_mode'] != 0:
            dl = v['porte_l']
            if v['door_mode'] in (1, 3):
                g.DrawLine(pen_door, Q(lay, v, 0, W / 2.0 - dl / 2.0), Q(lay, v, 0, W / 2.0 + dl / 2.0))
            if v['door_mode'] in (2, 3):
                g.DrawLine(pen_door, Q(lay, v, L, W / 2.0 - dl / 2.0), Q(lay, v, L, W / 2.0 + dl / 2.0))
        sw = Q(lay, v, 0, 0)
        text(g, u"Longueur {0} m".format(fmt(L)), font, txt, P(sw.X, sw.Y + 14))
        mid = Q(lay, v, 0, W / 2.0)
        text(g, u"O", font, txt, P(mid.X - 14, mid.Y - 7))
        text(g, u"E", font, txt, P(Q(lay, v, L, 0).X + 10, mid.Y - 7))

        # Poignées
        ui['handles'] = compute_handles(lay, v)
        active = ui['drag']['key'] if ui['drag'] else ui['hover']
        for key, pt in ui['handles']:
            on = (key == active)
            fill = SD.SolidBrush(SD.Color.FromArgb(255, 140, 0) if on else SD.Color.FromArgb(0, 120, 215))
            r = HANDLE_R + (2 if on else 0)
            g.FillRectangle(fill, SD.RectangleF(float(pt.X - r), float(pt.Y - r), float(2 * r), float(2 * r)))
            polyline(g, SD.Pens.White, [P(pt.X - r, pt.Y - r), P(pt.X + r, pt.Y - r),
                                         P(pt.X + r, pt.Y + r), P(pt.X - r, pt.Y + r)], closed=True)
        if active:
            for key, pt in ui['handles']:
                if key == active:
                    label = HANDLE_INFO[key][0]
                    if key == 'porte':
                        val = u"{0} x {1} m".format(fmt(v['porte_l']), fmt(v['porte_h']))
                    else:
                        k = 'largeur' if key == 'largeur_p' else key
                        val = u"{0} m".format(fmt(v[k]))
                    text(g, u"{0} : {1}".format(label, val), font_b,
                         SD.SolidBrush(SD.Color.FromArgb(200, 100, 0)), P(pt.X + 10, pt.Y + 6))

    def on_mouse_down(sender, e):
        key = hit(e.X, e.Y)
        if key is None or ui['lay'] is None:
            return
        v = read_soft()
        if v is None:
            return
        # Échelle figée pendant le glisser : la poignée suit le curseur
        ui['drag'] = {'key': key, 'x0': e.X, 'y0': e.Y, 'v0': dict(v), 'lay': dict(ui['lay'])}
        panel.Capture = True

    def on_mouse_move(sender, e):
        d = ui['drag']
        if d is None:
            key = hit(e.X, e.Y)
            if key != ui['hover']:
                ui['hover'] = key
                panel.Cursor = HANDLE_INFO[key][1] if key else WF.Cursors.Default
                panel.Invalidate()
            return
        v0, lay = d['v0'], d['lay']
        dx, dy = float(e.X - d['x0']), float(e.Y - d['y0'])
        s, sp = lay['s'], lay['sp']
        key = d['key']
        if key == 'h_faitage':
            hr = max(v0['h_sabliere'], snap(v0['h_faitage'] - dy / s))
            set_box('releve', max(0.0, snap(hr - v0['h_sabliere'])))
        elif key == 'h_sabliere':
            # le relèvement est conservé : le faîtage suit les poteaux
            he = max(0.5, snap(v0['h_sabliere'] - dy / s))
            set_box('h_sabliere', he)
        elif key == 'largeur':
            set_box('largeur', max(1.0, snap(v0['largeur'] + 2.0 * dx / s)))
        elif key == 'largeur_p':
            set_box('largeur', max(1.0, snap(v0['largeur'] + dy / sp)))
        elif key == 'debord':
            set_box('debord', max(0.0, snap(v0['debord'] + dx / s)))
        elif key == 'longueur':
            set_box('longueur', max(1.0, snap(v0['longueur'] + dx / sp)))
        elif key == 'entraxe':
            set_box('entraxe', min(v0['longueur'], max(1.0, snap(v0['entraxe'] + dx / sp))))
        elif key == 'porte':
            dl = min(v0['largeur'] - 0.4, max(0.5, snap(v0['porte_l'] + 2.0 * dx / s)))
            dh = min(v0['h_sabliere'] - 0.1, max(0.5, snap(v0['porte_h'] - dy / s)))
            set_box('porte_l', dl)
            set_box('porte_h', dh)
        panel.Invalidate()

    def on_mouse_up(sender, e):
        if ui['drag'] is not None:
            ui['drag'] = None
            panel.Capture = False
            panel.Invalidate()   # recadrage automatique à la nouvelle taille

    def on_ok(sender, args):
        try:
            v = read_values()
        except Exception:
            WF.MessageBox.Show(u"Valeur numérique invalide.", u"Hangar paramétrique")
            return
        errs = validate(v)
        if errs:
            WF.MessageBox.Show(u"\n".join(errs), u"Hangar paramétrique")
            return
        v['niveau'] = str(cb_lvl.SelectedItem)
        v['type_mur'] = str(cb_wt.SelectedItem)
        v['type_dalle'] = str(cb_ft.SelectedItem)
        v['type_toit'] = str(cb_rt.SelectedItem)
        v['type_bardage'] = str(cb_bard.SelectedItem)
        v['type_couverture'] = str(cb_rt.SelectedItem)
        v['couleur_bardage'] = colors['bardage']
        v['couleur_couverture'] = colors['couverture']
        v['couleur_eaux'] = colors['eaux']
        state['bard_entry'] = bard_entries[cb_bard.SelectedIndex]
        state['roof_entry'] = roof_entries[cb_rt.SelectedIndex]
        v['type_poteau'] = str(cb_col.SelectedItem)
        v['type_ferme'] = str(cb_trs.SelectedItem)
        v['idx'] = (cb_lvl.SelectedIndex, cb_wt.SelectedIndex, cb_ft.SelectedIndex)
        state['col_entry'] = col_entries[cb_col.SelectedIndex]
        state['trs_entry'] = trs_entries[cb_trs.SelectedIndex]
        state['pur_entry'] = pur_entries[cb_pur.SelectedIndex]
        state['brc_entry'] = brc_entries[cb_brc.SelectedIndex]
        state['pot_entry'] = pot_entries[cb_pot.SelectedIndex]
        state['lis_entry'] = lis_entries[cb_lis.SelectedIndex]
        state['foot_entry'] = foot_entries[cb_foot.SelectedIndex]
        state['door_entry'] = door_entries[cb_dfam.SelectedIndex]
        state['lant_entry'] = lant_entries[cb_lant.SelectedIndex]
        state['sweep_type'] = couv_entries[cb_couv.SelectedIndex][1]
        state['fascia_type'] = band_entries[cb_band.SelectedIndex][1]
        state['pass_floor'] = pfl_entries[cb_pfl.SelectedIndex][1]
        state['rw_entry'] = rw_entries[cb_rw.SelectedIndex]
        state['jar_entry'] = jar_entries[cb_jar.SelectedIndex]
        state['plat_entry'] = plat_entries[cb_plat.SelectedIndex]
        v['type_jarret'] = str(cb_jar.SelectedItem)
        v['type_platine'] = str(cb_plat.SelectedItem)
        state['brk_entry'] = brk_entries[cb_brk.SelectedIndex]
        state['pg_entry'] = pg_entries[cb_pg.SelectedIndex]
        state['ec_entry'] = ec_entries[cb_ec.SelectedIndex]
        state['cr_entry'] = cr_entries[cb_cr.SelectedIndex]
        for k_, c_ in (('type_rw', cb_rw), ('type_brk', cb_brk), ('type_pg', cb_pg),
                       ('type_ec', cb_ec), ('type_pont', cb_cr)):
            v[k_] = str(c_.SelectedItem)
        state['rail_type'] = rail_entries[cb_rail.SelectedIndex][1]
        state['stair_type'] = stair_entries[cb_stair.SelectedIndex][1]
        v['type_plancher_pass'] = str(cb_pfl.SelectedItem)
        v['type_garde_corps'] = str(cb_rail.SelectedItem)
        v['type_escalier'] = str(cb_stair.SelectedItem)
        v['type_bandeau'] = str(cb_band.SelectedItem)
        state['prof_entry'] = prof_entries[cb_prof.SelectedIndex]
        v['type_couvertine'] = str(cb_couv.SelectedItem)
        v['profil_couvertine'] = str(cb_prof.SelectedItem)
        state['cheneau_type'] = chen_entries[cb_chen.SelectedIndex][1]
        v['type_lanterneau'] = str(cb_lant.SelectedItem)
        v['type_cheneau'] = str(cb_chen.SelectedItem)
        v['type_porte'] = str(cb_dfam.SelectedItem)
        v['porte_style'] = int(cb_dstyle.SelectedIndex)
        v['couleur_porte'] = colors['porte']
        state['gutter_type'] = gut_entries[cb_gut.SelectedIndex][1]
        state['pipe_type'] = pip_entries[cb_pip.SelectedIndex][1]
        v['type_semelle'] = str(cb_foot.SelectedItem)
        v['type_gouttiere'] = str(cb_gut.SelectedItem)
        v['type_descente'] = str(cb_pip.SelectedItem)
        v['type_potelet'] = str(cb_pot.SelectedItem)
        v['type_lisse'] = str(cb_lis.SelectedItem)
        v['type_panne'] = str(cb_pur.SelectedItem)
        v['type_cv'] = str(cb_brc.SelectedItem)
        state['values'] = v
        state['action'] = 'build'
        form.DialogResult = WF.DialogResult.OK
        form.Close()

    def on_delete(sender, args):
        r = WF.MessageBox.Show(u"Supprimer le hangar paramétrique du modèle ?", u"Hangar paramétrique",
                               WF.MessageBoxButtons.YesNo, WF.MessageBoxIcon.Question)
        if r == WF.DialogResult.Yes:
            state['action'] = 'delete'
            form.DialogResult = WF.DialogResult.OK
            form.Close()

    def on_cancel(sender, args):
        form.DialogResult = WF.DialogResult.Cancel
        form.Close()

    h_refresh = safe(refresh)
    for tb in boxes.values():
        tb.TextChanged += h_refresh
    cb_door.SelectedIndexChanged += h_refresh
    bt_cporte.Click += safe(pick_porte)
    ck_lant.CheckedChanged += h_refresh
    ck_lant.CheckedChanged += safe(on_lant)
    on_lant()
    for c in (ck_acro, ck_couv):
        c.CheckedChanged += h_refresh
        c.CheckedChanged += safe(on_acro)
    cb_acro.SelectedIndexChanged += h_refresh
    on_acro()
    for c in (ck_auv, ck_band):
        c.CheckedChanged += h_refresh
        c.CheckedChanged += safe(on_auv)
    cb_auv.SelectedIndexChanged += h_refresh
    on_auv()
    ck_pass.CheckedChanged += h_refresh
    ck_pass.CheckedChanged += safe(on_pass)
    cb_pass.SelectedIndexChanged += h_refresh
    on_pass()
    ck_pr.CheckedChanged += h_refresh
    ck_pr.CheckedChanged += safe(on_pr)
    cb_prt.SelectedIndexChanged += h_refresh
    for c in (cb_ob, cb_oc, cb_os):
        c.SelectedIndexChanged += h_refresh
    ck_auto.CheckedChanged += h_refresh
    on_pr()
    for c in (ck_jar, ck_plat):
        c.CheckedChanged += h_refresh
        c.CheckedChanged += safe(on_jar)
    on_jar()
    cb_evac.SelectedIndexChanged += h_refresh
    cb_col.SelectedIndexChanged += h_refresh
    cb_trs.SelectedIndexChanged += h_refresh
    cb_kind.SelectedIndexChanged += h_refresh
    cb_pur.SelectedIndexChanged += h_refresh
    cb_bard.SelectedIndexChanged += h_refresh
    cb_rt.SelectedIndexChanged += h_refresh
    cb_bard.SelectedIndexChanged += safe(on_bard)
    cb_rt.SelectedIndexChanged += safe(on_roof)
    bt_cbard.Click += safe(pick_bard)
    bt_croof.Click += safe(pick_roof)
    on_bard()
    on_roof()
    cb_brc.SelectedIndexChanged += h_refresh
    cb_bays.SelectedIndexChanged += h_refresh
    ck_roof.CheckedChanged += h_refresh
    ck_wall.CheckedChanged += h_refresh
    ck_eaux.CheckedChanged += h_refresh
    ck_eaux.CheckedChanged += safe(on_eaux)
    ck_fond.CheckedChanged += h_refresh
    ck_fond.CheckedChanged += safe(on_fond)
    on_fond()
    bt_ceau.Click += safe(pick_eau)
    on_eaux()
    bt_pur.Click += safe(browse_pur)
    bt_brc.Click += safe(browse_brc)
    bt_col.Click += safe(browse_col)
    bt_trs.Click += safe(browse_trs)
    bt_pot.Click += safe(browse_pot)
    bt_lis.Click += safe(browse_lis)
    cb_pot.SelectedIndexChanged += h_refresh
    cb_lis.SelectedIndexChanged += h_refresh
    panel.Paint += safe(on_paint)
    panel.MouseDown += safe(on_mouse_down)
    panel.MouseMove += safe(on_mouse_move)
    panel.MouseUp += safe(on_mouse_up)
    bt_ok.Click += safe(on_ok)
    bt_del.Click += safe(on_delete)
    bt_cancel.Click += safe(on_cancel)

    def theme(parent):
        for c in parent.Controls:
            keep = c.Tag is not None and str(c.Tag) == KEEP
            if not keep:
                if isinstance(c, WF.GroupBox):
                    c.BackColor = BG
                    c.ForeColor = TXT
                elif isinstance(c, WF.ComboBox):
                    c.FlatStyle = WF.FlatStyle.Flat
                    c.BackColor = FIELD
                    c.ForeColor = TXT
                elif isinstance(c, WF.TextBox):
                    c.BorderStyle = WF.BorderStyle.FixedSingle
                    c.BackColor = FIELD
                    c.ForeColor = TXT
                elif isinstance(c, WF.Button):
                    c.FlatStyle = WF.FlatStyle.Flat
                    c.FlatAppearance.BorderColor = SD.Color.FromArgb(80, 80, 80)
                    c.BackColor = SD.Color.FromArgb(45, 45, 45)
                    c.ForeColor = TXT
                elif isinstance(c, (WF.CheckBox, WF.Label)):
                    c.ForeColor = TXT
            if c.Controls.Count > 0:
                theme(c)

    try:
        theme(form)
        bt_ok.BackColor = ACCENT
        bt_ok.ForeColor = SD.Color.White
        bt_ok.FlatAppearance.BorderColor = ACCENT
        bt_ok.Font = SD.Font("Segoe UI Semibold", 9.5)
    except Exception:
        pass

    h_refresh()
    form.ShowDialog()
    form.Dispose()
    return state


# --------------------------------------------------------------------------
# Programme principal
# --------------------------------------------------------------------------
COLOR_NAMES = {
    u"blanc": [245, 245, 240], u"noir": [30, 30, 30], u"gris": [176, 184, 192],
    u"gris clair": [205, 208, 210], u"gris fonce": [96, 104, 112], u"gris foncé": [96, 104, 112],
    u"anthracite": [56, 62, 66], u"argent": [192, 192, 192], u"zinc": [150, 156, 162],
    u"rouge": [160, 40, 35], u"bordeaux": [110, 30, 35], u"tuile": [180, 80, 50],
    u"brique": [170, 75, 55], u"orange": [230, 120, 30], u"jaune": [235, 200, 40],
    u"beige": [215, 200, 170], u"sable": [200, 180, 140], u"marron": [110, 75, 50],
    u"brun": [90, 60, 40], u"vert": [50, 110, 60], u"vert fonce": [30, 70, 45],
    u"vert foncé": [30, 70, 45], u"bleu": [40, 80, 150], u"bleu fonce": [25, 45, 90],
    u"bleu foncé": [25, 45, 90], u"bleu ciel": [120, 170, 220],
}


def parse_color(txt):
    """Couleur saisie dans le Player : « #RRGGBB », « R,G,B » (ou R;G;B,
    R G B) ou un nom (gris, anthracite, blanc, rouge…). None si illisible."""
    if not txt:
        return None
    t = (u"%s" % txt).strip().lower()
    if t in COLOR_NAMES:
        return list(COLOR_NAMES[t])
    h = t.lstrip('#')
    if len(h) == 6 and all(c in '0123456789abcdef' for c in h):
        return [int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)]
    parts = [x for x in t.replace(';', ',').replace(' ', ',').split(',') if x]
    if len(parts) == 3:
        try:
            vals = [int(round(float(x))) for x in parts]
            if all(0 <= x <= 255 for x in vals):
                return vals
        except Exception:
            pass
    return None


def find_type_by_name(types, name, exact=False):
    """Type dont le nom vaut name (casse ignorée), sinon le contient."""
    if not name:
        return None
    low = (u"%s" % name).strip().lower()
    for t in types:
        if elem_name(t).lower() == low:
            return t
    if not exact:
        for t in types:
            if low in elem_name(t).lower():
                return t
    return None


def unwrap(x):
    """Élément Revit (API) derrière un élément Dynamo."""
    if x is None:
        return None
    try:
        return UnwrapElement(x)
    except Exception:
        pass
    return getattr(x, 'InternalElement', x)


def index_by_id(elems, sel, default):
    if sel is None:
        return default
    try:
        sid = sel.Id.IntegerValue
    except Exception:
        return default
    for i, e in enumerate(elems):
        if e.Id.IntegerValue == sid:
            return i
    return default


def player_struct_entry(enabled, symbols, files, saved_label, prefs, sel=None, rfa=None):
    """Choix d'une famille de structure sans fenêtre, par ordre de priorité :
    fichier .rfa indiqué dans le Player, type choisi dans la liste déroulante
    du Player, choix mémorisé par la fenêtre, profil préféré disponible."""
    if not enabled:
        return ('none', None, NONE_LABEL)
    if rfa and rfa.lower().endswith('.rfa') and os.path.isfile(rfa):
        return ('file', rfa, LIB_TAG + os.path.basename(rfa))
    if sel is not None and isinstance(sel, DB.FamilySymbol):
        return ('sym', sel, symbol_label(sel))
    entries, loaded = [], set()
    for sy in symbols:
        entries.append(('sym', sy, symbol_label(sy)))
        loaded.add(sy.FamilyName)
    for f in files:
        if os.path.splitext(os.path.basename(f))[0] not in loaded:
            entries.append(('file', f, LIB_TAG + os.path.basename(f)))
    for e in entries:
        if e[2] == saved_label:
            return e
    if not entries:
        return ('none', None, NONE_LABEL)
    return entries[max(0, pick_preferred([e[2] for e in entries], prefs))]


def player_env_entry(mode, types, saved_label, create_label, sel=None, name=None):
    """Bardage / couverture dans le Player.
    mode 0 : aucun ; 1 : type bac acier créé par le script ;
    2 : type existant du projet, choisi dans la liste déroulante (sel) ou par
    son nom (name, nom exact ou partie du nom), sinon le type mémorisé par la
    fenêtre, sinon le premier type du projet."""
    if mode is True:
        mode = 1
    if not mode:
        return ('none', None, NONE_LABEL)
    if int(mode) == 1:
        return ('create', None, create_label)
    if sel is not None:
        try:
            sid = sel.Id.IntegerValue
            for t in types:
                if t.Id.IntegerValue == sid:
                    return ('type', t, elem_name(t))
        except Exception:
            pass
    if name:
        low = name.lower()
        for t in types:
            if elem_name(t).lower() == low:
                return ('type', t, elem_name(t))
        for t in types:
            if low in elem_name(t).lower():
                return ('type', t, elem_name(t))
    for t in types:
        if elem_name(t) == saved_label:
            return ('type', t, saved_label)
    if types:
        return ('type', types[0], elem_name(types[0]))
    return ('create', None, create_label)


def player_state(inputs, levels, wall_types, floor_types, roof_types, col_symbols, frm_symbols,
                 lib_cols, lib_frms, saved, extra=None):
    extra = extra or {}
    """Construit l'équivalent du résultat de la fenêtre à partir des entrées
    Dynamo Player. Les types Revit et les familles sont ceux choisis lors du
    dernier passage par la fenêtre (parametres.json), sinon des valeurs par
    défaut raisonnables."""
    v = {}
    for spec, val in zip(PLAYER_INPUTS, inputs):
        key, label, default, lo, hi, step = spec
        if isinstance(val, (list, tuple)):
            val = val[0] if val else None
        if val is None:
            val = default
        if step is None:
            v[key] = bool(val)
        elif step == 'text':
            v[key] = (u"%s" % val).strip() if val else u""
        elif step == 'file':
            v[key] = (u"%s" % val).strip().strip('"') if val else u""
        elif isinstance(step, str) and step.startswith('sel:'):
            v[key] = unwrap(val)
        else:
            v[key] = float(val)
    for key, label, default, lo, hi, step in PLAYER_INPUTS[len(inputs):]:
        v[key] = default            # entrées manquantes : valeurs par défaut
    for key in PLAYER_INT_KEYS:
        v[key] = int(round(float(v[key])))
    # Choix de familles faits dans le Player (retirés de v : non mémorisables)
    pick = {}
    bad_types = []
    for key in [k for k in list(v.keys()) if k.startswith(('sel_', 'rfa_', 'txt_'))]:
        pick[key] = v.pop(key)
    if v.pop('supprimer', False):
        return {'action': 'delete'}
    if not v.pop('avec_cv', True):
        v['cv_toiture'] = False
        v['cv_longpans'] = False
    v['h_faitage'] = v['h_sabliere'] + v['releve']

    def index_of(labels, saved_label, default=0):
        return labels.index(saved_label) if saved_label in labels else default

    lvl_labels = [level_name(l) for l in levels]
    wt_labels = [elem_name(w) for w in wall_types]
    ft_labels = [NONE_LABEL] + [elem_name(f) for f in floor_types]
    i_lvl = index_of(lvl_labels, saved.get('niveau'))
    i_wt = index_of(wt_labels, saved.get('type_mur'))
    i_ft = index_of(ft_labels, saved.get('type_dalle'), 1 if floor_types else 0)
    # listes déroulantes du Player prioritaires sur les choix mémorisés
    i_lvl = index_by_id(levels, pick.get('sel_niveau'), i_lvl)
    i_wt = index_by_id(wall_types, pick.get('sel_mur'), i_wt)
    k_ft = index_by_id(floor_types, pick.get('sel_dalle'), -1)
    if k_ft >= 0:
        i_ft = k_ft + 1
    v['idx'] = (i_lvl, i_wt, i_ft)
    v['niveau'] = lvl_labels[i_lvl]
    v['type_mur'] = wt_labels[i_wt]
    v['type_dalle'] = ft_labels[i_ft]

    st = {'action': 'build'}
    st['col_entry'] = player_struct_entry(v['avec_poteaux'], col_symbols, lib_cols,
                                          saved.get('type_poteau'), COL_PREF,
                                          pick.get('sel_poteau'), pick.get('rfa_poteau'))
    st['trs_entry'] = player_struct_entry(v['avec_fermes'], frm_symbols, lib_frms,
                                          saved.get('type_ferme'), TRUSS_PREF,
                                          pick.get('sel_ferme'), pick.get('rfa_ferme'))
    st['pur_entry'] = player_struct_entry(v['avec_pannes'], frm_symbols, lib_frms,
                                          saved.get('type_panne'), PURLIN_PREF,
                                          pick.get('sel_panne'), pick.get('rfa_panne'))
    st['brc_entry'] = player_struct_entry(v['cv_toiture'] or v['cv_longpans'] or (
        bool(v.get('avec_pr')) and (int(v.get('pr_cv', 1)) > 0 or bool(v.get('pr_frein')))), frm_symbols, lib_frms,
                                          saved.get('type_cv'), BRACE_PREF,
                                          pick.get('sel_cv'), pick.get('rfa_cv'))
    st['pot_entry'] = player_struct_entry(v['avec_potelets'], col_symbols, lib_cols,
                                          saved.get('type_potelet'), POST_PREF,
                                          pick.get('sel_potelet'), pick.get('rfa_potelet'))
    st['lis_entry'] = player_struct_entry(v['avec_lisses'], frm_symbols, lib_frms,
                                          saved.get('type_lisse'), GIRT_PREF,
                                          pick.get('sel_lisse'), pick.get('rfa_lisse'))
    for ek, sk, sel_k, prefs_ in (('rw_entry', 'type_rw', 'sel_rw', RW_PREF),
                                  ('brk_entry', 'type_brk', 'sel_brk', BRK_PREF),
                                  ('pg_entry', 'type_pg', 'sel_pg', PG_PREF),
                                  ('ec_entry', 'type_ec', 'sel_ec', EC_PREF)):
        st[ek] = player_struct_entry(bool(v.get('avec_pr')), frm_symbols, lib_frms,
                                     saved.get(sk), prefs_, pick.get(sel_k), None)
        v[sk] = st[ek][2]
    sel_j = pick.get('sel_jarret')
    if sel_j is not None:
        st['jar_entry'] = ('sym', sel_j, symbol_label(sel_j))
    else:
        js_ = [x for x in frm_symbols if symbol_label(x) == saved.get('type_jarret')]
        st['jar_entry'] = ('sym', js_[0], symbol_label(js_[0])) if js_ else ('none', None, NO_JAR)
    v['type_jarret'] = st['jar_entry'][2]
    # Platine : texte (connexion puis type de semelle), choix mémorisé, auto
    conns = extra.get('conn_types', [])
    foots = extra.get('foot_symbols', [])
    txt_p = pick.get('txt_platine')
    pe = None
    if txt_p:
        c_ = find_type_by_name(conns, txt_p)
        if c_ is not None:
            pe = ('conn', c_, u"Connexion acier : " + elem_name(c_))
        else:
            f_ = [f for f in foots if txt_p.upper() in symbol_label(f).upper()]
            if f_:
                pe = ('sym', f_[0], symbol_label(f_[0]))
            else:
                bad_types.append(u"« {0} » (platine)".format(txt_p))
    if pe is None:
        allp = [('conn', c_, u"Connexion acier : " + elem_name(c_)) for c_ in conns] + \
               [('sym', f, symbol_label(f)) for f in foots]
        sv = [e for e in allp if e[2] == saved.get('type_platine')]
        if sv:
            pe = sv[0]
        elif allp:
            pe = allp[max(0, pick_preferred([e[2] for e in allp], PLAT_PREF + ["RECTANG"]))]
        else:
            pe = ('none', None, NO_PLAT)
    st['plat_entry'] = pe
    v['type_platine'] = pe[2]
    if pick.get('rfa_pont'):
        st['cr_entry'] = ('file', pick.get('rfa_pont'), LIB_TAG + os.path.basename(pick.get('rfa_pont')))
    else:
        cs_ = [c for c in extra.get('crane_symbols', []) if symbol_label(c) == saved.get('type_pont')]
        st['cr_entry'] = ('sym', cs_[0], symbol_label(cs_[0])) if cs_ else ('none', None, NO_CRANE)
    v['type_pont'] = st['cr_entry'][2]
    st['bard_entry'] = player_env_entry(v.pop('bard_mode', 1), wall_types,
                                        saved.get('type_bardage'), CREATE_BARD,
                                        pick.get('sel_bardage'), None)
    st['roof_entry'] = player_env_entry(v.pop('roof_mode', 1), roof_types,
                                        saved.get('type_couverture'), CREATE_ROOF,
                                        None, pick.get('txt_couverture'))
    for key, ent in (('type_poteau', 'col_entry'), ('type_ferme', 'trs_entry'),
                     ('type_panne', 'pur_entry'), ('type_cv', 'brc_entry'),
                     ('type_potelet', 'pot_entry'), ('type_lisse', 'lis_entry'),
                     ('type_bardage', 'bard_entry'), ('type_couverture', 'roof_entry')):
        v[key] = st[ent][2]
    v['type_toit'] = v['type_couverture']
    # Semelles, gouttières, descentes : choix mémorisé, sinon première famille
    # disponible.
    sel_f = pick.get('sel_semelle')
    try:
        if sel_f is not None and sel_f.Category.Id.IntegerValue != int(DB.BuiltInCategory.OST_StructuralFoundation):
            sel_f = None        # le type choisi n'est pas une fondation
    except Exception:
        sel_f = None
    fe = player_struct_entry(True, extra.get('foot_symbols', []), extra.get('lib_foots', []),
                             saved.get('type_semelle'), FOOT_PREF, sel_f, pick.get('rfa_semelle'))
    st['foot_entry'] = fe
    # Porte sectionnelle : .rfa du Player, type choisi (catégorie Portes),
    # choix de la fenêtre, sinon famille sectionnelle disponible
    sel_d = pick.get('sel_porte')
    try:
        if sel_d is not None and sel_d.Category.Id.IntegerValue != int(DB.BuiltInCategory.OST_Doors):
            sel_d = None
    except Exception:
        sel_d = None
    de = player_struct_entry(v['door_mode'] != 0, extra.get('door_symbols', []), extra.get('lib_doors', []),
                             saved.get('type_porte'), DOOR_PREF, sel_d, pick.get('rfa_porte'))
    if sel_d is None and not pick.get('rfa_porte') and de[0] != 'none' \
            and de[2] != saved.get('type_porte') and not is_sectional(de[2]):
        de = ('none', None, NO_DOOR)    # pas de porte ordinaire choisie d'office
    if saved.get('type_porte') == NO_DOOR and sel_d is None and not pick.get('rfa_porte'):
        de = ('none', None, NO_DOOR)
    st['door_entry'] = de
    # Lanterneau : .rfa, type choisi (catégorie Fenêtres), mémorisé, ou
    # famille de fenêtre de toit reconnue (jamais une fenêtre ordinaire d'office)
    sel_l = pick.get('sel_lant')
    try:
        if sel_l is not None and sel_l.Category.Id.IntegerValue != int(DB.BuiltInCategory.OST_Windows):
            sel_l = None
    except Exception:
        sel_l = None
    le = player_struct_entry(v['avec_lant'], extra.get('skylight_symbols', []), extra.get('lib_skylights', []),
                             saved.get('type_lanterneau'), LANT_PREF, sel_l, pick.get('rfa_lant'))
    if sel_l is None and not pick.get('rfa_lant') and le[0] != 'none' \
            and le[2] != saved.get('type_lanterneau') and not is_skylight(le[2]):
        le = ('none', None, NO_LANT)
    st['lant_entry'] = le
    # Profil de couvertine : .rfa, profil choisi, sinon profil du type de relief
    sel_p = pick.get('sel_couv')
    try:
        if sel_p is not None and sel_p.Category.Id.IntegerValue != int(DB.BuiltInCategory.OST_ProfileFamilies):
            sel_p = None
    except Exception:
        sel_p = None
    if pick.get('rfa_couv'):
        st['prof_entry'] = ('file', pick.get('rfa_couv'), LIB_TAG + os.path.basename(pick.get('rfa_couv')))
    elif sel_p is not None:
        st['prof_entry'] = ('sym', sel_p, symbol_label(sel_p))
    else:
        sp = [p_ for p_ in extra.get('profile_symbols', []) if symbol_label(p_) == saved.get('profil_couvertine')]
        st['prof_entry'] = ('sym', sp[0], symbol_label(sp[0])) if sp else ('none', None, NO_PROF)
    v['profil_couvertine'] = st['prof_entry'][2]
    v['type_lanterneau'] = le[2] if le[0] != 'none' else NO_LANT
    v['type_porte'] = de[2] if de[0] != 'none' else NO_DOOR
    v['type_semelle'] = fe[2] if fe[0] != 'none' else NO_FOOT
    # Gouttière et canalisation : nom saisi dans le Player, sinon choix de la
    # fenêtre, sinon premier type du projet
    chen_list = sorted(extra.get('gutter_types', []),
                       key=lambda t: 0 if any(k in elem_name(t).upper() for k in CHEN_PREF) else 1)
    for key, lst, skey, tkey in (('gutter_type', extra.get('gutter_types', []), 'type_gouttiere', 'txt_gouttiere'),
                                 ('cheneau_type', chen_list, 'type_cheneau', 'txt_cheneau'),
                                 ('sweep_type', extra.get('sweep_types', []), 'type_couvertine', 'txt_couvertine'),
                                 ('fascia_type', extra.get('fascia_types', []), 'type_bandeau', 'txt_bandeau'),
                                 ('pass_floor', sorted(floor_types, key=lambda t: 0 if any(
                                     k in elem_name(t).upper() for k in PASS_PREF) else 1),
                                  'type_plancher_pass', 'txt_plancher_pass'),
                                 ('rail_type', extra.get('railing_types', []), 'type_garde_corps', 'txt_garde_corps'),
                                 ('stair_type', extra.get('stairs_types', []), 'type_escalier', 'txt_escalier'),
                                 ('pipe_type', extra.get('pipe_types', []), 'type_descente', 'txt_descente')):
        chosen = find_type_by_name(lst, pick.get(tkey))
        if chosen is None and pick.get(tkey):
            bad_types.append(u"« {0} » ({1})".format(pick.get(tkey),
                             {'gutter_type': u"gouttière", 'cheneau_type': u"chéneau",
                              'sweep_type': u"relief de mur",
                              'fascia_type': u"bordure de toit", 'pass_floor': u"sol",
                              'rail_type': u"garde-corps", 'stair_type': u"escalier"}.get(key, u"canalisation")))
        if chosen is None:
            chosen = find_type_by_name(lst, saved.get(skey), exact=True)
        if chosen is None and lst:
            chosen = lst[0]
        st[key] = chosen
        v[skey] = elem_name(chosen) if chosen is not None else ({'pipe_type': NO_PIPE, 'sweep_type': NO_COUV, 'fascia_type': NO_BAND,
                                                                'pass_floor': u"(aucun)", 'rail_type': NO_RAIL,
                                                                'stair_type': NO_STAIR}.get(key, NO_GUT))
    v['avec_poteaux'] = st['col_entry'][0] != 'none'
    v['avec_fermes'] = st['trs_entry'][0] != 'none'
    v['avec_pannes'] = st['pur_entry'][0] != 'none'
    v['avec_potelets'] = st['pot_entry'][0] != 'none'
    v['avec_lisses'] = st['lis_entry'][0] != 'none'
    v['avec_cv'] = st['brc_entry'][0] != 'none'
    v['avec_bardage'] = st['bard_entry'][0] != 'none'
    v['avec_toiture'] = st['roof_entry'][0] != 'none'
    v['avec_couverture'] = st['roof_entry'][0] == 'create'
    # Couleurs : saisie du Player, sinon couleur mémorisée par la fenêtre
    bad_cols = []
    for ck, tk, dflt in (('couleur_porte', 'txt_col_porte', DEF_COL_PORTE),
                         ('couleur_bardage', 'txt_col_bardage', DEF_COL_BARD),
                         ('couleur_couverture', 'txt_col_couverture', DEF_COL_ROOF),
                         ('couleur_eaux', 'txt_col_eaux', DEF_COL_EAUX)):
        col = parse_color(pick.get(tk))
        if col is None and pick.get(tk):
            bad_cols.append(u"« {0} »".format(pick.get(tk)))
        v[ck] = col if col is not None else list(saved.get(ck, dflt))
    errs = validate(v)
    if bad_types:
        names_g = u", ".join(elem_name(t) for t in extra.get('gutter_types', [])) or u"aucun"
        names_p = u", ".join(elem_name(t) for t in extra.get('pipe_types', [])) or u"aucun"
        errs.append(u"Type introuvable : {0}. Gouttières du projet : {1}. Canalisations du projet : {2}.".format(
            u", ".join(bad_types), names_g, names_p))
    if bad_cols:
        errs.append(u"Couleur illisible : {0} (exemples : #B0B8C0, 176,184,192, gris, anthracite)".format(
            u", ".join(bad_cols)))
    if errs:
        return {'action': 'error', 'message': u"ERREUR (réglages Dynamo Player) :\n - " + u"\n - ".join(errs)}
    st['values'] = v
    return st


def main():
    levels = collect_levels()
    wall_types = collect_wall_types()
    if not levels:
        return u"ERREUR : aucun niveau dans le projet."
    if not wall_types:
        return u"ERREUR : aucun type de mur de base dans le projet."
    floor_types = collect_floor_types()
    roof_types = collect_roof_types()
    col_symbols = collect_column_symbols()
    frm_symbols = collect_framing_symbols()
    try:
        lib_cols, lib_frms = library_rfa()
        lib_foots = list(getattr(library_rfa, 'foundations', []))
        lib_doors = list(getattr(library_rfa, 'doors', []))
        lib_skys = list(getattr(library_rfa, 'skylights', []))
        lib_profs = list(getattr(library_rfa, 'profiles', []))
    except Exception:
        lib_cols, lib_frms, lib_foots, lib_doors, lib_skys, lib_profs = [], [], [], [], [], []
    extra = {'foot_symbols': collect_foundation_symbols(), 'lib_foots': lib_foots,
             'gutter_types': collect_gutter_types(), 'pipe_types': collect_pipe_types(),
             'door_symbols': collect_door_symbols(), 'lib_doors': lib_doors,
             'skylight_symbols': collect_skylight_symbols(), 'lib_skylights': lib_skys,
             'sweep_types': collect_sweep_types(), 'profile_symbols': collect_profile_symbols(),
             'lib_profiles': lib_profs, 'fascia_types': collect_fascia_types(),
             'railing_types': collect_railing_types(), 'stairs_types': collect_stairs_types(),
             'crane_symbols': collect_crane_symbols(), 'conn_types': collect_connection_types()}

    saved = load_settings()
    existing = len(find_existing_ids())

    # Version Dynamo Player : le graphe fournit les réglages en entrées
    # (IN[0], IN[1], ...) ; sinon, la fenêtre de saisie s'ouvre.
    try:
        player_inputs = list(IN)
    except Exception:
        player_inputs = []
    if player_inputs:
        st = player_state(player_inputs, levels, wall_types, floor_types, roof_types, col_symbols,
                          frm_symbols, lib_cols, lib_frms, saved, extra)
        if st['action'] == 'error':
            return st['message']
    else:
        st = show_dialog(levels, wall_types, floor_types, roof_types, col_symbols, frm_symbols,
                         lib_cols, lib_frms, saved, existing, extra)

    if st['action'] is None:
        return u"Annulé par l'utilisateur. Aucun changement."

    if st['action'] == 'delete':
        TransactionManager.Instance.EnsureInTransaction(doc)
        n = delete_existing()
        TransactionManager.Instance.TransactionTaskDone()
        return u"Hangar supprimé ({0} éléments).".format(n)

    v = st['values']
    i_lvl, i_wt, i_ft = v.pop('idx')
    level = levels[i_lvl]
    wall_type = wall_types[i_wt]
    floor_type = floor_types[i_ft - 1] if i_ft > 0 else None

    TransactionManager.Instance.EnsureInTransaction(doc)
    # Chargement éventuel des familles de structure (hors sous-transaction)
    load_log = []
    col_symbol = resolve_entry(st['col_entry'], COL_PREF)
    truss_symbol = resolve_entry(st['trs_entry'], TRUSS_PREF)
    purlin_symbol = resolve_entry(st['pur_entry'], PURLIN_PREF)
    brace_symbol = resolve_entry(st['brc_entry'], BRACE_PREF)
    post_symbol = resolve_entry(st['pot_entry'], POST_PREF)
    skylight_symbol = None
    lent = st.get('lant_entry')
    if v.get('avec_lant') and lent is not None and lent[0] in ('sym', 'file'):
        skylight_symbol = resolve_entry(lent, LANT_PREF)
        if skylight_symbol is None:
            load_log.append(u"ATTENTION : famille de lanterneau non chargée ({0})".format(lent[2]))
        else:
            v['type_lanterneau'] = symbol_label(skylight_symbol)
    coping_profile = None
    pent = st.get('prof_entry')
    if v.get('avec_acro') and v.get('avec_couv') and pent is not None and pent[0] in ('sym', 'file'):
        coping_profile = resolve_entry(pent, COUV_PREF)
        if coping_profile is None:
            load_log.append(u"ATTENTION : profil de couvertine non chargé ({0})".format(pent[2]))
    web_symbol = None
    if v.get('fermes_auto') and truss_symbol is not None:
        span = v['largeur']
        portal = int(v.get('treillis', 0)) in (3, 5)
        # pré-dimensionnement indicatif : traverse de portique ~ L/40,
        # membrures de ferme ~ L/120, treillis ~ 70 % des membrures
        t_ch = m2ft(span / 40.0 if portal else max(0.10, span / 120.0))
        chord = auto_member_type(truss_symbol, t_ch)
        if chord is not None:
            truss_symbol = chord
        if not portal:
            web_symbol = auto_member_type(truss_symbol, m2ft(max(0.08, span / 120.0 * 0.7)))
            npan = int(round(span / 2.5))
            v['panneaux'] = max(4, npan + (npan % 2))
        if not truss_symbol.IsActive:
            truss_symbol.Activate()
        v['type_ferme'] = symbol_label(truss_symbol)
        load_log.append(u"Fermes automatiques (portée {0:g} m) : {1}{2}{3} — pré-dimensionnement "
                        u"indicatif, à vérifier par le calcul".format(
                            span, symbol_label(truss_symbol),
                            u", treillis " + symbol_label(web_symbol) if web_symbol is not None else u"",
                            u", {0} panneaux".format(v['panneaux']) if not portal else u""))
    haunch_symbol = None
    jent = st.get('jar_entry')
    if v.get('avec_jarrets') and jent is not None and jent[0] in ('sym', 'file'):
        haunch_symbol = resolve_entry(jent, [])
    plate = {}
    pent_ = st.get('plat_entry')
    if v.get('avec_platines') and pent_ is not None:
        if pent_[0] == 'conn':
            plate['conn'] = pent_[1]
        elif pent_[0] in ('sym', 'file'):
            plate['sym'] = resolve_entry(pent_, ["RECTANG"])
    main.apercu = int(v.get('apercu', 2))
    crane = {}
    if v.get('avec_pr'):
        for ck_, ek_, pf_, lab_ in (('rw', 'rw_entry', RW_PREF, u"poutre de roulement"),
                                    ('brk', 'brk_entry', BRK_PREF, u"corbeau"),
                                    ('pg', 'pg_entry', PG_PREF, u"poutre de pont"),
                                    ('ec', 'ec_entry', EC_PREF, u"sommier"),
                                    ('family', 'cr_entry', [], u"pont roulant")):
            ent_ = st.get(ek_)
            if ent_ is not None and ent_[0] in ('sym', 'file'):
                crane[ck_] = resolve_entry(ent_, pf_)
                if crane[ck_] is None:
                    load_log.append(u"ATTENTION : famille de {0} non chargée ({1})".format(lab_, ent_[2]))
    g_type = st.get('gutter_type')
    if int(v.get('evac_mode', 0)) == 1:
        g_type = st.get('cheneau_type') or g_type
    door_symbol = None
    dent = st.get('door_entry')
    if v.get('door_mode', 0) != 0 and dent is not None and dent[0] in ('sym', 'file'):
        door_symbol = resolve_entry(dent, DOOR_PREF)
        if door_symbol is None:
            load_log.append(u"ATTENTION : famille de porte non chargée ({0}) : simple baie".format(dent[2]))
        else:
            v['type_porte'] = symbol_label(door_symbol)
    girt_symbol = resolve_entry(st['lis_entry'], GIRT_PREF)
    foot_symbol, pier_symbol = None, None
    if v.get('avec_fondations'):
        fent = st.get('foot_entry')
        if fent is not None and fent[0] in ('sym', 'file'):
            foot_symbol = resolve_entry(fent, FOOT_PREF)
            if foot_symbol is None:
                load_log.append(u"ATTENTION : famille de semelle non chargée ({0}) : fondations non créées".format(fent[2]))
            else:
                v['type_semelle'] = symbol_label(foot_symbol)
                pent = find_pier_entry(col_symbols, lib_cols)
                if pent is not None:
                    pier_symbol = resolve_entry(pent, ["RECTANG"])
    for entry, sym, key, what in ((st['pur_entry'], purlin_symbol, 'type_panne', u"panne"),
                                  (st['brc_entry'], brace_symbol, 'type_cv', u"contreventement"),
                                  (st['pot_entry'], post_symbol, 'type_potelet', u"potelet"),
                                  (st['lis_entry'], girt_symbol, 'type_lisse', u"lisse")):
        if entry[0] != 'none':
            if sym is None:
                load_log.append(u"ATTENTION : famille de {0} non chargée ({1})".format(what, entry[2]))
            else:
                v[key] = symbol_label(sym)
    if st['col_entry'][0] != 'none':
        if col_symbol is None:
            load_log.append(u"ATTENTION : famille de poteau non chargée ({0})".format(st['col_entry'][2]))
        else:
            v['type_poteau'] = symbol_label(col_symbol)
    if st['trs_entry'][0] != 'none':
        if truss_symbol is None:
            load_log.append(u"ATTENTION : famille de ferme non chargée ({0})".format(st['trs_entry'][2]))
        else:
            v['type_ferme'] = symbol_label(truss_symbol)

    # Sous-transaction : en cas d'erreur, rien n'est laissé à moitié construit
    sub = DB.SubTransaction(doc)
    sub.Start()
    try:
        n_del = delete_existing()
        bard_type, msg_b = resolve_envelope(st['bard_entry'], 'wall', v, wall_types, roof_types)
        roof_type, msg_r = resolve_envelope(st['roof_entry'], 'roof', v, wall_types, roof_types)
        load_log += [m for m in (msg_b, msg_r) if m]
        # Hangar jumelé : une nef après l'autre, côte à côte (files mitoyennes
        # partagées, noues entre les nefs)
        nefs = max(1, int(v.get('nefs', 1)))
        log = list(load_log)
        jobs_all = []
        for k_nef in range(nefs):
            vk = dict(v)
            vk['origine_y'] = v['origine_y'] + k_nef * v['largeur']
            vk['_int_s'] = k_nef > 0
            vk['_int_n'] = k_nef < nefs - 1
            vk['_nef'] = k_nef
            lk = build_hangar(vk, level, wall_type, floor_type, roof_type, col_symbol, truss_symbol,
                              purlin_symbol, brace_symbol, bard_type,
                              post_symbol, girt_symbol, foot_symbol, pier_symbol,
                              g_type, st.get('pipe_type'), door_symbol, skylight_symbol,
                              st.get('sweep_type'), coping_profile, st.get('fascia_type'),
                              st.get('pass_floor'), st.get('rail_type'), st.get('stair_type'),
                              crane, web_symbol, haunch_symbol, plate)
            jobs_all += list(getattr(build_hangar, 'stairs_jobs', []))
            if nefs == 1:
                log += lk
            else:
                log += [u"Nef {0} : {1}".format(k_nef + 1, l_) for l_ in lk]
        build_hangar.stairs_jobs = jobs_all
        sub.Commit()
    except Exception:
        sub.RollBack()
        TransactionManager.Instance.TransactionTaskDone()
        raise
    TransactionManager.Instance.TransactionTaskDone()

    # Escaliers : StairsEditScope exige qu'aucune transaction ne soit ouverte
    jobs = getattr(build_hangar, 'stairs_jobs', [])
    if jobs:
        try:
            TransactionManager.Instance.ForceCloseTransaction()
        except Exception:
            pass
        build_stairs(jobs, log)

    merged = dict(saved)
    merged.update(v)
    save_settings(merged)

    head = u"Hangar {0:g} x {1:g} m - sablière {2:g} m / faîtage {3:g} m - niveau {4}".format(
        v['longueur'], v['largeur'], v['h_sabliere'], v['h_faitage'], v['niveau'])
    if int(v.get('nefs', 1)) > 1:
        head += u" - {0} nefs jumelées ({1:g} m au total)".format(int(v['nefs']), v['largeur'] * int(v['nefs']))
    if n_del:
        head += u" (ancien hangar remplacé : {0} éléments)".format(n_del)
    return u"\n".join([head] + [u" - " + l for l in log])


try:
    main.apercu = 0
    _rapport = main()
    # Aperçu 3D Dynamo : géométrie de ce qui vient d'être créé dans Revit
    try:
        _geo = preview_geometry(getattr(main, 'apercu', 0))
    except Exception:
        _geo = []
    OUT = [_rapport, _geo] if _geo else _rapport
except Exception as e:
    OUT = u"ERREUR : " + str(e) + u"\n" + traceback.format_exc()
