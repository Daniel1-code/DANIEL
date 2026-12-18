# Hangar paramétrique – Revit 2026 / Dynamo Player

Le hangar se pilote de deux façons. **Dans les deux cas, on n'ouvre jamais le graphe Dynamo.**

- **`HangarParametrique.dyn`** ouvre une fenêtre de saisie : des curseurs, un aperçu avec poignées, et le choix des types et des familles.
- **`HangarParametrique_Player.dyn`** n'ouvre pas de fenêtre. Tous les réglages apparaissent directement dans Dynamo Player, sous forme de curseurs et d'interrupteurs.

## Installation

**Revit 2027 (Dynamo 4)** : CPython3 n'existe plus, le moteur Python est PythonNet3. Utiliser `HangarParametrique_2027.dyn` (fenêtre) et `HangarParametrique_Player_2027.dyn` (Player) : mêmes graphes, moteur PythonNet3. Avec un graphe CPython3 ouvert dans Dynamo 4 (« Le moteur Python sélectionné est introuvable »), on peut aussi double-cliquer le nœud Python, choisir PythonNet3 dans la liste du moteur, enregistrer et relancer. Revit 2026 : garder les graphes sans « 2027 » (CPython3, moteur par défaut).

1. Copier `HangarParametrique.dyn` et `HangarParametrique_Player.dyn` dans un dossier (par exemple `Documents\Dynamo\Player`).
2. Dans Revit 2026 : **Gérer → Dynamo Player** → icône dossier → choisir ce dossier.

## Utilisation

La fenêtre s'ouvre en grand (selon l'écran, jusqu'à 1700 × 1050) ; elle se redimensionne et s'agrandit en plein écran : la colonne des réglages, les listes de familles et l'aperçu interactif suivent sa taille.

1. Ouvrir une vue en plan (le plan de référence de la toiture y est créé).
2. Dans Dynamo Player, cliquer sur ▶ **Hangar paramétrique**.
3. La fenêtre s'ouvre en thème sombre avec les dernières valeurs utilisées.
   - **Colonne de gauche, « Configuration structurelle »** (défilante) : chaque valeur numérique se règle avec un curseur. Tu fais glisser la pastille, ou tu cliques sur la valeur affichée à droite pour la taper au clavier.
   - **Colonne de droite** : les types Revit, la structure, puis l'aperçu interactif avec ses poignées.
   - **Liste des réglages** :

| Groupe | Paramètres |
|---|---|
| Dimensions | longueur, portée transversale, hauteur des poteaux, relèvement du faîtage (hauteur du faîtage au-dessus des poteaux) ou pente de toiture en degrés (les deux curseurs sont liés), entraxe des portiques, débord de toiture |
| Portes | emplacement (aucune / pignon Ouest / pignon Est / les deux), largeur, hauteur, famille de porte sectionnelle, aspect du tablier (lisse, ondulé, nervuré, rainuré), couleur |
| Position | origine X / Y (coin Sud-Ouest) |
| Types Revit | niveau, maçonnerie (murs ou soubassement), dalle |
| Enveloppe | hauteur du soubassement ; bardage et couverture : type existant, ou type bac acier créé selon l'épaisseur et la couleur saisies |
| Structure | familles des poteaux, des barres de ferme, des pannes, des contreventements, des potelets de pignon et des lisses de bardage ; entraxe des potelets et des lisses ; type de treillis (Pratt, Howe, Warren) ; nombre de panneaux par ferme ; entraxe des pannes ; sens d'ouverture des pannes UPN ; travées contreventées ; poutre au vent et palées de stabilité |

### Poteaux et fermes

Les listes « Poteaux » et « Fermes (barres) » proposent :
- les types déjà chargés dans le projet ;
- les familles trouvées dans la bibliothèque Revit, repérées par `[bibliothèque]` et chargées automatiquement à la génération ;
- n'importe quel fichier `.rfa`, avec le bouton **Parcourir…**.

