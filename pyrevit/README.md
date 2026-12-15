# Hangar métallique jumelé 2 × 20 m × 75 m — génération pyRevit (Revit 2027)

Script : [`DanCI.extension/DanCI Hangar.tab/Hangar.panel/Hangar 2x20x75.pushbutton/script.py`](DanCI.extension/DanCI%20Hangar.tab/Hangar.panel/Hangar%202x20x75.pushbutton/script.py)

Il construit dans le projet Revit ouvert le modèle complet de l'avant-projet
« Hangar métallique jumelé 2 × 20 m × 75 m ».

## Lancer le script

**Via le serveur MCP pyRevit** : faire exécuter le contenu de `script.py` dans Revit par
l'outil d'exécution de code du serveur. Le script trouve le document actif tout seul
(`__revit__`, ou une variable `doc` / `uidoc` fournie par le serveur).

**En bouton pyRevit** : pyRevit → Settings → Custom Extension Directories → ajouter le dossier
`pyrevit/` de ce dépôt, puis Reload. Un onglet **DanCI Hangar** apparaît avec le bouton
**Hangar 2x20x75**.

**Hors Revit** : `python script.py` vérifie la géométrie et affiche le métré acier.

Le script peut être relancé : il supprime d'abord tout ce qu'il a créé la fois précédente
(éléments dont le commentaire commence par `HANGAR-2x20x75`). Tout tient dans un seul
groupe de transactions, donc **un seul Ctrl+Z** annule tout.

## Ce qui est modélisé

| Élément | Qté | Détail |
|---|---|---|
| Niveaux | 4 | Arase fondations −0,20 · Dallage ±0,00 · Sablière +5,50 · Faîtage +6,70 |
| Files | 16 | 1 à 13 (entraxe 6,25 m) · A, B, C (entraxe 20,00 m, A en haut du plan) |
| Poteaux de rive IPE 450 | 26 | files A et C, 5,50 m |
| Poteaux centraux HEA 260 | 13 | file B, 5,50 m |
| Traverses IPE 400 | 52 | 2 par nef et par portique, pente 12 % |
| Pannes IPE 120 | 432 | 9 lignes par versant × 4 versants × 12 travées |
| Lisses UAP 100 | 126 | à 1,60 / 3,20 / 4,60 m sur les long-pans et les pignons, coupées au droit des portes |
| Potelets HEA 180 | 16 | 8 par pignon, à 3,50 / 7,00 / 13,00 / 16,50 m dans chaque nef, montés jusqu'à la traverse |
| Palées L 70×7 | 12 | croix de Saint-André, travées 1, 7 et 12, files A et C |
| Poutres au vent L 70×7 | 16 | travées 1 et 12, dans chaque versant |
| Semelles isolées BA | 55 | 26 de rive, 13 centrales, 16 de potelets |
| Bardage | 4 murs | long-pans pleins, pignons dont le profil suit les deux versants |
| Couverture | 2 toits | un toit à deux pans par nef, pente 12 %, posé sur les pannes |
| Dallage BA | 1 | 40 × 75 m |
| Portes | 6 | 4 sectionnelles 6,00 × 4,50 (une par nef et par pignon) + 2 piétonnes 1,00 × 2,10 |
| Vues | 6 | 3D, plans fondations / implantation / toiture, nomenclatures ossature et poteaux |

## Métré de contrôle (calculé à partir de la géométrie générée)

| Profilé | Longueur | Masse | Fiche PDF |
|---|---:|---:|---:|
| IPE 400 | 523,7 m | 34 723 kg | 34 723 kg |
| IPE 120 | 2 700,0 m | 28 080 kg | 28 080 kg |
| IPE 450 | 143,0 m | 11 097 kg | 11 097 kg |
| UAP 100 | 640,0 m | 6 720 kg | 7 245 kg (lisses non coupées aux portes) |
| HEA 260 | 71,5 m | 4 876 kg | 4 876 kg |
| HEA 180 | 98,1 m | 3 482 kg | 3 465 kg |
| L 70×7 | 289,6 m | 2 137 kg | 3 522 kg (croix de pignon et goussets non modélisés) |
| **Total + 10 %** | | **100 227 kg (33,4 kg/m²)** | **102 309 kg (34,1 kg/m²)** |

## Familles

Le script cherche d'abord dans le projet un type dont le nom correspond au profilé
(`IPE450`, `IPE 450`, `L70x7`, `CAE 70x7`…). S'il n'en trouve pas, il parcourt
`C:\ProgramData\Autodesk\RVT 2027\Libraries` et charge le type depuis le catalogue de la
famille. En dernier recours, il duplique un type existant en le nommant
`… (GENERIQUE A REMPLACER)` et l'écrit dans le rapport. On peut imposer un fichier de famille
avec `CFG["FAMILY_FILES"]`, par exemple `{"IPE": r"D:\Familles\IPE.rfa"}`.

Il faut aussi avoir chargé dans le projet une famille de **semelle isolée**, un type de
**porte** (une porte sectionnelle ou de garage de préférence), un type de **mur**, un type de
**sol** et un type de **toit**. Le gabarit structure français les fournit déjà.

## À vérifier dans Revit après la première exécution

* **L'orientation des poteaux** : selon la famille, l'âme des IPE 450 et HEA 260 doit se
  trouver dans le plan du portique. Si ce n'est pas le cas, mettre `ROT_FRAME_COL` à 90.
  Même réglage pour `ROT_GABLE_POST` sur les potelets.
* **Le sens d'inclinaison des pannes** (`TILT_PURLINS`) et l'orientation des lisses
  (`RAIL_SECTION_ROT`).
* **Les dimensions des semelles** (1,60 / 2,00 / 1,00 m) : ce sont des hypothèses, la
  fiche n'en donne pas. Elles peuvent être dimensionnées avec le module DanCI Isolated Footing.

## Ce qui n'est pas modélisé

Jarrets de 2,50 m (compris dans les +10 %), platines et assemblages, chéneau central,
gouttières et descentes EP, plaques translucides, linteaux de porte (la lisse à 4,60 m
passe au-dessus des portes de 4,50 m).

> Avant-projet : les vérifications de la fiche sont simplifiées (ELU / ELS, sans vent ni
> instabilités). À faire valider par un bureau d'études (EN 1991 / EN 1993).