Pour une famille avec catalogue de types, un profil courant est choisi (HEA300 pour les poteaux, IPE160 pour les fermes, s'ils existent). Vous pouvez changer le type ensuite dans Revit.
Chaque portique reçoit deux poteaux et une ferme triangulaire : un entrait à la sablière, deux arbalétriers sous la toiture, ainsi que les montants et les diagonales du treillis choisi.
Les poteaux et les fermes apparaissent dans l'aperçu.

### Bardage et couverture

- **Bardage** : avec l'option « (créer : bardage bac acier) », le script crée le type de mur « Bardage bac acier XX mm (hangar) ». Ce type a une seule couche, de l'épaisseur saisie, avec le matériau « Hangar - bardage acier » dans la couleur choisie. Vous pouvez aussi utiliser un type de mur existant.
- **Soubassement** : sous le bardage, un soubassement en maçonnerie est créé avec le type « Maçonnerie », sur la hauteur saisie (0 = aucun soubassement).
- **Pose** : le soubassement et le bardage sont posés à l'extérieur des poteaux, leur face intérieure contre la semelle des poteaux. Le bardage monte jusqu'à la couverture, et les portes traversent le soubassement comme le bardage.
- **Couverture** : avec l'option « (créer : couverture bac acier) », le script crée de la même façon le type de toit « Couverture bac acier XX mm (hangar) ». Le débord se mesure depuis le nu extérieur du bardage.
- **Mise à jour** : si vous changez l'épaisseur ou la couleur et relancez le script, le type et le matériau existants sont mis à jour.
- **Sans bardage** : on retrouve le comportement d'origine, avec des murs dans l'axe sur toute la hauteur.

### Hangar jumelé (plusieurs nefs)

Curseur **Nombre de nefs** (Géométrie, et dans le Player) : 1 à 6 nefs
identiques côte à côte, de la largeur choisie, comme une coupe en « M » :
- les **files mitoyennes** n'ont qu'une rangée de poteaux (et de fondations),
  partagée par les deux nefs ;
- pas de paroi, de lisses, de palée de long-pan, d'acrotère, d'auvent ni de
  passerelle sur une file mitoyenne ; les pignons s'arrêtent sur la file ;
- chaque nef a sa couverture ; elles se rejoignent en **noue** sur la file
  mitoyenne, où se pose le **chéneau central** (voir ci-dessous) ;
- fermes, pannes, contreventements de toiture, potelets et lisses de pignon,
  portes, lanterneaux, liernes… sont créés dans chaque nef ;
- le compte rendu est donné nef par nef ;
- l'**aperçu de la fenêtre** dessine toutes les nefs côte à côte (coupe en « M »), avec
  le total de largeur.

### Chéneau central (hangar jumelé)

Section « Chéneau central » (et entrées *Chéneau* du Player) : dans chaque
noue, un **chéneau en U** fait avec un **profil Revit de la bibliothèque**
(UPN, UPE, PFC, U ou C ; liste *Profil du chéneau*, ou un .rfa dans le
Player). Le script :
- crée un type « Chéneau 406x156 ép. 3 mm » de cette famille, aux cotes du
  chéneau : la hauteur d'âme du profil devient la largeur du chéneau, les
  ailes sa profondeur, l'âme et les ailes l'épaisseur de tôle (le type
  d'origine n'est pas modifié). Si la famille a des cotes figées, le type
  existant le plus proche, de largeur suffisante, est pris ;
- le **couche ouverture en haut** et le vérifie sur la géométrie réelle ;
- le **cale sur la noue** d'après sa géométrie réelle : axe sur la file
  mitoyenne, bords 10 mm sous les tôles des deux versants au point haut ;
- **arrête les tôles** des deux versants 80 mm à l'intérieur du chéneau
  (recouvrement), et **écarte les pannes de noue** pour qu'elles restent
  hors du chéneau (30 mm de jeu) ;
- donne une **pente d'écoulement** (mm/m) vers les deux pignons (point haut au
  milieu, deux tronçons) ou vers un seul pignon.

Réglages : largeur intérieure (0 = auto : 0,30 m jusqu'à 12 m de portée,
0,40 m jusqu'à 20 m, 0,50 m au-delà), profondeur (0 = auto, environ la
moitié de la largeur, entre 0,12 et 0,25 m), épaisseur de tôle, pente et sens
d'écoulement. Le compte rendu donne le profil, les cotes, le dénivelé, et
signale si le fond descend sous le dessus des traverses au point bas (prévoir
des chaises ou réduire la profondeur ou la pente). L'aperçu de la fenêtre
dessine le U dans la noue. Le chéneau n'est pas créé sur une ferme en arc ni
sur une toiture plate.

### Âme pleine à inertie variable

Dans la liste du treillis : **Âme pleine à inertie variable** (portique). Chaque
traverse est découpée en *tronçons* (6 par défaut) dont la **hauteur décroît
linéairement** du poteau (*hauteur au poteau*, auto = portée / 30) au faîtage
(*hauteur au faîtage*, auto = portée / 60). Les dessus des tronçons restent
alignés : les pannes sont posées directement dessus. Pour chaque hauteur, le
script duplique un type « Hangar PRS h=… » de la famille de profil choisie et
règle sa hauteur (paramètre h / d / Hauteur…) : avec une famille de **PRS
(poutre reconstituée soudée)** paramétrique, les hauteurs sont exactes ; sinon
il prend le type existant le plus proche (le journal le signale).

### Ferme en arc (ferme cintrée)

Dans la liste du treillis : **Arc (ferme cintrée)**. La membrure supérieure suit
un arc de cercle passant par les appuis (hauteur sablière) et la clé (hauteur
de faîtage) : la **flèche** est donc le *relèvement du faîtage* (au moins
1/20 de la portée). Chaque ferme est une **ferme bowstring** en profils Revit :
membrure cintrée en segments entre les nœuds (nombre de panneaux), tirant
droit, montants et diagonales.

Tout suit l'arc :
- **pannes** réparties le long de l'arc (entraxe mesuré sur l'arc), chacune
  tournée perpendiculairement à l'arc ;
- **couverture cintrée** : toit Revit par extrusion dont le profil est un arc
  concentrique, décalé de la hauteur des pannes ;
- pignons attachés à la couverture cintrée, **potelets** et **lisses de
  pignon** limités par l'arc ; lanterneaux à la bonne hauteur.

### Voir la structure dans Dynamo (aperçu 3D)

Le nœud renvoie maintenant **le compte rendu et la géométrie** de ce qui vient
d'être créé dans Revit : l'aperçu 3D de Dynamo (Ctrl + B pour basculer
graphe / aperçu) montre la structure comme dans Revit. Réglage *Aperçu 3D
Dynamo* : aucun, axes de la structure (rapide), volumes de la structure
(par défaut), volumes de tout le hangar (plus lent), et **tout le hangar +
forme réelle des ondes des tôles** (voir ci-dessous). Ce n'est qu'un aperçu
Dynamo : le modèle, lui, est dans Revit.

### Ondulations du bardage et de la couverture

Section « Enveloppe » : *Profil du bardage* et *Profil de la couverture* —
lisse, ondulé (ondes 76 mm), nervuré (pas 250 mm), trapézoïdal (pas 333 mm),
petites ondes (18 mm) — et le *sens des ondes* de la couverture (dans la pente
ou parallèles à l'égout ; à inverser si le rendu est tourné). Les ondes sont
un **motif de surface Revit** (lignes au pas de l'onde, verticales sur le
bardage) sur le matériau, visibles en vue ombrée / réaliste. Avec un type du
projet, une copie « … - ondes N mm » du type est créée, avec une copie de son
matériau extérieur portant le motif : le type d'origine n'est pas modifié.
Le motif Revit dessine **les arêtes du profil** : pour les nervures et le
trapézoïdal, 4 traits par pas (pieds et têtes des flancs), ce qui fait
apparaître chaque nervure comme une bande ; pour les ondes, les bords des
crêtes.

**Voir la forme réelle des ondes** : régler *Aperçu 3D Dynamo* sur « Tout le
hangar + forme réelle des ondes des tôles » (Player : *Aperçu 3D* = 4). Le
script pose alors, dans l'aperçu 3D de Dynamo, une **peau en relief** sur la
face extérieure de chaque bardage et de chaque couverture : onde
sinusoïdale (76 mm, profondeur 18 mm ; petites ondes 18 mm, profondeur
5 mm), nervures (pas 250 mm, profondeur 25 mm) ou trapèzes (pas 333 mm,
profondeur 40 mm, crête 90 mm). Elle suit le contour réel des parois
(pointe des pignons, ouvertures), les nervures sont verticales en bardage et
suivent le sens choisi en couverture ; sur une couverture cintrée, elles
suivent l'arc. Le curseur *Relief des ondes* (x1 à x5) exagère la profondeur
pour la voir de loin. Dans Revit, les murs et toits système sont plats : le
relief n'y est pas modélisé (pas de géométrie générée), seul le motif en donne
l'aspect.

### Fermes automatiques et portiques

- **Types et panneaux auto selon la portée** (case à côté du treillis) : dans
  la famille de profil choisie, le type est choisi par la portée —
  membrures ≈ portée / 120, treillis ≈ 70 % des membrures, nombre de
  panneaux ≈ portée / 2,5 m (pair) ; en portique, traverses ≈ portée / 40.
  C'est un **pré-dimensionnement indicatif**, à valider par un calcul.
- **Portique (traverses)** dans la liste du treillis : chaque portique n'a
  que deux traverses (poutres) sur les poteaux, sans entrait ni treillis, et
  les **pannes sont posées directement sur les traverses** (calées sur leur
  hauteur de section réelle).

### Passerelles

Section « Passerelles » — uniquement des éléments Revit :
- un **niveau** « HANGAR - Passerelle +x,xx » à la hauteur du plancher ;
- le **plancher** : un **sol Revit** (type choisi, CAILLEBOTIS / MÉTAL… proposés
  en premier) le long du long-pan sud, nord ou des deux, contre les poteaux ;
- l'**ossature** : poutres transversales à chaque portique + longrine de rive
  (profil des pannes, sinon des fermes) et poteaux (profil des potelets, sinon
  des poteaux) ;
- les **garde-corps** : type de garde-corps Revit sur le bord libre et les
  extrémités.

Pas d'escalier : l'accès est à dessiner à la main. Le niveau de passerelle
est supprimé et recréé à chaque génération.

### Auvents et bandeaux de rive

**Auvents** — section « Auvents et bandeaux de rive ». Chaque auvent est un
**toit Revit** (toit par extrusion, du même type que la couverture), mono-pente,
fixé contre la façade, porté par des **consoles** (poutres Revit au profil des
fermes, sinon des pannes) : une par poteau sur un long-pan, environ tous les
3 m sur un pignon. Emplacements : long-pan sud, nord, les deux, ou pignons
(au-dessus des portes : longueur = largeur de porte + 2 x 0,60 m).
Réglages : hauteur sous auvent côté mur, avancée, pente, longueur (0 = toute
la façade, centrée).

**Bandeaux de rive** — **bordures de toit Revit** (Toit → Bordure de toit)
posées sur les rives des pignons (les deux versants), et en option sur les
égouts. Le type choisi est dupliqué en « Hangar - bandeau de rive » (couleur du
bardage). S'il n'existe aucun type de bordure de toit dans le projet, le
journal l'indique. Pas de bandeau sur les égouts derrière des acrotères, ni sur
les rives quand les acrotères font le tour.

### Acrotères et couvertines

**Acrotères** — section « Acrotères et couvertines ». La paroi de tête (bardage,
ou mur sans bardage) est un **mur Revit** prolongé au-dessus de la couverture :
- *Sur les long-pans* : les deux long-pans montent à hauteur sablière + épaisseur
  de couverture + hauteur d'acrotère ; les pignons restent découpés à la pente.
- *Sur les 4 côtés (toiture masquée)* : les quatre parois montent au-dessus du
  faîtage, la toiture est cachée (aspect « caisson »).

La couverture s'arrête alors **à l'intérieur** des acrotères, avec le
*retrait de la couverture* réglé (espace libre derrière l'acrotère).

**Couvertines** — posées en tête des acrotères avec un **relief de mur Revit**
(Architecture → Mur → Relief). Le type choisi est dupliqué en « Hangar -
couvertine » (matériau à la couleur du bardage). Le profil est celui du
type, ou une **famille de profil** choisie (chargée, bibliothèque Revit dossier
Profils, ou « Parcourir… ») : les noms contenant COUVERTINE, COPING, CHAPERON…
sont proposés en premier. S'il n'existe aucun type de relief de mur dans le
projet, le journal l'indique (en créer un via Mur → Relief ou Transférer les
normes du projet).

### Lanterneaux (toiture)

**Lanterneaux** — section « Lanterneaux (toiture) » : une **famille Revit de
fenêtre de toit / lanterneau** (catégorie Fenêtres, hébergée par un toit) est
posée dans la couverture. Familles proposées : celles chargées dont le nom
évoque un lanterneau (lanterneau, skylight, dôme, exutoire, velux, toit…), les
familles de la bibliothèque Revit (dossier Fenêtres) et « Parcourir… ».
Une fenêtre ordinaire n'est jamais prise d'office. Réglages : largeur (le long
de l'égout), longueur dans la pente, rangées par versant, une travée sur N.
Le type est dupliqué en « Hangar lanterneau LxH » avec ces dimensions.
Les lanterneaux sont centrés dans les travées, entre deux fermes ; vérifiez
qu'ils ne coupent pas une panne (ajustez l'entraxe des pannes ou la longueur).

### Portes sectionnelles

- **Famille** : une vraie famille de porte Revit, hébergée dans le mur du pignon, au centre.
  - **Choix** : liste « Famille de porte sectionnelle ». Elle propose les portes chargées (sectionnelles, basculantes, enroulables, industrielles en tête), celles de la bibliothèque Revit (dossier Portes), ou un fichier choisi avec « Parcourir… ».
  - **Type par taille** : un type `Hangar 6000x5000 ondulée` est dupliqué, à la largeur et à la hauteur des curseurs (`Largeur/Width`, `Hauteur/Height`).
  - **Ouverture** : la porte est retournée si besoin pour s'ouvrir vers l'extérieur. Le soubassement est découpé sous la porte.
- **Aspect du tablier** : un matériau coloré avec un motif de lignes horizontales est affecté aux paramètres de matériau du type de porte (ceux du panneau ou du tablier en priorité).
  - Lisse : aucun motif.
  - Ondulée : lignes tous les 76 mm.
  - Nervurée : lignes tous les 150 mm.
  - Rainurée par panneau : lignes tous les 500 mm.
  - Les lignes sont un motif de surface : elles se voient en vue ombrée, sans changer la géométrie de la famille.
- **Sans famille de porte sectionnelle** : une simple baie est découpée, comme avant. Une porte ordinaire, par exemple une porte simple battante, n'est jamais choisie d'office.


**Gabarit de passage (camions, porte-conteneurs).** Liste *Gabarit de passage* (Portes) et entrée `porte_gabarit` du Player :

| Gabarit | Largeur libre | Hauteur libre |
|---|---|---|
| Voiture / utilitaire | 3,0 m | 3,0 m |
| Camion porteur | 4,0 m | 4,5 m |
| Semi-remorque porte-conteneur 40' | 4,5 m | 5,0 m |
| Conteneur High Cube / convoi | 5,0 m | 5,5 m |

Le gabarit choisi porte la largeur et la hauteur de porte au minimum requis (on peut les agrandir), et active les portes si elles étaient à « Aucune ». Pour une remorque qui **traverse** le hangar, choisir *Les deux pignons*.

**Hauteur maxi de porte** : avec des fermes treillis ou en arc, la porte reste sous l'entrait (sablière - 0,10 m). Avec un **portique** (traverses ou âme pleine), la porte peut monter dans le pignon jusque sous les traverses, au droit de ses bords (- 0,60 m) : c'est la solution pour faire entrer une semi-remorque sans monter toute la sablière. La ligne d'information de la fenêtre indique le plus grand véhicule qui passe et la hauteur maxi ; le compte rendu aussi. Un gabarit non respecté bloque la génération avec un message clair.

**Ouverture de la porte** (curseur *Ouverture de la porte*, entrée `porte_ouv` dans le Player, 0 % fermée → 100 % ouverte) : le script cherche dans la famille de porte un paramètre d'occurrence qui pilote l'ouverture (« Ouverture », « Opening », « Angle d'ouverture », « Hauteur d'ouverture », « Ouvert »…) et le règle : angle de 0 à 90°, hauteur ouverte = hauteur de porte × %, pourcentage, ou oui/non à partir de 50 %. Si la famille n'a pas ce paramètre, le compte rendu le signale (la largeur et la hauteur de la baie se règlent avec leurs curseurs et la poignée de l'aperçu).
### Fondations

- **Semelles isolées** : de vraies familles de fondation isolée (catégorie Fondations, posées sur un niveau).
  - **Choix de la famille** : liste « Famille de semelle isolée » de la fenêtre. Elle propose les familles chargées, celles de la bibliothèque Revit, ou un fichier choisi avec « Parcourir… ».
  - **Type par taille** : un type `Hangar 1500x1500x500` est dupliqué pour chaque taille. Sa largeur, sa longueur et son épaisseur sont renseignées : `Width/Largeur/b`, `Length/Longueur/a`, `Foundation Thickness/Épaisseur de la fondation/h`.
  - **Position** : le dessus de la semelle est à la profondeur d'arase sous le niveau.
- **Fûts** : un poteau béton (famille de poteau porteur dont le nom contient « béton » ou « concrete », chargée ou en bibliothèque) va de l'arase jusqu'au niveau. Il reçoit un type `Hangar fût 500x500`.
- **Uniquement des familles Revit** : aucune forme 3D n'est générée.
  - Sans famille de semelle isolée, les fondations ne sont pas créées.
  - Sans famille de poteau béton, les fûts ne sont pas créés.
  - Le compte rendu le signale.
- **Condition** : il faut des poteaux ou des potelets.


**Fût (l'élément entre la semelle et le poteau acier).** Dans le graphe Dynamo, il n'y a pas de nœud à part : tout le hangar est créé par le seul nœud Python « Hangar paramétrique ». Dans le script, c'est la partie *Fondations : semelles isolées + fûts*. Dans Revit, c'est un **poteau béton** (famille de poteau rectangulaire en béton, type « Hangar fût 400x400 » par exemple), catégorie Poteaux porteurs.
- Il part du dessus de la semelle (arase, à *profondeur d'arase* sous le niveau).
- **Surélévation des fûts** (curseur dans Fondations, entrée `fut_h` dans le Player, 0 à 1,50 m) : le fût dépasse du sol de cette hauteur (massif / plot béton) et le **pied des poteaux et potelets acier est relevé d'autant**. Le haut des poteaux reste à la hauteur sablière.
- À 0, le fût s'arrête au niveau du sol, comme avant.
### Potelets de pignon et lisses de bardage

- **Potelets** : des poteaux intermédiaires sur chaque pignon, régulièrement espacés (l'entraxe se règle avec un curseur). Ils montent du sol jusque sous la membrure supérieure de la ferme de pignon.
  - Les potelets qui tomberaient dans une porte sont remplacés par deux potelets d'encadrement, de chaque côté de la baie.
  - Par défaut, le profil proposé est un HEA200, choisi parmi les familles de poteaux.
- **Lisses** : des barres horizontales fixées sur la face extérieure des poteaux, qui portent le bardage. L'âme est perpendiculaire à la paroi, pour reprendre le vent.
  - Elles partent du dessus du soubassement (+15 cm), ou de 30 cm au-dessus du sol, et montent jusqu'à 15 cm sous la sablière.
  - Sur les pignons, elles continuent sous les rampants et s'interrompent au droit des portes.
  - Un chevêtre est posé au-dessus de chaque porte.
  - Par défaut, le profil proposé est un UPN120.
- **Bardage** : quand il y a des lisses, il est repoussé vers l'extérieur de la hauteur de leur section.

### Pannes

Les pannes sont des files continues sur toute la longueur du hangar, débord de toiture compris. Il y a une panne sablière de chaque côté, une panne faîtière, et des pannes intermédiaires à intervalles réguliers : leur écart, mesuré le long de la pente, ne dépasse jamais l'entraxe saisi.
Elles **reposent sur les traverses / arbalétriers** : chaque panne est calée (justification centrée) à la demi-hauteur de la traverse + la demi-hauteur de la panne, perpendiculairement au versant. Elle ne flotte donc plus au-dessus de la traverse. La toiture est posée sur les pannes : elle est relevée de la hauteur du profil (lue dans le type, 150 mm par défaut), et les pignons suivent.
- **Pannes UPN inclinées** : l'âme est perpendiculaire au versant, les semelles sont posées à plat sur la traverse, donc les pannes suivent la pente de la ferme.
- **Sens d'ouverture opposé d'un versant à l'autre** : les U du versant gauche regardent à gauche, ceux du versant droit à droite (ouverture vers l'égout, par défaut). La liste *Pannes UPN : sens d'ouverture* (Ossature) permet aussi « vers le faîtage ». Le miroir est garanti par le sens de tracé : les pannes d'un versant sont tracées d'ouest en est, celles de l'autre d'est en ouest, ce qui retourne le U dans Revit. Si les deux côtés sont inversés avec ta famille, choisis l'autre option.
- **Noue d'un hangar jumelé** : la panne basse de chaque nef est remontée le long de son versant pour que les deux pannes de noue soient côte à côte au-dessus du poteau mitoyen, sans se croiser (échantignolles comprises).
- **Faîtage** : deux pannes faîtières jumelles sont posées de part et d'autre du faîtage, bord à bord. Chacune est inclinée comme son versant, en miroir l'une de l'autre.
- Dans l'aperçu de la fenêtre, chaque panne est dessinée en petit U vert, incliné et tourné dans le bon sens.

### Échantignolles

Une **échantignolle** (cornière Revit) est posée sous chaque panne, à chaque portique :
- sur la traverse, **côté égout de la panne** (elle la retient dans la pente), contre l'âme ;
- inclinée comme le versant ;
- longueur = largeur de la semelle de traverse + 2 × 20 mm, ou la valeur du curseur *Longueur d'échantignolle*.

Réglages (section Ossature) : case *Échantignolles sous les pannes*, *Profil des échantignolles* (L100x100x10, L90, L80… proposés en premier, « Parcourir… » pour un `.rfa`), longueur. Dans le Player : *Échantignolles* (oui/non), *type chargé*, *charger une famille (.rfa)*, *longueur (mm, 0 = auto)*.

### Liernes

Les **liernes** sont des tirants entre les pannes, dans le plan de la toiture, perpendiculaires aux pannes. Elles tiennent les pannes contre le déversement et réduisent leur flexion dans la pente.
- **Files par travée** (liste *Liernes entre pannes*, section Ossature) : aucune, 1 file à mi-travée, 2 files au tiers, 3 files au quart. Réglage par défaut : 1 file.
- **Tracé** : dans chaque travée, une barre relie chaque panne à la suivante, de la sablière jusqu'au faîtage, et les deux faîtières jumelles entre elles. Chaque barre va d'axe de panne à axe de panne.
- **Profil** : une famille Revit d'ossature, choisie dans la liste *Profil des liernes*. Les ronds (RD12, RD16…), puis les tubes et les petites cornières, sont proposés en premier. Le bouton « Parcourir… » charge un `.rfa`.
- Dans le Player : *Liernes : files par travée* (0 à 3), *type chargé* et *charger une famille (.rfa)*.

### Pente de toiture

La pente se règle directement : curseur **Pente de toiture** (°) dans Géométrie, lié au *relèvement du faîtage* (relèvement = demi-portée × tan(pente)). Bouger l'un met l'autre à jour, comme la poignée du faîtage. Dans le Player, l'entrée *Pente de toiture* (0 = utiliser le relèvement) impose la pente quand elle est supérieure à 0.

### Contreventements

- **Poutre au vent** (toiture, au niveau des arbalétriers), forme au choix :
  - *Grande croix par versant* : une croix de Saint-André de l'égout au faîtage ;
  - *Croix par panneau* : le versant est découpé en panneaux à peu près carrés (largeur de travée), une croix dans chacun ;
  - *Treillis Warren* : diagonales en zigzag, une par panneau ;
  - *Treillis Pratt (en N)* : diagonales toutes dans le même sens, une par panneau ;
  - *Diagonale simple par versant* : un seul tirant.
- **Palées de stabilité** (long-pans, du pied des poteaux — ou du dessus du fût surélevé — à la sablière), forme au choix :
  - *Croix de Saint-André (X)* ;
  - *Diagonale simple* : un tirant, alterné d'une travée à l'autre ;
  - *En K* : deux barres qui se rejoignent à mi-hauteur du poteau opposé ;
  - *En V inversé (Λ)* : des pieds de poteaux au milieu de la sablière, **laisse un passage libre** au centre de la travée ;
  - *En V* : de la sablière au milieu du pied ;
  - *Double croix (2 étages)* : deux croix superposées avec une entretoise à mi-hauteur.
- Les formes se choisissent dans la section Ossature (listes *Contreventement de toiture* et *Palées de stabilité*) ; dans le Player : `cv_forme_toit` (0 à 4) et `cv_forme_palee` (0 à 5).
- **Travées contreventées** : les deux travées d'extrémité, les extrémités plus la travée centrale, ou toutes les travées.

Dans l'aperçu, les contreventements sont représentés en violet sur le plan (forme de la poutre au vent comprise).

L'aperçu (coupe sur le pignon et plan) ainsi que la surface, le volume et la pente se mettent à jour pendant la saisie.

### Poignées de l'aperçu

Les carrés bleus de l'aperçu se déplacent à la souris. La valeur s'affiche en orange pendant le déplacement, et les cases de saisie suivent (pas de 5 cm).

| Vue | Poignée | Paramètre |
|---|---|---|
| Coupe | sommet du toit | hauteur au faîtage |
| Coupe | haut du mur droit | hauteur sablière |
| Coupe | pied du mur droit | largeur (portée) |
| Coupe | extrémité du toit | débord de toiture |
| Coupe | coin haut droit de la porte | largeur et hauteur de porte |
| Plan | milieu du côté Est | longueur |
| Plan | milieu du côté Sud | largeur |
| Plan | premier portique (côté Nord) | entraxe des portiques |

Les poignées respectent les limites : le faîtage ne descend pas sous la sablière, et la porte reste plus étroite que le pignon et sous la sablière.
Les valeurs incohérentes bloquent le bouton (par exemple un faîtage plus bas que la sablière, ou une porte plus large que le pignon).

4. **Générer / Mettre à jour** : l'ancien hangar est supprimé puis reconstruit avec les nouvelles cotes.
   **Supprimer le hangar** : retire le hangar du modèle. **Annuler** : ne change rien.

Pour modifier le hangar, il suffit de relancer le script depuis Dynamo Player.

## Version Dynamo Player (sans fenêtre)

1. Dans Dynamo Player, cliquer sur **Hangar paramétrique (Player)**. Les entrées sont numérotées dans l'ordre.
2. **Types Revit** : choisir le niveau, le type de maçonnerie et le type de dalle dans les listes déroulantes. Elles listent les éléments du projet.
3. **Familles** : pour les poteaux, les fermes, les pannes, les contreventements, les potelets, les lisses et les semelles, il y a deux entrées.
   - **« … : type chargé »** : une liste déroulante des types déjà chargés dans le projet.
   - **« … : charger une famille (.rfa) »** : un bouton « Parcourir » pour choisir un fichier `.rfa`, par exemple dans `C:\ProgramData\Autodesk\RVT 2026\Libraries\…`. La famille est chargée dans le projet, et le profil préféré est retenu (HEA300, IPE160, etc.).
   - **Priorité** : c'est le **dernier réglage modifié** qui l'emporte. Un `.rfa` nouvellement choisi est chargé et utilisé ; si l'on change ensuite le type dans la liste déroulante, c'est ce type qui est utilisé, même si le champ `.rfa` est encore rempli.
   - **Pour les semelles**, seul un type de la catégorie Fondations est retenu dans la liste. Sinon, c'est la famille mémorisée, ou la première famille de fondation disponible.
4. **Bardage et couverture** : chacun se règle avec un curseur à trois positions.
   - **0** : aucun ;
   - **1** : type bac acier créé par le script, à l'épaisseur du curseur ;
   - **2** : type existant du projet. Pour le bardage, choisir le type de mur dans la liste déroulante. Pour la couverture, saisir le nom du type de toit, ou une partie du nom (par exemple « acier »). Sans saisie, c'est le type mémorisé par la fenêtre, sinon le premier type du projet.
5. **Portes** : entrées « type de porte chargé » (liste déroulante) et « charger une famille de porte sectionnelle (.rfa) », puis l'aspect du tablier (0 lisse, 1 ondulée, 2 nervurée, 3 rainurée) et sa couleur.
   - **Attention** : la liste déroulante contient tous les types de famille du projet. Seul un type de la catégorie Portes est retenu ; sinon, c'est le choix de la fenêtre, ou une famille sectionnelle disponible.
6. **Couleurs** : le bardage et la couverture ont chacun un champ couleur. Il accepte `#B0B8C0`, `176,184,192` ou un nom : blanc, noir, gris, gris clair, gris foncé, anthracite, argent, zinc, rouge, bordeaux, tuile, brique, orange, jaune, beige, sable, marron, brun, vert, vert foncé, bleu, bleu foncé, bleu ciel. Laissé vide, il reprend la couleur choisie dans la fenêtre.
7. Régler les curseurs : portée, longueur, hauteur des poteaux, relèvement du faîtage ou pente (°), entraxes, sens d'ouverture des UPN (0 vers l'égout, 1 vers le faîtage), échantignolles, portes, épaisseurs, fondations, origine…
8. Activer ou désactiver chaque élément avec les interrupteurs.
9. Les choix à plusieurs options se règlent avec un curseur numéroté :
   - treillis : 0 Pratt, 1 Howe, 2 Warren ;
   - travées contreventées : 0 extrémités, 1 extrémités + centre, 2 toutes ;
   - portes : 0 aucune, 1 ouest, 2 est, 3 les deux.
10. Cliquer sur ▶. Le compte rendu s'affiche en sortie.
11. Pour supprimer le hangar, activer la dernière entrée, « Supprimer le hangar », puis lancer.

Les **types système** (couvertine, bordure de toit, sol et garde-corps de passerelle) se choisissent en tapant leur nom, ou une partie du nom. Laissé vide, le champ reprend le choix de la fenêtre, sinon le premier type du projet. Un nom introuvable bloque le lancement.

Une famille chargée depuis le Player apparaît ensuite dans la liste « type chargé » aux lancements suivants.

Player — passerelles : *Passerelles* (oui/non), *0 sud, 1 nord, 2 les deux*,
hauteur, largeur, longueur, noms des types de sol et de garde-corps.

Player — auvents : *Auvents* (oui/non), *0 sud, 1 nord, 2 les deux, 3 pignons*,
hauteur, avancée, pente, longueur ; *Bandeaux de rive* (oui/non), *0 rives,
1 rives et égouts*, nom du type de bordure de toit.

Player — acrotères : *Acrotères* (oui/non), *0 long-pans / 1 les 4 côtés*,
hauteur, retrait de la couverture ; *Couvertines* (oui/non), nom du type de
relief de mur, *profil chargé* (choisir un type de la catégorie Profils) ou
*charger un profil (.rfa)*.

Player — lanterneaux : *Lanterneaux* (oui/non), liste
*type chargé* (choisir un type de la catégorie Fenêtres), *charger une famille
(.rfa)* et les curseurs de dimensions / rangées / travées.

### Si « rien ne se passe » dans le Player

- **Amorce** : le nœud Python des deux graphes contient une courte amorce qui exécute le script (`hangar_parametrique.py`, embarqué dans `_SRC`). Elle écrit `demarrage.txt` dès le début (avec le nombre d'entrées reçues) et transforme **toute** erreur, même de compilation ou d'import, en texte dans la sortie et dans `dernier_lancement.txt` (dossier `%APPDATA%\HangarParametrique`). Un nœud orange sans compte rendu ne doit donc plus arriver ; si `demarrage.txt` n'est pas créé, c'est Dynamo qui n'a pas transmis les entrées au nœud.
- **Diagnostic** : ouvrir `HangarParametrique_Diagnostic.dyn` dans Dynamo et cliquer sur *Exécuter*. Deux nœuds Python (moteurs CPython3 et PythonNet3) affichent « PYTHON S'EXECUTE », la version de Revit, le nombre d'éléments du hangar déjà présents et le contenu de la dernière exécution du script (`dernier_lancement.txt`). Le nœud dont le moteur manque est en erreur. Sous Revit 2026, Dynamo utilise CPython3 par défaut (PythonNet3 n'est qu'un module optionnel).
- **Fenêtre de fin** : à la fin de chaque exécution du Player, une fenêtre Revit « Hangar paramétrique » affiche le compte rendu (ou l'erreur). Entrée *Afficher le compte rendu dans une fenêtre Revit* pour la couper. Le même texte est écrit dans `%APPDATA%\HangarParametrique\dernier_lancement.txt`, avec la date. **Si ni la fenêtre ni ce fichier n'apparaissent, le script ne s'est pas exécuté** : vérifier dans Dynamo que le nœud Python n'est pas en erreur (moteur Python CPython3 / PythonNet3 disponible), puis relancer.
- **Annulation par Revit** : le script utilise maintenant sa propre transaction. Avant, si Revit signalait une erreur bloquante à l'enregistrement (éléments qui se chevauchent, jonction impossible…), la transaction de Dynamo était annulée en entier sans message : le compte rendu disait « créé » mais rien n'apparaissait. Désormais les avertissements sont ignorés, les erreurs que Revit sait corriger sont corrigées (et listées), et une annulation éventuelle est écrite dans le compte rendu avec le texte de l'erreur Revit.
- Dynamo ne relance le script que si une entrée a changé. Pour forcer une nouvelle génération sans rien changer, cocher puis décocher **« Forcer la mise à jour »** (avant-dernière entrée), puis lancer.
- Lire la sortie **« Compte rendu »** en bas du Player : une erreur de réglage (porte trop haute, type introuvable…) y est écrite et rien n'est créé.
- La sortie « Compte rendu » est déclarée dans le graphe : avant cette correction, le Player n'avait aucune sortie à afficher, et une erreur de réglage passait inaperçue.
- Listes déroulantes de profil (poteaux, fermes, pannes, chéneau…) : le Player y affiche d'office le premier type du projet. Le script ne les prend en compte que si on les **change** ; sinon il garde le choix mémorisé par la fenêtre ou le profil préféré (IPE 140 pour les pannes, UPN pour le chéneau…). Un fichier .rfa nouvellement choisi passe avant ; le dernier réglage modifié l'emporte.
- Dans le Player, l'aperçu 3D est réglé sur *0 aucun* par défaut : le Player n'a pas de vue 3D, et la liste de géométrie masquait le compte rendu. Pour voir la structure en 3D, ouvrir le graphe dans Dynamo et mettre l'aperçu à 1, 2, 3 ou 4 (4 : forme réelle des ondes des tôles).
- Compatibilité Revit 2026 : les identifiants d'éléments sont lus avec `ElementId.Value` (l'ancien `IntegerValue` n'existe plus). Avant cette correction, les types choisis dans les listes déroulantes du Player pouvaient être ignorés sans message.

## Ce qui est créé

- une dalle (facultative) ;
- deux longs pans à la hauteur de la sablière ;
- deux pignons attachés à la toiture, que Revit découpe selon les pentes ;
- une toiture par extrusion à deux versants avec débord (facultative) ;
- des ouvertures de porte dans les pignons ;
- des poteaux structurels à chaque portique, sur les deux longs pans (facultatifs) ;
- une ferme en treillis à chaque portique, faite de barres d'ossature (facultative) ;
- un soubassement et un bardage, posés à l'extérieur des poteaux (facultatifs) ;
- des semelles isolées avec leurs fûts (facultatives) ;
- des potelets de pignon et des lisses de bardage (facultatifs) ;
- des pannes (facultatives) ;
- des contreventements de toiture et de long pans (facultatifs).

Chaque élément porte le commentaire `HANGAR_PARAMETRIQUE`, ce qui permet au script de les retrouver au lancement suivant.
**Ne pas utiliser ce commentaire sur d'autres éléments**, sinon ils seraient supprimés à la mise à jour.
Les dernières valeurs saisies sont enregistrées dans `%APPDATA%\HangarParametrique\parametres.json`.
Toute la génération se fait dans une seule sous-transaction : en cas d'erreur, rien n'est laissé à moitié construit.

## L'aperçu 3D de Dynamo

Le script crée des **éléments Revit** ; il renvoie en plus leur géométrie pour
l'aperçu 3D de Dynamo (voir « Voir la structure dans Dynamo »). Avec l'aperçu
réglé sur « Aucun », seul Revit montre le hangar. Si Dynamo n'affiche qu'une grille, c'est
que l'**aperçu en arrière-plan** est au premier plan : cliquer sur l'icône de
droite en haut à droite (graphe) ou faire **Ctrl + B** pour revenir au graphe
(le nœud Python et, dans la version Player, les nœuds d'entrée).

## Modifier le script

Le code source est `hangar_parametrique.py`. Après modification, regénérer les deux `.dyn` avec la commande suivante. La liste et l'ordre des entrées Dynamo Player sont définis dans `PLAYER_INPUTS`.

```bash
python build_dyn.py
```

Le nœud Python utilise le moteur **CPython3**. Si Dynamo propose PythonNet3, le code est compatible avec les deux moteurs.

## Éléments retirés

Les gouttières, anciens chéneaux (gouttières Revit), descentes d'eaux pluviales, jarrets, platines de pied
de poteau, escaliers et ponts roulants (poutres de roulement, corbeaux,
contreventement de roulement) ont été retirés du script. Ils restent dans
l'historique git si besoin. Le chéneau central des hangars jumelés a été
refait en profil en U Revit (voir « Chéneau central »).

## Version SANS Python (`HangarSansPython.dyn`)

Pour un Dynamo où aucun moteur Python ne fonctionne (message « Le moteur Python
sélectionné est introuvable », même sur un nœud Python vide) : ce graphe n'utilise
que des nœuds livrés avec Dynamo (curseurs, interrupteurs, listes déroulantes Revit
et un bloc de code DesignScript). Il marche dans Revit 2026 et 2027 sans package.

- Crée avec les types Revit choisis : poteaux, fermes (portique, Pratt, Howe,
  Warren), pannes, contreventements (travées d'extrémité), potelets de pignon,
  lisses, murs (bardage), dalle et couverture par extrusion.
- Lancer depuis une **vue en plan** (la couverture a besoin d'un plan de référence).
- Régler « Unité de longueur du projet » : 0 = mm (gabarits français), 1 = cm, 2 = m.
- Les pignons des murs s'arrêtent à la sablière : sélectionner les deux murs de
  pignon → « Attacher haut/base » → cliquer la couverture.
- Moins complet que la version Python (pas de fenêtre, pas de chéneau, d'ondes,
  d'échantignolles…). Généré par `build_sans_python.py`.
