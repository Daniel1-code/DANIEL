# DanCI — Métré & BOQ

Extension Revit qui produit un **bordereau des quantités (BOQ) / devis quantitatif et
estimatif** traçable jusqu'aux `ElementId`, à partir d'une maquette Revit.

- Éditeur : DanCI (Dan Consult Intelligence), Kinshasa, RDC — AMISI RIDVAN DANIEL.
- Cibles : **Revit 2025, 2026, 2027**. Une base de code, un build par version.
- Ruban : panneau **« Métré & BOQ »** dans l'onglet **« DanCI »** (partagé avec les autres
  extensions DanCI).

Ce dossier est **indépendant** de DanCI Structural Studio (racine du dépôt) : il a sa propre
solution, son propre `Directory.Build.props` et son propre `global.json`.

> **État : Étape 8 / 8 — outils de validation livrés, validation EN ATTENTE de la maquette
> test et du métré manuel.** Étapes 1 à 7 : squelette, moteur, extraction (béton, maçonnerie,
> menuiseries, coffrage, armatures, charpente), fenêtre et audit, Excel/PDF/CSV, phases, liens,
> Parts, forfaits, écriture des codes. Étape 8 : gabarit de métré manuel, comparateur
> (cible 2 % béton et acier), empreinte du métré et comparateur 2026 / 2027, protocole
> [`docs/VALIDATION.md`](docs/VALIDATION.md).

---

## 1. Arborescence

```
boq/
├── docs/VALIDATION.md         protocole de validation (étape 8) et fiche de résultats
├── DanCI.BOQ.sln              configurations R2025 | R2026 | R2027 (pas de Debug/Release)
├── Directory.Build.props      configuration → RevitVersion, framework, constantes REVIT20xx
├── Directory.Build.targets    refuse toute autre configuration (Debug, Release…)
├── global.json                SDK .NET 10.0.100 (rollForward latestFeature)
├── build-all.ps1              compile + teste les 3 versions, produit deploy\ et artifacts\*.zip
├── install/                   Installer.cmd / .ps1, Desinstaller.cmd, LISEZMOI.txt (copiés dans chaque paquet)
├── config/                    configuration par défaut, livrée dans DanCI.BOQ\config\
│   ├── regles_mapping.json            lots 00–11, articles, règles de rattachement
│   ├── coefficients.json              pertes, chutes, casse, foisonnement (à valider)
│   ├── prix_unitaires.json            bibliothèque VIDE (modèle) : aucun prix livré
│   ├── parametres_devis.json          devise, taux, TVA 16 %, pied de devis, arrondis
│   ├── extraction.json                béton reconnu, ouvertures, coffrage, ratios d'armatures, acier
│   └── profils_acier.json             masses linéiques IPE, HEA, HEB, UPN (table de repli)
├── src/
│   ├── DanCI.BOQ.Core/        modèles, moteur de règles, prix : 0 dépendance Revit
│   │   ├── ProductInfo.cs             versions (application, moteur, schéma JSON, Revit ciblé)
│   │   ├── Diagnostics/               HostInfo, RuntimeReport, BoqLog (journal fichier)
│   │   ├── Model/                     ElementQuantity, Lot, Article, BoqLine, BoqResult, BoqIssue…
│   │   ├── Rules/                     motifs à jokers, critères, règles, catalogue
│   │   ├── Pricing/                   coefficients, bibliothèque de prix, paramètres du devis
│   │   ├── Configuration/             lecture JSON + validation (erreurs avec fichier et ligne)
│   │   ├── Engine/BoqEngine.cs        classement → coefficients → valorisation → pied de devis
│   │   ├── Audit/BoqAuditor.cs        audit préalable (§6) et indice de fiabilité
│   │   └── Reference/RebarMass.cs     masses linéiques HA6…HA40
│   ├── DanCI.BOQ.RevitAdapter/ extraction depuis l'API Revit (lecture seule)
│   │   ├── RevitHostReader.cs         version / build / langue de Revit → HostInfo
│   │   └── Extraction/                béton, coffrage, maçonnerie, menuiseries, armatures, charpente
│   ├── DanCI.BOQ.Export/      Excel (ClosedXML), PDF (QuestPDF), CSV — sans API Revit
│   ├── DanCI.BOQ.UI/          WPF sans API Revit : fenêtre BOQ (MVVM léger), progression annulable
│   └── DanCI.BOQ.Addin/       IExternalApplication, commandes, manifeste
│   (install/pdf/ : installeur des composants PDF, distribués à part)
│       ├── BoqApplication.cs          panneau « Métré & BOQ », log de démarrage
│       ├── Commands/AboutCommand.cs   « À propos »
│       ├── Commands/ShowBoqCommand.cs  fenêtre « Métré & BOQ »
│       ├── Commands/DiagnosticCommand.cs « Diagnostic métré » (CSV)
│       ├── Analysis/                  AnalysisService (analyse partagée), BoqHost (ExternalEvent)
│       ├── Commands/AlwaysAvailable.cs
│       ├── Resources/IconFactory.cs   icône dessinée en code
│       └── Manifests/DanCI.BOQ.addin.template
└── tests/DanCI.BOQ.Tests/     xUnit (Core + Export), sur net8.0 ou net10.0 selon la config
```

Règle de dépendance (vérifiée par les tests **et** par la CI) : `Core`, `Export` et `UI` ne
référencent jamais l'API Revit.

| Configuration | Revit | Framework | Paquets API | Constantes |
|---|---|---|---|---|
| `R2025` | 2025 | `net8.0-windows` | Nice3point `2025.*` (résolu : 2025.4.60) | `REVIT2025`, `REVIT2025_OR_GREATER` |
| `R2026` | 2026 | `net8.0-windows` | Nice3point `2026.*` (résolu : 2026.4.10) | `REVIT2026`, `…_OR_GREATER` |
| `R2027` | 2027 | `net10.0-windows` | Nice3point `2027.*` (résolu : 2027.4.0) | `REVIT2027`, `…_OR_GREATER` |

Les projets sans Revit (Core, Export, Tests) suivent le même framework (`net8.0` / `net10.0`) :
le paquet 2027 est donc entièrement compilé et testé en .NET 10.

## 2. Compiler

Prérequis : **SDK .NET 10** (il compile aussi les cibles .NET 8). Revit n'est pas nécessaire
pour compiler.

```powershell
cd boq
.\build-all.ps1                      # 3 versions + tests + installation dans %AppData%
.\build-all.ps1 -NoDeploy            # sans installer (poste sans Revit, CI)
.\build-all.ps1 -Versions 2026,2027
```

Ou une seule version :

```powershell
dotnet build DanCI.BOQ.sln -c R2026
dotnet test tests\DanCI.BOQ.Tests\DanCI.BOQ.Tests.csproj -c R2026
```

À chaque compilation, le projet Addin :

1. **génère** `DanCI.BOQ.addin` depuis `Manifests\DanCI.BOQ.addin.template` (ou depuis
   `Manifests\DanCI.BOQ.R20xx.addin.template` s'il existe, pour une année qui aurait besoin
   d'un manifeste différent) ;
2. assemble `boq\deploy\Revit<année>\` = `DanCI.BOQ.addin` + `DanCI.BOQ\*.dll` ;
3. sous Windows, le copie dans `%AppData%\Autodesk\Revit\Addins\<année>\`
   (désactivable : `-p:DanCIDeploy=false`). **Si Revit est ouvert**, les DLL sont verrouillées :
   la copie échoue en avertissement, fermez Revit et recompilez.

`RevitAPI.dll` / `RevitAPIUI.dll` ne sont jamais embarquées (`ExcludeAssets=runtime`) ;
`build-all.ps1` refuse un paquet qui en contiendrait.

> **Visual Studio** : à cause de `global.json` (SDK 10), il faut **Visual Studio 2026**.
> Visual Studio 2022 ne sait pas utiliser le SDK .NET 10. En ligne de commande, `dotnet` suffit.

## 3. Tester dans Revit (Étape 1)

Pour **Revit 2026** puis **Revit 2027** :

0. **Fichiers à télécharger** (chacun fait moins de 4 Mo ; ordre indiqué par le nom, détail dans
   `install/LISEZ-MOI_INSTALLATION.txt`) :
   - `ETAPE1_Extension_DanCI-BOQ_<version>_Revit<année>.zip` : l'extension, un fichier par version de Revit ;
   - `ETAPE2_Composants-PDF_partie1.zip` (moteur de rendu) et `ETAPE3_Composants-PDF_partie2.zip`
     (police) : **une seule fois** pour toutes les versions de Revit, après l'ETAPE1, chacun avec
     son `Installer.cmd`. Le message vert « composants PDF COMPLETS » confirme l'installation.
   - Sans les étapes 2 et 3, tout fonctionne sauf l'export PDF, qui le signale. Une mise à jour de
     l'extension conserve les composants PDF déjà installés.
1. Fermer Revit. **Sans SDK .NET** : décompresser `DanCI-BOQ-<version>-Revit<année>.zip`
   (artefact `DanCI-BOQ-paquets` du workflow « BOQ - Build », ou fourni directement) et
   double-cliquer sur **`Installer.cmd`** (désinstallation : `Desinstaller.cmd`). L'installeur
   copie dans `%AppData%\Autodesk\Revit\Addins\<année>\` et débloque les fichiers téléchargés.
   **Avec le SDK** : lancer `.\build-all.ps1`.
2. Démarrer Revit. Si Revit demande de faire confiance à l'add-in « DanCI - Metre & BOQ »,
   accepter (**Toujours charger**).
3. Onglet **DanCI** → panneau **Métré & BOQ** → **À propos**. Vérifier :
   - `Compilé pour : Revit 2026` (resp. 2027), sans ligne **ATTENTION** ;
   - `Revit : Autodesk Revit 2026 — version 2026.5 — build …` ;
   - `Runtime .NET : .NET 8.0.x` en 2026 **ou .NET 10.0.x** si la mise à jour de Revit a
     basculé le runtime — **notez ce que vous voyez, c'est précisément l'information recherchée** ;
   - en 2027 : `.NET 10.0.x`.
4. Le bouton doit fonctionner **sans projet ouvert** (écran d'accueil).
5. Si l'onglet DanCI de l'extension *Structures métalliques v0.91* est présent, vérifier que
   **ses boutons sont toujours là et fonctionnent** (voir §6, risque n°1).
6. Ouvrir le journal (`À propos` → *Ouvrir le dossier des journaux*) :
   `%AppData%\DanCI\BOQ\logs\boq-AAAA-MM-JJ.log`, il contient le bloc de démarrage.

**Si l'extension ne charge pas du tout**, le journal DanCI sera vide (notre code n'a pas été
exécuté). Regarder alors le journal Revit :
`%LocalAppData%\Autodesk\Revit\Autodesk Revit <année>\Journals\journal.*.txt` (rechercher
`DanCI` / `8A7F9F5D`), et m'envoyer le message d'erreur exact.

## 4. Moteur et configuration (Étape 2)

### Chaîne de calcul

```
ElementQuantity (1 quantité, 1 élément, 1 nature)        ← étape 3 : extraction Revit
   │  contrôles : valeur finie et ≥ 0, estimation ⇒ hypothèse, doublon (doc + id + nature + matériau)
   ▼
Règles (ordre croissant, la 1re qui correspond gagne)   regles_mapping.json
   ├─ exclure (motif obligatoire) ───────────────► liste des exclus (audit)
   ├─ aucune règle / unité ≠ article ────────────► lot NC « Non classés », jamais valorisé
   ▼
Ligne d'article : quantité nette = Σ exacte (decimal), part mesurée / estimée, fiabilité la plus faible
   ▼
Coefficients : brute = nette × Π(1 + c)                 coefficients.json
   ▼
Quantité valorisée (brute ou nette), ARRONDIE  ×  PU (converti au taux daté si autre devise)
   ▼
Lots → total travaux → majorations → HT → TVA → TTC (+ TTC en devise secondaire)
```

Une quantité porte une **nature** (`VolumeBeton`, `Coffrage`, `Armature`, `Maconnerie`,
`Comptage`…) : un même poteau produit un volume, une surface de coffrage et une masse d'acier,
et c'est la nature, pas la catégorie, qui les envoie vers trois articles différents. Les
catégories s'écrivent en nom `BuiltInCategory` (`OST_StructuralColumns`) : **les règles ne
dépendent pas de la langue de Revit**.

### Garde-fous

| Situation | Comportement |
|---|---|
| Deux règles de même `ordre`, règle sans critère, exclusion sans motif, article inconnu | **Erreur** : le moteur refuse de calculer |
| Propriété JSON inconnue (`"categorei"`) | **Erreur** avec ligne/colonne et liste des propriétés admises : une faute de frappe ne fabrique pas une règle qui correspond à tout |
| Quantité en m² rattachée à un article en m³ | **Erreur**, quantité laissée en Non classés : jamais de conversion |
| Pas de prix | Quantité conservée, montant vide, signalé ; totaux marqués **minorants** |
| Prix dans une autre devise sans taux, taux non daté | **Erreur** |
| Prix dont l'unité diffère de l'article | **Erreur** |
| Estimation sans hypothèse | **Erreur** (la quantité est comptée, l'hypothèse doit être donnée) |
| Même quantité fournie deux fois pour un élément | **Erreur**, comptée une seule fois |
| Coefficient marqué `aValider` | **Avertissement** à chaque utilisation (tous les coefficients livrés le sont) |

### Choix de calcul à confirmer de votre côté

1. **Quantité valorisée = nette** (`"quantiteValorisee": "Nette"`) — **décision DanCI du
   22/11/2026** (version 0.11.1 ; avant : brute). Le BOQ porte les quantités nettes en place,
   et les pertes sont dans les PU (sous-détail de prix). Les coefficients de pertes restent
   calculés et affichés (quantité brute, utile pour les commandes) mais n'entrent pas dans le
   montant. `"Brute"` ne convient qu'avec des PU **hors pertes**.
2. **Coefficients multiples : produit** (1 + a)(1 + b), et non somme.
3. **Majorations** : par défaut chacune sur le total des travaux (`"base": "Travaux"`) ;
   `"Cumul"` pour une cascade. Les trois majorations livrées sont à 0 %.
4. **Arrondis** : quantité arrondie (2 décimales, 0 pour kg/U/Ff), PU et montants à 2,
   arrondi commercial (0,005 → 0,01). Le montant est calculé **sur la quantité arrondie**, pour
   que la formule Excel `Quantité × PU` de l'étape 6 retombe au centime sur le montant du moteur.
5. **Indice de fiabilité** = montant issu de quantités mesurées ÷ montant des lignes métrées
   (mesurées + estimées). Les forfaits saisis n'entrent pas dans l'indice (ni mesurés, ni
   estimés) ; leur montant est donné à part. Une ligne mixte est répartie au prorata de ses
   quantités mesurées et estimées.

### Reproductibilité

Les quantités sont additionnées en `decimal` : la somme ne dépend pas de l'ordre de lecture
des éléments (testé sur 300 éléments mélangés : BOQ identique au centime). Limite : la
conversion `double → decimal` garde **15 chiffres significatifs**, soit le micromètre cube
sur 1 000 000 m³, bien en deçà de la précision d'une maquette.

### Ce qui n'est PAS livré, volontairement

- **Aucun prix.** `prix_unitaires.json` est un modèle vide. Un prix inventé est pire qu'un
  prix absent.
- **Les coefficients livrés** sont des ordres de grandeur, tous `"aValider": true`.
- **Les ratios d'armatures (kg/m³)** livrés (étape 4) sont des ordres de grandeur, tous à valider.

## 4 bis. Extraction depuis Revit (Étape 3)

Commande **Diagnostic métré** (onglet DanCI → Métré & BOQ). **Lecture seule**, modèle hôte
entier. Elle écrit trois fichiers CSV (format Excel français) à côté du `.rvt`, ou dans
`Documents\DanCI\BOQ` si ce dossier n'est pas inscriptible :

| Fichier | Contenu |
|---|---|
| `…_metre_brut.csv` | une ligne par quantité d'élément, AVANT règles : ElementId, catégorie, type, matériau, niveau, nature, valeur, méthode, fiabilité, hypothèse, paramètres (classe de béton, phases, épaisseur, ouvertures…) |
| `…_BOQ_lignes.csv` | les lignes du BOQ calculées avec la configuration installée |
| `…_anomalies.csv` | extraction, configuration et moteur, avec les ElementId |

### Méthodes de mesure

| Ouvrage | Catégories | Méthode | Fiabilité |
|---|---|---|---|
| Béton, par matériau | Fondations, poteaux, poutres, sols, murs, escaliers (volées et paliers) | `Element.GetMaterialVolume` pour chaque matériau béton de l'élément : volume calculé par Revit **après jointures** | ✅ ; ⚠️ si l'élément a des Parts (étape 7) |
| Béton sans matériau | Familles déclarées en béton (`StructuralMaterialType`) | somme des volumes des solides ; classe inconnue | ✅ volume, signalé |
| Maçonnerie | Murs de base dont la couche porteuse n'est pas en béton | aire réelle des faces latérales (`GetSideFaces`), **moyenne ext./int.** (≈ axe), percée par Revit ; puis règle de déduction | ✅ ; ⚠️ si une ouverture a des dimensions illisibles et que la règle n'est pas « toutes » |
| Menuiseries | Portes, fenêtres | comptage, largeur et hauteur nominales | ✅ |

Béton reconnu par : actif structurel de classe Béton, sinon classe de matériau « Béton »,
sinon motif sur le nom (`extraction.json`). La raison est notée (`ReconnaissanceBeton`). La
**classe de béton** n'est lue que si le nom du matériau, ou à défaut du type, contient un
motif explicite `Cxx/yy`. Sinon elle reste vide, et la quantité tombe en Non classés.

**Déduction des ouvertures** (`extraction.json`) : par défaut, seules les ouvertures de plus de
0,5 m² sont déduites. La face lue est déjà percée de toutes les ouvertures. Le moteur
**rajoute** donc les petites, d'après la **baie brute** (Largeur/Hauteur brute), à défaut
d'après les dimensions nominales.

**Menuiseries** : l'article est ventilé **par type** (`"ventilerPar": "Type"`), avec une
sous-ligne par type et ses dimensions dans la désignation. Un prix se rattache par **nom de
type** (`"type": "P90*"` dans `prix_unitaires.json`), jamais par le code de sous-ligne, qui
dépend des types présents.

### À tester dans Revit (Étape 3)

1. Sur une petite maquette dont vous connaissez le métré, lancez **Diagnostic métré**.
2. Dans `…_metre_brut.csv`, comparez, élément par élément :
   - le volume de 3 poteaux, 3 poutres et 1 dalle à votre calcul manuel ;
   - la surface de 2 murs : un sans ouverture, un avec une fenêtre de moins de 0,5 m² et une porte.
3. Vérifiez que la colonne **ClasseBeton** (dans Paramètres) est remplie. Sinon, renommez les
   matériaux avec la classe (« Béton C25/30 »).
4. Envoyez-moi les trois CSV avec vos valeurs manuelles : chaque écart sera expliqué.

### Limites connues (à ne pas ignorer)

- **Phases** : la commande Diagnostic métré compte toutes les phases ; la fenêtre filtre par
  phase depuis l'étape 7.
- **Les jointures font foi** : deux éléments en béton qui se chevauchent **sans être joints**
  (dalle et poutre non jointes, par exemple) sont comptés deux fois. Détection à l'audit de
  l'étape 5. En attendant, vérifier les jointures.
- **Liens RVT** : lus depuis l'étape 7 (fenêtre) ; la commande Diagnostic métré lit le modèle hôte seul.
- **Murs multicouches** : seule la couche porteuse détermine béton ou maçonnerie ; les couches
  de finition (enduits) seront métrées avec les revêtements.
- **Ouvertures non rectangulaires** (ouverture par esquisse) : dimensions illisibles, donc
  quantité marquée estimée si la règle n'est pas « toutes ».
- **Grandes maquettes** : barre de progression et annulation depuis l'étape 5.
- **Comptage des blocs** : disponible depuis la 0.9.0 (quantités dérivées, voir 4 octies).

## 4 ter. Coffrage, armatures, charpente (Étape 4)

| Ouvrage | Méthode | Fiabilité |
|---|---|---|
| **Coffrage** (m²) | Pour chaque élément ayant fourni un volume de béton : faces des solides classées par leur normale (latérale, sous-face, dessus, contre le sol), puis **déduction des contacts** avec les éléments voisins (fondations, poteaux, poutres, sols, murs, escaliers, toits). Contact = la face plane est extrudée de 1 cm vers l'extérieur et le volume commun avec chaque voisin est calculé par Revit (intersection booléenne) ; surface de contact = volume ÷ 1 cm | ✅ ; ⚠️ si une face courbe (poteau rond) ou un contact non calculable touche un voisin : contact non déduit, surface surestimée |
| **Armatures modélisées** (kg) | Jeux de barres et barres des armatures surfaciques/linéaires : longueur totale du jeu × masse linéique HA du diamètre nominal ; treillis : masse du type de panneau | ✅ ; ⚠️ diamètre hors table HA6–HA40 (masse théorique πd²/4 × 7850) ; ❌ treillis sans masse |
| **Armatures par ratio** (kg) | Pour chaque élément en béton qui ne porte **aucune** armature modélisée : volume × ratio de sa catégorie (`extraction.json`) | ⚠️ **ESTIMÉ (ratio)**, hypothèse écrite dans la ligne ; ❌ si la catégorie n'a pas de ratio |
| **Charpente** (kg) | Familles d'ossature et de poteaux déclarées en acier : longueur de coupe × poids nominal du **type**, sinon × table `profils_acier.json` (IPE, HEA, HEB, UPN) ; à défaut volume × 7850 | ✅ ; ⚠️ volume × 7850 ; ❌ rien de lisible |
| **Assemblages** (kg) | Part de la masse des profilés (`assemblagesPart`, 10 % livré) | ⚠️ toujours estimé |

Les armatures sont rattachées au lot de leur **hôte** : le paramètre `HoteCategorie` envoie
les armatures des fondations vers l'article 02.05, les autres vers 03.08.

### À tester dans Revit (Étape 4)

1. **Coffrage** : choisir un poteau isolé sous une poutre, sur une semelle, et vérifier à la main :
   périmètre × hauteur, moins la surface des abouts de poutre. Le détail (`FacesLateralesM2`,
   `SousFacesM2`, `ContactsDeduitsM2`, `DessusNonCoffresM2`) est dans les Paramètres du CSV.
2. **Armatures** : sur un élément ferraillé dans Revit, comparer la masse à la nomenclature
   d'armatures de Revit (longueur totale × kg/m).
3. **Ratio** : sur un élément non ferraillé, vérifier « volume × ratio ».
4. **Charpente** : comparer la masse de 2 ou 3 profilés à « longueur × kg/m » du catalogue.

### Limites de l'étape 4

- **Ferraillage partiel** : un élément qui porte UNE barre modélisée est métré sur ses barres
  seules, jamais complété par ratio. Si vous modélisez seulement les attentes d'un poteau, ses
  armatures seront sous-estimées. L'audit de l'étape 5 signalera les éléments au ferraillage
  incomplet.
- **Recouvrements et chutes** : le coefficient CHUTES-ACIER (5 %) s'applique AUSSI aux
  quantités par ratio. Si vos ratios incluent déjà les recouvrements, mettez-le à 0 pour 03.08
  et 02.05.
- **Coffrage des éléments multicouches** : mesuré sur les faces extérieures de l'élément
  entier (couches de finition comprises). L'écart est négligeable en surface, mais à savoir.
- **Contacts avec des éléments non joints** : un voisin qui pénètre l'élément est déduit de la
  même façon (la face est cachée). En revanche, le **double comptage de volume** de deux
  éléments non joints reste à l'audit.
- **Durée** : le calcul des contacts fait une intersection booléenne par face et par voisin.
  Sur une grande maquette, la commande peut durer plusieurs minutes, sans barre de progression
  (étape 5). La durée est affichée.
- **Cornières, tubes, profils reconstitués** : absents de la table. Leur masse vient du poids
  nominal du type s'il est renseigné ; sinon volume × 7850, marqué estimé.

## 4 quater. Fenêtre « Métré & BOQ » et audit (Étape 5)

Bouton **Métré & BOQ** : fenêtre **non modale**. Elle reste ouverte pendant que vous
travaillez dans Revit et ne touche jamais l'API Revit directement. Chaque action (analyser,
sélectionner, exporter) est transmise à Revit par un `ExternalEvent`.

1. **Portée** : modèle entier, vue active ou sélection courante, et facultativement des
   niveaux. Une armature est dans la portée si elle-même OU son hôte y est. Le filtre par
   niveau s'applique après extraction, si bien que les contacts du coffrage voient tout le
   modèle (un poteau du R+1 reste déduit du coffrage de la poutre du RDC).
2. **Analyser** : une fenêtre de progression, sur son propre fil d'exécution, reste réactive.
   **Annuler** arrête l'extraction au prochain élément, et aucun résultat partiel n'est
   affiché.
3. **Onglet BOQ** : lignes groupées par lot (avec total et mention « incomplet »), quantité
   nette, coefficient, quantité valorisée, PU, montant, statut ✅/⚠️/❌/✍. En dessous, le
   **détail du métré** de la ligne choisie : ElementId, type, matériau, niveau, quantité,
   règle, méthode. **Double-clic** sur une ligne ou un élément : sélection et zoom dans Revit.
4. **Onglet Audit** : rapport du §6, rubrique par rubrique, avec un bouton **Sélectionner**.
5. **Onglet Exclus** : quantités écartées et leur motif.
6. **Pied** : total travaux, majorations, HT, TVA, TTC, et **indice de fiabilité**. Sans prix,
   la part mesurée est donnée par nature de quantité.
7. **Exporter (CSV)** : métré brut, lignes du BOQ, rapport d'audit. Excel et PDF à l'étape 6.

### Contenu de l'audit

| Rubrique | Constats | Source |
|---|---|---|
| 1. Matériaux | élément structurel sans matériau, matériau « Par défaut » ; béton sans matériau | modèle |
| 2. Béton sans classe | aucune classe `Cxx/yy` dans le matériau ni le type | quantités |
| 3. Armatures | élément estimé par ratio ; catégorie sans ratio (❌) ; **ferraillage incomplet** (barres modélisées < 25 % du ratio de référence) | quantités |
| 4. Profilés | masse par volume × 7850, ou manquante | quantités |
| 5. Pièces et murs | pièce non placée, pièce non fermée, mur à hauteur non liée | modèle |
| 6. Doublons | avertissement Revit « instances identiques » ; même catégorie, type et boîte englobante au mm ; **chevauchement de béton non joint** (volume commun > 1 cm³, compté deux fois) | modèle et quantités |
| 7. Non classés | quantités sans règle de mapping | moteur |
| 8. Liens | lien Revit non chargé | modèle |
| 9. Autres | extraction en échec, unité incompatible, quantité manquante, prix, configuration… | tout |

### À tester dans Revit (Étape 5)

1. Ouvrir la fenêtre, analyser le **modèle entier**, puis la **vue active** d'un plan d'étage :
   le nombre de lignes doit baisser.
2. Double-cliquer une ligne du BOQ : les éléments doivent être sélectionnés et cadrés.
3. Créer volontairement un poteau en double (copier-coller au même endroit) et une dalle non
   jointe à une poutre : ils doivent apparaître dans la rubrique 6.
4. Sur une grande maquette, cliquer **Annuler** pendant l'analyse : l'arrêt doit être rapide.

### Limites de l'étape 5

- **Chevauchements** : seuls les chevauchements béton/béton sont recherchés. Le calcul fait une
  intersection booléenne par paire de voisins, ce qui est coûteux sur une grande maquette.
- **Doublons de position** : la boîte englobante au mm détecte les copies exactes, pas les
  éléments décalés d'un millimètre ; ceux-là relèvent du chevauchement.
- **Mémoire entre sessions** : depuis l'étape 7, forfaits, phase et liens dans `.danciboq.json`.
- **Sélection** : seulement dans le projet de la dernière analyse (refus explicite sinon).

## 4 quinquies. Export Excel, PDF et CSV (Étape 6)

Bouton **Exporter Excel / PDF** de la fenêtre, après une analyse. Les fichiers sont écrits à
côté du `.rvt` (ou dans `Documents\DanCI\BOQ`). Si un format échoue, les autres sont quand
même livrés et l'échec est affiché.

| Fichier | Contenu |
|---|---|
| `…_BOQ.xlsx` | 7 feuilles (détail ci-dessous) |
| `…_BOQ.pdf` | BOQ par lot avec sous-totaux, récapitulatif avec **graphique de répartition**, pied de devis (HT, majorations, TVA, TTC, TTC en CDF), indice de fiabilité, **cases de signature** (Établi par / Vérifié par / Maître d'ouvrage), pagination |
| `…_BOQ_lignes_brut.csv`, `…_metre_brut.csv` | export brut pour d'autres outils (virgule, point décimal) |
| `…_audit.csv` | rapport d'audit (format Excel français) |

**Feuilles du classeur**

1. **Page de garde** : projet, numéro, maître d'ouvrage, lieu, date, indice de révision, auteur,
   portée, version du moteur. Ces informations viennent de *Gérer → Informations sur le projet*
   de Revit ; l'indice de révision, du paramètre de projet `DanCI_BOQ_Revision`. Logo :
   `config\logo.png` (ou `.jpg`) s'il existe ; **aucun logo n'est fabriqué**.
2. **BOQ** : N° | Désignation | Unité | Quantité | PU | Montant, groupés par lot.
   - **Formules vivantes** : `Montant = SI(PU="";"";ARRONDI(Quantité×PU;2))`, sous-totaux par
     `SOMME`, récapitulatif, majorations, TVA et TTC calculés. Modifier un PU dans Excel recalcule
     tout.
   - Quantité et PU sont écrits arrondis, comme dans le moteur. **Testé : les formules
     recalculées tombent au centime sur les montants du moteur**, majorations en cascade, TVA et
     CDF compris.
   - Mise en page : A4, une page en largeur, en-tête répété, format `# ##0,00`. Les lignes sans
     prix sont surlignées et un bandeau « MINORANTS » apparaît. Les lignes estimées sont marquées
     **(E)**.
   - La colonne « Statut » est hors zone d'impression.
3. **Récapitulatif** : montant et part de chaque lot, barres de données (voir limite).
4. **Détail du métré** : une ligne par élément (article, ElementId, catégorie, type, matériau,
   niveau, quantité, méthode, statut, hypothèse, règle), avec filtres.
5. **Audit** : le rapport du §6, plus l'indice de fiabilité.
6. **Hypothèses** : quantité valorisée (brute ou nette), arrondis, TVA, majorations, taux de
   change daté, coefficients (« À VALIDER »), ratios d'armatures, conventions d'extraction, règles
   de mapping. **C'est la feuille qui défend le devis.**
7. **Exclus** : quantités écartées et leur motif.

### Limites de l'étape 6

- **Graphique Excel** : ClosedXML ne sait pas créer de graphique Excel natif. La répartition est
  représentée par des barres de données dans la feuille Récapitulatif, et par un vrai graphique
  dans le PDF.
- **Conflit de DLL** : si un autre add-in a déjà chargé une autre version de
  `DocumentFormat.OpenXml` (utilisé par ClosedXML), l'export Excel peut échouer dans Revit.
  Le PDF et les CSV sont alors livrés quand même. **À propos** et le journal indiquent quelle
  version est chargée et depuis quel dossier. Le remède de fond est l'isolation des add-ins (§5).

### Licence QuestPDF (PDF) — Community, éligibilité confirmée par DanCI (22/11/2026)

QuestPDF est distribué sous licence *Community* (gratuite) ou payante (*Professional*,
*Enterprise*). Extrait du fichier de licence du paquet 2026.9.2 :

- **Petite entreprise** : licence Community gratuite si le chiffre d'affaires annuel brut du
  dernier exercice clos est **inférieur à 1 000 000 USD**, consolidé avec les entités sous
  contrôle commun.
- **Exclus de la Community**, quel que soit leur chiffre d'affaires : entités publiques,
  administrations, sociétés cotées.
- Une entreprise non éligible doit acheter une licence avant tout usage en production
  (60 jours d'évaluation autorisés).

L'extension déclare la licence **Community** (`QuestPDF.Settings.License`). **DanCI a confirmé
son éligibilité le 22/11/2026** (chiffre d'affaires inférieur au seuil, pas d'entité publique).
À revérifier chaque année, et avant de diffuser l'extension à une autre société : si le seuil
est dépassé, il faut une licence Professional, et la déclaration doit être changée.

## 4 sexies. Phases, liens, Parts, paramètres, fichier projet (Étape 7)

### Phases

**Phase métrée** (fenêtre, 2ᵉ ligne). Par défaut, la dernière phase du projet (en général
« Nouvelle construction »). Statut de chaque élément dans cette phase (`GetPhaseStatus`) :

| Statut Revit | Traitement |
|---|---|
| Nouveau (créé dans la phase) | **compté** (`StatutPhase = Nouveau`) |
| Démoli dans la phase | compté **dans le lot DEM** si « Démolitions de la phase » est coché (volume béton, surface de maçonnerie, dépose des menuiseries, masse de charpente) ; sinon ignoré. Ni coffrage, ni armatures, ni assemblages pour un ouvrage démoli |
| Existant, temporaire, phase ultérieure | ignoré (compteurs dans le journal) |

`(Toutes les phases)` reproduit le comportement des étapes 3 à 6 (tout compter) et est signalé
à l'audit (`PHASE_NON_CHOISIE`). La commande **Diagnostic métré** compte toutes les phases.

### Liens RVT

**Liens RVT** : cocher les liens à inclure (liens chargés seulement ; un lien déchargé est
signalé à l'audit).
- **Chaque instance** d'un lien est métrée : deux instances valent deux bâtiments.
- Les quantités (volumes, surfaces, longueurs) ne dépendent pas de la position. La
  **transformation du lien** est appliquée aux positions, ce qui permet de détecter les doublons
  entre le modèle hôte et le lien.
- La **phase** est retrouvée dans le lien **par son nom**. Si elle n'existe pas dans le lien,
  c'est une erreur d'audit, et tous les éléments du lien sont comptés.
- Portée « vue active » ou « sélection » : un lien est inclus **en entier** si son instance est
  visible ou sélectionnée.
- **Double-clic** sur un élément de lien : sélection par référence de lien, zoom sur l'instance.
- Les constats d'audit sur un lien portent le nom du lien et ne sélectionnent jamais un élément
  de l'hôte de même ElementId.

### Parts

Un élément découpé en pièces (Parts) : **ce sont ses Parts qui sont comptées**, jamais les deux.
- Volume de béton par matériau, Part par Part ; les règles se lisent sur l'élément d'origine
  (catégorie, type, niveau).
- Le coffrage se mesure sur l'élément d'origine.
- Une Part dont l'élément d'origine porte des armatures n'est pas estimée par ratio.

### Forfaits et fichier projet `<projet>.danciboq.json`

Onglet **Forfaits** : installation de chantier, études, essais… (lot, code facultatif,
désignation, unité, quantité, PU, devise, justification).
- **Enregistrer et recalculer** écrit le fichier projet **à côté du `.rvt`** (sinon dans
  `Documents\DanCI\BOQ`) et recalcule le BOQ **sans réanalyser la maquette**.
- Le fichier garde aussi la phase, l'option démolitions et les liens retenus. Il survit à toutes
  les réanalyses.
- L'écriture est atomique, avec une copie `.bak` de la version précédente. Un fichier existant
  illisible n'est **jamais écrasé** sans que vous l'ayez corrigé ou supprimé.

### Écriture des codes dans le modèle

Bouton **Écrire codes et prix dans le modèle** : il modifie les éléments (les vues colorées et
nomenclatures ne touchent qu'à des vues).
- Confirmation demandée.
- Un groupe de transactions nommé « DanCI BOQ — écriture des codes BOQ », défait par **un seul
  Ctrl+Z**.

Paramètres partagés à **GUID fixes**, communs à tous les projets DanCI, groupe « Données » :

| Paramètre | Type | Lié à | Rôle |
|---|---|---|---|
| `DanCI_BOQ_Code` | Texte, instance | catégories métrées | codes des articles de l'élément (`03.01; 03.07; 03.08`) |
| `DanCI_BOQ_Lot` | Texte, instance | catégories métrées | lot(s) de l'élément |
| `DanCI_BOQ_PU` | Devise, instance | catégories métrées | PU de l'article principal de l'élément (vide si sans prix) |
| `DanCI_BOQ_Unite` | Texte, instance | catégories métrées | unité de cet article (m³, m², ml, U…) |
| `DanCI_BOQ_Montant` | Devise, instance | catégories métrées | part du montant portée par l'élément (vide si un article est sans prix) |
| `DanCI_BOQ_Prix` | Texte, instance | catégories métrées | « Renseigné » ou « Manquant » |
| `DanCI_BOQ_Detail` | Texte, instance | catégories métrées | `03.01 : 2,4 m³ × 85 000 = 204 000 ; 03.08 : 96 kg, sans prix` |
| `DanCI_BOQ_CO2` | Nombre, instance | catégories métrées | kg CO2e des matériaux de l'élément (bilan carbone ; vide si un ouvrage est sans facteur) |
| `DanCI_BOQ_Exclure` | Oui/Non, instance | catégories structurelles, murs, menuiseries… | à cocher pour exclure un élément |
| `DanCI_BOQ_Revision` | Texte | Informations sur le projet | indice de révision (page de garde) |

- **Fichier de paramètres partagés** : celui de DanCI (`%AppData%\DanCI\BOQ\…`) est utilisé
  le temps de l'opération, puis **le vôtre est restauré**.
- **Paramètre homonyme non partagé** (créé à la main) : refus explicite, modèle non modifié.
- **Ignorés et comptés** : les éléments de liens (non modifiables) et, en partage de travail, les
  éléments empruntés par un autre utilisateur.
- **Montant d'un élément** : sa part de chaque ligne du BOQ, au prorata de sa quantité. La somme
  des éléments d'une ligne redonne exactement le montant de la ligne. Aucun prix n'est inventé.
- **Nomenclature « DanCI — Coût par élément »** (0.232.0), créée ou mise à jour en même temps :
  toutes catégories, groupée par lot avec sous-totaux du montant et du CO2.
- **Filtre de vue « DanCI — Sans prix »** (`DanCI_BOQ_Prix` = « Manquant »), créé en même temps :
  à ajouter à n'importe quelle vue (Visibilité/Graphismes → Filtres).

### À tester dans Revit (Étape 7)

1. Projet avec une phase « Existant » et une phase « Nouvelle construction » : métrer la
   nouvelle construction, puis cocher les démolitions (lot DEM).
2. Lier un modèle structure, le cocher, analyser, puis double-cliquer sur une ligne qui en
   provient.
3. Créer des Parts sur une dalle multicouche : les Parts remplacent la dalle dans le détail.
4. Saisir 2 forfaits, « Enregistrer et recalculer », fermer Revit, rouvrir : les forfaits sont là.
5. **Sur une copie du projet** : « Écrire les codes dans le modèle », vérifier les paramètres
   d'un poteau, puis Ctrl+Z.

### Limites de l'étape 7

- **Liens imbriqués** (lien d'un lien) : non lus.
- **Constats du modèle dans les liens** (matériaux par défaut, pièces, murs, doublons Revit,
  chevauchements) : relevés seulement dans le modèle hôte. Les constats calculés sur les
  quantités (béton sans classe, ratios, profils, doublons de position) couvrent aussi les liens.
- **Filtre par niveau** : il compare les noms de niveau, qui peuvent différer dans un lien.
- **Prix** : bibliothèque par projet disponible depuis la 0.9.0 (voir 4 octies).

## 4 septies. Validation (Étape 8)

Onglet **Validation** de la fenêtre. Le protocole complet est dans
[`docs/VALIDATION.md`](docs/VALIDATION.md) : critères, conventions du métré manuel, échantillon,
interprétation des écarts, fiche de résultats.

| Outil | Rôle |
|---|---|
| **Générer le gabarit de métré manuel** | Excel des éléments à mesurer, **sans les quantités du modèle** (métré manuel indépendant) |
| **Comparer au gabarit rempli…** | Rapport : écart par élément, par article et par nature ; verdict sur le **total** béton et acier (≤ 2 %) ; pistes d'explication pour chaque écart, tirées de la méthode de mesure |
| **Empreinte du métré** | SHA-256 des quantités (6 décimales), affichée dans la fenêtre, sur la page de garde Excel, dans les hypothèses et au pied du PDF |
| **Comparer deux métrés bruts (CSV)…** | Revit 2026 contre 2027 : liste chaque quantité qui diffère (valeur, absence, statut) |

**Testé hors Revit** :
- un métré brut relu depuis son CSV, aux deux formats, redonne exactement la même empreinte ;
- l'empreinte ne dépend pas de l'ordre des éléments, ignore le bruit de calcul (10⁻⁹) et détecte
  2 cm³ ;
- le gabarit ne contient aucune quantité du modèle.

**Pas encore fait, et impossible sans vous** : la validation elle-même. Elle demande la maquette
test, le métré manuel et deux analyses dans Revit 2026 et 2027. Aucun résultat de validation
n'est fourni d'avance.

## 4 octies. Bibliothèques de prix, nombre de blocs, robustesse (0.9.0)

### Bibliothèques de prix par projet (§7 du cahier des charges)

Ligne **Prix** de la fenêtre :

1. **Modèle Excel des prix…** : classeur listant **tous les articles** du catalogue (PU vide
   s'il n'y a pas de prix) et les prix existants. Pour chaque ligne : PU, devise (liste
   USD / CDF), date, source, décomposition facultative (matériaux, main-d'œuvre, matériel) et,
   pour les menuiseries ventilées, un motif de type (`P90*`).
2. **Choisir…** :
   - un `.xlsx` rempli est **importé**. Les lignes sans PU ne sont pas importées : aucun prix
     n'est inventé. Une unité ou une devise invalide est refusée, avec le numéro de ligne. Le
     résultat est enregistré en `.json` à côté du classeur ;
   - un `.json` est utilisé tel quel.

   Dans les deux cas, la bibliothèque est retenue **pour ce projet** (fichier `.danciboq.json`,
   chemin relatif si elle est dans le dossier du projet) et le BOQ est recalculé.
3. **Installation** : revenir à `config\prix_unitaires.json`.

Plusieurs bibliothèques peuvent donc coexister (par client, par ville : Kinshasa,
Lubumbashi…). Une bibliothèque choisie mais **introuvable** est une **erreur bloquante** :
jamais de repli silencieux sur d'autres prix.

### Nombre de blocs (§4 du cahier des charges)

Un article peut porter des **quantités dérivées** (`"quantitesDerivees"` dans
`regles_mapping.json`). Les articles 05.01 et 05.02 livrés donnent le nombre de blocs :
quantité **brute** (casse comprise) × 12,5 U/m² (bloc de 40 × 20 cm en face, joints non
déduits), arrondi au bloc supérieur. Le résultat apparaît dans la désignation : « … — soit ≈ 492 U
(blocs 40×20×20, 12,5 U/m²) ». Cette quantité est une **information**, jamais valorisée. Si vos
blocs ou vos joints diffèrent, ajustez `parUnite`.

### Corrections de robustesse

- **Annuler pendant la fin de l'analyse** : plus de risque de fermeture de Revit (exception
  sur le fil de progression).
- **Demande refusée par Revit** (commande ou dialogue en cours) : la fenêtre ne reste plus
  bloquée sur « Analyse en cours… ».
- **Portée « vue active » sur une nomenclature ou une feuille** : refus explicite, au lieu d'un
  résultat vide trompeur.
- **Coffrage** : les contours des faces sont orientés avant l'extrusion de la lame de contact
  (contour extérieur dans un sens, trous dans l'autre, puis un essai inversé). Sans cela, un
  refus de Revit aurait fait compter toutes les faces sans déduction des contacts.

## 4 nonies. Tableau du §4 complété (0.10.0)

Les ouvrages du §4 qui avaient une règle de mapping mais aucune extraction sont maintenant
métrés :

| Ouvrage | Catégories | Méthode | Fiabilité |
|---|---|---|---|
| **Fouilles** (m³) | fondations | sous la **face inférieure réelle** de la fondation : emprise dans son propre repère (pas la boîte englobante), surlargeur de travail, talus, profondeur jusqu'au **terrain naturel** (niveau désigné dans `extraction.json` → `terrassement`), béton de propreté compris ; volume en tronc de pyramide | ⚠️ **toujours estimé** (fouilles non modélisées) ; sans niveau de terrain naturel : non calculé, signalé |
| **Béton de propreté** (m³) | fondations | face inférieure élargie du débord (A + P·d + 4d²) × épaisseur (5 cm et 5 cm par défaut) | ⚠️ estimé (convention) |
| **Enduits, peinture, revêtements de sol, étanchéité, couverture** (m²) | murs, sols, plafonds, toits | aire de chaque **matériau de finition** reconnu par son nom (`extraction.json` → `finitions`), calculée par Revit (`GetMaterialArea`, ouvertures percées), peintures posées avec l'outil « Peindre » comprises | ✅ |
| **Couverture sans matériau reconnu** (m²) | toits non béton | surface **réelle** des faces de dessus (pente incluse, pas la projection) | ✅ |
| **Toits en béton** (m³) | toits | volume par matériau, comme les dalles (toitures-terrasses → article des dalles) | ✅ |
| **Canalisations, conduits, chemins de câbles, gaines** (ml) | réseaux | longueur, **une ligne par section** (« Ø 110 mm », « 300 × 100 mm ») ; prix par section avec `"valeur": "Ø 110"` dans la bibliothèque | ✅ |
| **Appareils** (U) | sanitaires, appareillage, luminaires, équipements | comptage, **une ligne par type** | ✅ |
| **Familles génériques** (U et m³) | modèles génériques, équipements spécialisés | comptage et volume ; sans règle de mapping, ils remontent en **Non classés** (visibles), comme le prévoit le §4 | ✅ |

**Correction de la configuration livrée.** Le coefficient de foisonnement (+25 %)
s'appliquait à l'article des fouilles, ce qui le valorisait 25 % trop haut : une fouille se paie
au volume **en place**. Il est retiré. Le **volume foisonné à évacuer** apparaît désormais en
quantité dérivée de l'article 01.01 (information, non valorisée).

### Limites de la 0.10.0

- **Fouilles voisines qui se recoupent** (semelles rapprochées, semelle filante contre semelle
  isolée) : comptées deux fois. Une fouille en rigole continue doit être vérifiée à la main ;
  l'hypothèse le rappelle dans chaque ligne.
- **Fouilles en pleine masse** (sous-sol, radier général) : seul le volume sous l'emprise des
  fondations est calculé ; le terrassement général n'est pas modélisé.
- **Relevés d'étanchéité** : non comptés (périmètre × hauteur à ajouter en forfait).
- **Finitions des pièces** (paramètres « Finition des murs / du sol » des pièces) : non lues.
  Seules comptent les couches et les peintures modélisées.
- **`GetMaterialArea` sur une couche de mur** : la convention de Revit (une face de la couche)
  est à confirmer à la validation, sur un mur enduit des deux côtés.
- **Raccords et accessoires de réseaux** : non comptés (forfait ou règle à ajouter).

## 4 decies. Autotest et fichier de support (0.10.1)

Bouton **Autotest** (disponible même sans projet ouvert). En un clic, il contrôle :
- Revit et le runtime .NET (avec l'alerte d'année) ;
- les **panneaux de l'onglet DanCI**, ce qui montre si les autres extensions DanCI sont chargées ;
- la configuration, puis le moteur sur des données fictives, l'ordre des éléments étant
  inversé pour vérifier que le résultat ne change pas ;
- l'**Excel**, écrit puis relu, avec la formule du TTC comparée au moteur ;
- le **PDF** (composants installés ? fichier généré ?) ;
- les **CSV** (empreinte identique après relecture) et l'écriture du journal ;
- les **dépendances chargées**, avec leur dossier (conflit possible avec un autre add-in) ;
- l'**inventaire du projet ouvert**, en lecture seule : phases, niveaux, liens et leur état,
  nombre d'éléments par catégorie, avertissements.

Chaque contrôle est isolé : un échec n'empêche pas les suivants, et l'exception est rapportée
avec son type et sa cause. Le résultat est **un seul fichier**,
`Documents\DanCI\BOQ\DanCI-BOQ-support_<date>.zip` : rapport, journal du jour, Excel et PDF
d'essai. **C'est le fichier à envoyer pour tout diagnostic.**

## 4 undecies. Paramètres du projet, tableau de bord, page de garde futuriste (0.11.0)

Deux nouveaux boutons dans le ruban : **Tableau de bord** et **Paramètres projet**. Ils ouvrent
la fenêtre Métré & BOQ sur l'onglet correspondant.

**Paramètres du projet**, enregistrés dans `<projet>.danciboq.json` à côté du .rvt, sans
modifier le modèle :
- *Identité* : nom, objet, n°, référence du devis, indice, date, maître d'ouvrage, maître
  d'œuvre, BET, entreprise, lieu, établi / vérifié par, validité, délai, conditions de paiement,
  notes, **surface de référence** (pour le coût au m²). Un champ vide reprend les
  Informations sur le projet de Revit.
- *Devis* : devise, **TVA**, majorations (imprévus, frais généraux, bénéfice…, sur les travaux
  ou en cascade), devise secondaire et taux daté. Ces valeurs remplacent celles de
  `parametres_devis.json` pour ce projet seulement. Les décimales et la quantité valorisée
  restent celles de l'installation. Un réglage invalide est une erreur, comme dans le fichier.
- *Prix unitaires* : un tableau avec tous les articles du catalogue (PU, devise, date, source,
  décomposition facultative). On peut rechercher un article ou n'afficher que ceux sans prix.
  La bibliothèque de l'installation n'est **jamais** modifiée : les prix sont écrits dans
  `<projet>_prix.json`, ou dans la bibliothèque déjà choisie pour le projet, avec une copie
  `.bak`. Les prix par type ou par diamètre sont conservés. Aucun prix n'est proposé.
- *Page de garde* : style **Futuriste** (fond nuit, cyan et orange) ou Classique, sous-titre,
  image du projet, logo. On peut aussi **importer une page de garde faite ailleurs** (PNG ou
  JPG en A4 portrait) : elle remplace la page générée.

Seuls les paramètres **enregistrés** servent au calcul et aux exports : une saisie en cours
ne change jamais un devis sans que vous le sachiez.

**Tableau de bord de pilotage** (fenêtre, PDF page 2, feuille Excel « Tableau de bord ») :
- totaux HT et TTC (dans Excel, ce sont des formules vers la feuille BOQ) ;
- coût TTC au m², part des lignes qui ont un prix, indice de fiabilité, audit, ratio armatures / béton ;
- répartition par lot, Pareto des 10 articles qui pèsent le plus, quantités clés nettes avec
  leur part mesurée ;
- voyants avec l'action à faire, et la liste des prix à saisir.

Ces indicateurs sont calculés **uniquement** à partir du BOQ, de l'audit et du métré. La note de
santé sur 100 (prix 50, fiabilité 30, audit 20) sert au pilotage ; elle ne remplace pas la
vérification du métreur.

Le PDF commence maintenant par la page de garde, puis le tableau de bord, puis le BOQ. Les
pages du BOQ restent sur fond blanc, pour l'impression et la signature.

## 4 duodecies. Décisions DanCI et mise à jour (0.11.1)

- **Quantité valorisée : nette** (décision du 22/11/2026). Les pertes sont comprises dans les PU.
  Le PDF le précise sous le récapitulatif, et le classeur dans la feuille « Hypothèses ».
- **Licence QuestPDF Community** : DanCI a confirmé son éligibilité (voir § Licence QuestPDF).
- **Mise à jour sans perte** : avant de remplacer le dossier `config`, l'installateur le
  sauvegarde entièrement dans `%AppData%\DanCI\BOQ\sauvegardes\config_Revit<année>_<date>`.
  Il remet ensuite en place votre `logo.png` / `logo.jpg` et votre `prix_unitaires.json` s'il
  contient des prix. Les règles et les paramètres par défaut sont ceux de la nouvelle version.
  Les réglages propres à chaque projet (TVA, majorations, prix) se font désormais dans
  **Paramètres projet**, et l'installateur n'y touche pas.

## 4 terdecies. Autotest de la fenêtre (0.11.2)

La fenêtre WPF ne peut pas être affichée dans l'environnement de développement (Linux) : ses
onglets ne sont vérifiés qu'à la compilation. **Autotest** comble ce manque sur le poste de
l'utilisateur. Il crée la vraie fenêtre hors de l'écran, avec le devis d'essai et un hôte
factice : aucune demande n'atteint Revit et le modèle n'est pas touché. Ensuite, il :
- affiche chaque onglet, et chaque volet des Paramètres du projet ;
- en fait une **capture PNG** (`fenetre_*.png`, dans le zip de support) ;
- relève les **erreurs de liaison WPF** (champ mal relié, conversion impossible).

Une erreur de XAML (fenêtre qui ne s'ouvre pas) est rapportée avec son type, sa cause et sa
ligne, au lieu de bloquer l'extension.

## 4 quaterdecies. Interface entièrement futuriste, Excel au même modèle (0.12.0)

- **Fenêtre** : fond nuit sur toute la fenêtre, avec accents cyan et orange. Les barres de
  portée, de phase et de prix, les boutons (l'action principale en cyan), les listes, les champs,
  les onglets (soulignés en cyan), les tableaux (BOQ, audit, forfaits, prix), les groupes, le
  pied de devis et la fenêtre de progression suivent le même thème.
- Le thème est dans `Themes/FuturisticTheme.xaml` et se charge dans un `try/catch`. En cas
  d'échec, la fenêtre s'ouvre quand même, avec les contrôles Windows standard. Le journal et
  l'Autotest le signalent.
- **Excel** : la page de garde et le tableau de bord suivent maintenant le modèle du PDF et de la
  fenêtre.
  - Page de garde : marque, titre, sous-titre, image, cartes d'identité et encadré TTC.
  - Tableau de bord : 7 tuiles, puis lots et voyants côte à côte, puis Pareto et quantités clés
    côte à côte, et les prix à saisir. Les barres des lots sont des formules qui suivent la part
    de chaque lot.
  - Les feuilles BOQ, récapitulatif, détail, audit et hypothèses restent sur fond blanc, pour
    l'impression et la signature (comme les pages BOQ du PDF).
- Tableau de bord de la fenêtre : un voyant sans détail ne laisse plus de ligne vide, et un
  Pareto vide explique qu'il faut saisir les prix.

## 4 quindecies. Aperçu avant export (0.13.0)

Le bouton **Aperçu…** de la fenêtre se trouve à côté de « Exporter Excel / PDF ». Il ouvre une
fenêtre d'aperçu et n'écrit **rien** sur le disque.
- **Onglet PDF** : chaque page en image, du même document que celui qui sera exporté (même
  composition QuestPDF, seule la sortie change : PNG au lieu de PDF). Un zoom va de 40 à 200 %.
- **Onglet Excel** : chaque feuille du classeur, construite en mémoire par le même code que
  l'export puis relue cellule par cellule, formules calculées. Les largeurs, hauteurs,
  fusions, couleurs et le gras sont respectés.
  - Les images (logo, rendu, page importée) ne sont pas dessinées dans l'aperçu ; elles sont
    signalées et bien présentes dans le fichier.
  - Les feuilles longues sont limitées à 300 lignes, et le nombre de lignes non affichées est
    indiqué.
- **Exporter Excel / PDF** depuis l'aperçu lance l'export habituel, qui produit des fichiers
  identiques à l'aperçu.
- Si les composants PDF manquent, l'onglet PDF le dit et l'aperçu Excel reste disponible.
- L'**Autotest** ouvre aussi l'aperçu, avec le devis d'essai, et en fait des captures.

## 4 sedecies. Couleurs pour la lecture (0.13.1)

Le thème futuriste n'est plus tout bleu. Le code couleur est le même dans la fenêtre, le PDF et
le classeur (`Core/Dashboard/Palette.cs`) :
- **une couleur par lot** : 00 violet, 03 cyan, 05 vert, 06 magenta, 07 vert anis, NC rouge,
  DEM corail… On la retrouve sur le liseré et le titre des groupes du BOQ et de la saisie des
  prix, sur les barres et les codes du tableau de bord, et dans les barres Excel ;
- **statuts** : mesuré en vert, estimé en ambre, forfait en violet, manquant en rouge ; gravité
  d'audit en rouge, ambre ou bleu clair ;
- **chiffres** : quantité en blanc, PU en ambre, montant en vert ; pied de devis HT en bleu,
  majorations en violet, TVA en ambre, TTC en vert ;
- **boutons par rôle** : Analyser en cyan plein, Aperçu en violet, Exporter en vert, Écrire
  dans le modèle en orange (la seule action qui modifie le modèle), Saisir les prix en ambre ;
- **onglets** : chacun est souligné de sa couleur (tableau de bord cyan, BOQ vert, audit
  ambre, forfaits violet, validation bleu, exclus magenta, paramètres orange) ;
- **tableau de bord** : un liseré de couleur propre à chaque tuile, et des titres de panneaux
  colorés (voyants ambre, Pareto orange, quantités vert, prix à saisir rouge).

Corrigé : la liste « Portée » affichait le nom technique `DanCI.BOQ.UI.ViewModels…` au lieu
de « Modèle entier ». Le modèle de liste déroulante du thème ignorait `DisplayMemberPath`.

## 4 septdecies. Graphiques et filtres dans le tableau de bord Excel (0.14.0)

La feuille « Tableau de bord » du classeur se termine maintenant par :
- **4 graphiques Excel natifs** (de vrais graphiques, modifiables dans Excel) :
  1. montant HT par lot, en colonnes de la couleur du lot ;
  2. répartition du montant par lot, en anneau avec les pourcentages ;
  3. montant HT par article, en barres triées, de la couleur de leur lot ;
  4. montant par statut de quantité (mesuré, estimé, forfait, manquant), en anneau.
- **3 tableaux Excel filtrables** (flèche ▼ dans les en-têtes) : `T_Lots`, `T_Articles` (tous
  les articles, triés par montant, avec lot, statut et prix renseigné ou manquant) et
  `T_Statuts`.
  - Les montants sont des **formules vers la feuille BOQ**.
  - Les graphiques lisent ces tableaux et **ne montrent que les lignes visibles** : filtrer
    `T_Articles` (un lot, le statut « Estimé », les prix « Manquant »…) met le graphique des
    articles à jour.

ClosedXML ne sait pas créer de graphiques. Ils sont ajoutés après l'écriture du classeur avec
le SDK Open XML, déjà présent avec ClosedXML (`Excel/ExcelCharts.cs`). Le classeur reste un
.xlsx standard : un test le valide avec `OpenXmlValidator` et le relit avec ClosedXML.
L'aperçu avant export signale les graphiques sans les dessiner.

## 4 octodecies. Fiches Client et Entreprise, avec logos (0.15.0)

Deux nouveaux volets dans **Paramètres du projet** :
- **Client** : fiche propre au projet, enregistrée dans `.danciboq.json`. Elle contient le sigle,
  la raison sociale, l'activité, l'adresse, la ville, le pays, la personne à contacter et sa
  fonction, le téléphone, l'e-mail, le site web, le RCCM, l'Id. Nat., le NIF et le **logo**.
  - Le nom du client remplace le champ « Maître d'ouvrage ».
  - Le logo et les coordonnées apparaissent dans un encadré « CLIENT » de la page de garde
    (PDF et Excel).
- **Notre entreprise** : fiche **commune à tous les projets**, dans
  `%AppData%\DanCI\BOQ\entreprise.json`. Les mises à jour de l'extension n'y touchent pas. Elle
  contient les mêmes champs, plus la **banque / RIB**.
  - Le sigle et la raison sociale remplacent « DanCI » écrit en dur. Le logo est prioritaire
    sur `config\logo.png`, sauf logo propre au projet.
  - Les coordonnées et les **mentions légales** (RCCM, Id. Nat., NIF) figurent en pied de page
    de garde, et la banque dans les conditions de l'offre.
  - Le responsable sert de « Établi par » par défaut, et l'entreprise de « Bureau d'études ».
  - Fiche absente : valeurs DanCI par défaut.

Chaque logo a un aperçu dans la fenêtre. Un logo introuvable est signalé, et le document est
produit sans lui.

## 4 novodecies. Sept améliorations demandées par DanCI (0.16.0)

1. **Montant en toutes lettres** (`Core/Pricing/AmountInWords`) : « Arrêté le présent devis à
   la somme de : … dollars américains et … cents toutes taxes comprises ». En francs congolais :
   « … francs congolais et … centimes ».
   - Règles : soixante-dix, quatre-vingt(s), cent(s), mille invariable, million(s), et
     « un million de … ».
   - Affiché dans le PDF, le classeur (feuille BOQ) et le pied de la fenêtre.
2. **Historique des révisions** (`Core/Revisions`) : **chaque export fige une révision**, un
   instantané JSON des lignes, prix, totaux et de l'empreinte. Il est rangé dans
   `<projet>_DanCI_revisions`, à côté du projet. Le bouton « Enregistrer une révision
   maintenant » fait de même sans exporter.
   - Onglet Validation > 3 : comparer la dernière analyse à une révision.
   - Le classeur produit contient une synthèse (A, B, écart, %), les écarts par lot (avec un
     graphique) et les écarts par article (ajouté, supprimé, modifié ; cause : quantité ou
     prix ; filtrable).
4. **Liste des matériaux à approvisionner** (`Core/Materials`, `config/materiaux.json`) :
   - béton par classe : ciment, sable, gravier, eau ;
   - acier par diamètre : kg et nombre de barres de 12 m ;
   - blocs et mortier de pose, mortier d'enduit, panneaux de coffrage (avec réemplois),
     peinture ;
   - totaux, dont le ciment en sacs de 50 kg.
   Le calcul part des quantités **brutes** (pertes comprises) et chaque ligne montre son
   calcul. Les dosages sont des **hypothèses à valider**, signalées en tête de liste. Résultat :
   une feuille « Matériaux » et une page PDF.
5. **Vue 3D colorée dans Revit** (`Core/Dashboard/ModelColoring`, `Addin/Analysis/ModelColorizer`) :
   boutons Par lot, Par statut et Par prix. Ils créent ou réutilisent la vue
   « DanCI — BOQ par … ».
   - Chaque élément métré prend la couleur de son lot, de son statut ou de son prix ; le reste
     du modèle est estompé.
   - Le modèle est **modifié** (une vue et ses remplacements graphiques) : confirmation
     demandée, une transaction, annulable par Ctrl+Z. Les éléments eux-mêmes ne sont pas
     touchés.
   - Les éléments des liens ne sont pas colorés, et leur nombre est indiqué.
6. **Échéancier financier** (`Core/Planning`) : saisie dans Paramètres > Échéancier (durée,
   démarrage, période de chaque lot, avec une proposition d'enchaînement de départ).
   - Le HT de chaque lot est réparti uniformément sur sa période, et chaque mois porte sa
     part des majorations et de la TVA.
   - La somme des mois égale le TTC au centime : l'écart d'arrondi va sur le dernier mois qui
     a des travaux.
   - Résultat : une page PDF (planning des lots aux couleurs des lots, besoin TTC mois par
     mois) et une feuille Excel en formules, avec un graphique.
7. **Code QR de vérification** (QRCoder 1.6.0, licence MIT) : en bas de la page de garde et à
   côté des signatures.
   - Il contient l'émetteur, le projet, la référence, l'indice, la date, le TTC et
     l'**empreinte complète** du métré.
   - Aucun serveur : une nouvelle analyse du même modèle doit redonner la même empreinte.
8. **Modèles de devis** (`Core/Model/QuoteTemplate`, `%AppData%\DanCI\BOQ\modeles`) : enregistrer
   la saisie en cours (TVA et majorations, prix, page de garde, conditions, client — au choix)
   et l'appliquer à un autre projet en un clic.
   - Appliquer un modèle remplit la saisie, sans rien enregistrer.
   - Un prix dont l'unité ne correspond pas à l'article est ignoré et signalé.

## 4 vicies. Planche « tableau de bord » dessinée sur mesure (0.17.0)

Le tableau de bord n'est plus une grille de tuiles génériques. C'est une **planche dessinée**
(`Export/Pdf/DashboardBoard.cs`, SVG 1600 × 1000) inspirée des modèles fournis par DanCI. Le même
rendu sert dans la fenêtre (onglet Tableau de bord), dans le PDF (page 2, thème futuriste) et dans
le classeur (feuille « Synthèse visuelle »). Chaque graphique lit une donnée réelle du devis :
- **Dynamique du devis** : quatre mini-histogrammes avec leur tendance ▲▼ : TTC (historique des
  révisions), prix renseignés (par lot), part mesurée (par nature), lignes sans prix (par lot).
  Les tendances sont calculées **par rapport à la révision précédente**.
- **Voyants** : l'« empreinte » du BOQ (une barre par ligne, couleur de son statut) et les points
  à traiter.
- **Répartition par lot** : histogramme multicolore (codes de lot, parts) et tableau des lots,
  avec le plus gros lot en surbrillance.
- **Statut du montant** : anneau segmenté en relief (mesuré, estimé, forfait, sans prix), avec
  HT, TVA, majorations et coût au m².
- **Santé du devis** : jauge radiale de la note sur 100.
- **Quantités clés** : curseurs de la part mesurée et ratio acier / béton.
- **Pareto** : arcs concentriques des cinq articles les plus lourds (part en haut, cumul en
  bas), avec le pourcentage cumulé.
- **Profil d'audit** : radar des constats par rubrique (erreurs, avertissements, éléments).

La planche est rendue par le moteur PDF. Si ses composants manquent, la fenêtre revient au
tableau de bord simple et le classeur l'indique.

## 4 unvicies. Compléments du gros œuvre (0.18.0)

- **Bords de dalle** (catégorie Revit « Bords de dalle » : rives, acrotères, bandeaux) : volume de
  béton par matériau (article 03.09 en C25/30 ; 03.06 en C20/25) et coffrage, comme les autres
  éléments en béton.
- **Poteaux architecturaux** (catégorie « Poteaux ») : comptés **s'ils sont en béton** (même
  reconnaissance du béton que le reste), dans l'article des poteaux 03.01, avec leur coffrage.
- **Pieux** (fondations dont la famille ou le type correspond à `pieux.motifs`, sauf
  `pieux.exclure` : semelles sur pieux « pile cap », chevêtres, massifs…) :
  - béton (02.06) ;
  - **longueur de forage** (02.07, hauteur de l'enveloppe du pieu) ;
  - **nombre** pour le recépage des têtes (02.08) ;
  - **coffrage retiré**, car un pieu foré est coulé contre le terrain.
- **Dallages sur terre-plein** (types `coffrage.typesSurTerrePlein`, et en option les sols du
  niveau le plus bas) : **film polyane** en m² (02.10, mesuré) et **hérissonnage** en m³
  (02.09, surface × épaisseur, **ESTIMÉ** : épaisseur à valider).
- **Assemblages de charpente modélisés** (connexions structurelles Revit) : masse mesurée
  (volume des platines et boulons × 7 850 kg/m³), article 04.02. Quand ils existent,
  l'estimation en % de la masse des profilés est retirée pour ce modèle (pas de double compte).

## 4 duovicies. Second œuvre (0.19.0)

`RevitAdapter/Extraction/SecondWorkExtractor.cs`, réglages `extraction.json > secondOeuvre`.

| Ouvrage Revit | Mesure | Article |
|---|---|---|
| Garde-corps (catégorie Garde-corps) | ml, longueur du tracé (somme des segments) | 07.03, une ligne par type |
| Murs-rideaux | m², aire du mur (portes et fenêtres intégrées comprises) | 07.04, par type |
| Gouttières | ml, paramètre Longueur | 06.03, par type |
| Bordures de toit (bandeaux, rives) | ml, paramètre Longueur | 06.04, par type |
| Plafonds (faux-plafonds) | m², aire du plafond | 08.05, par type |
| Pièces : plinthes | ml = périmètre − largeur des portes qui s'ouvrent dans la pièce | 08.04 |

- Les pièces sans plinthes sont exclues par leur nom (`plinthesExclurePieces` : gaines, vides,
  terrasses, balcons…).
- Une longueur illisible est signalée, jamais inventée.
- **Non traités** :
  - les descentes d'eaux pluviales, rarement modélisées de façon homogène (tuyaux ou familles) :
    à passer en forfait ;
  - la quincaillerie et le vitrage, compris dans le prix des menuiseries.

## 4 tervicies. Terrassements généraux, raccords et CVC (0.20.0)

**Terrassements généraux** (`GeneralEarthworkExtractor`, `Core/Extraction/EarthworkBalance`,
réglages `extraction.json > terrassementsGeneraux`), quantités rattachées à leur élément :
- **Décapage de terre végétale** (01.02, m², ESTIMÉ) : sols du niveau le plus bas, élargis du
  débord (1 m par défaut).
- **Fouille en pleine masse** (01.03, m³, ESTIMÉ) : sols situés sous le terrain naturel
  (sous-sols), du terrain naturel au-dessous du sol. Il faut renseigner
  `terrassement.niveauTerrainNaturel`. Si des fouilles de fondations existent aussi, un
  avertissement signale le risque de double compte.
- **Remblai compacté** (01.04, m³), par fondation : fouille − béton de la fondation − béton de
  propreté, jamais négatif.
- **Évacuation des terres** (01.05, m³ foisonné, ESTIMÉ) : (déblai − remblai) × foisonnement
  (1,25), plus la pleine masse et, en option, la terre végétale.
- **Pieux** : ni fouille en puits ni béton de propreté, puisque le forage est l'article 02.07.

**Raccords, accessoires et CVC** (`NetworkExtractor`), comptés par type, avec la taille
calculée par Revit :

| Ouvrage | Article |
|---|---|
| Raccords de tuyauterie | 09.03 |
| Accessoires de tuyauterie (vannes, robinets) | 09.04 |
| Sprinklers | 09.05 |
| Raccords de conduits et de chemins de câbles | 10.03 |
| Appareillage de commande, courants faibles, sécurité incendie (autrefois non classés) | 10.04 |
| **Nouveau lot 12 CVC** : gaines (ml par section) | 12.01 |
| Raccords de gaines | 12.02 |
| Accessoires de gaines | 12.03 |
| Bouches et diffuseurs | 12.04 |
| Équipements CVC (autrefois non classés) | 12.05 |

## 4 quatervicies. Réglages du métré dans la fenêtre (0.20.1)

Paramètres du projet > **Réglages du métré**, enregistrés dans `.danciboq.json` (clé `metre`) :
- niveau du terrain naturel (liste des niveaux du modèle) et son décalage ;
- coefficient de foisonnement ; décapage et son épaisseur ; pleine masse ;
- épaisseur du hérisson et option « sols du niveau le plus bas » ;
- ouvrages de second œuvre à métrer ou non.

Ces réglages remplacent ceux de `extraction.json` **pour ce projet seulement**. Ils agissent à
l'extraction : après l'enregistrement, la barre d'état rappelle de relancer l'analyse.

## 4 quinvicies. Revêtement mural et lot VRD (0.21.0)

- **Correction** : une couche de **carrelage ou de faïence sur un mur** allait dans l'article
  08.03 « Revêtement de sol ». Elle va maintenant dans **08.06 Revêtement mural**. Les sols
  gardent 08.03.
- **Lot 11 VRD**, jusqu'ici vide (`extraction.json > vrd`, `Core/Extraction/VrdRules`) :
  - **sols extérieurs** reconnus par leur type (voirie, chaussée, enrobé, pavé, trottoir,
    parking, allée…) : surface (11.01, par type), béton (11.02), coffrage (11.03), armatures
    (11.04). Leurs couches de finition, leur polyane et leur hérisson ne sont **pas** comptés en
    plus ;
  - **clôtures** : garde-corps dont le type est une clôture (grillage, portail…), 11.05 en ml ;
    les autres garde-corps restent en 07.03 ;
  - **places de stationnement** (11.06), **plantations** (11.07) et **équipements de site**
    (regards, caniveaux, mobilier, 11.08), comptés par type.

## 4 sexvicies. Tableau de bord interactif rétabli (0.22.0)

- L'onglet **Tableau de bord** affiche de nouveau, par défaut, le **tableau de bord interactif**
  (thème nuit, voyant « EN DIRECT ») ; il se met à jour à chaque analyse et à chaque
  enregistrement des prix. La **planche dessinée** du PDF / Excel reste disponible par le bouton
  « ▣ Planche (aperçu du PDF) » en haut à droite.
- Tout est **cliquable** :
  - une **tuile** ouvre l'endroit concerné (montants → BOQ, prix → prix manquants, fiabilité et
    audit → onglet Audit, coût au m² → identité du projet) ;
  - un **lot** ouvre le BOQ **filtré sur ce lot** (bandeau « Filtre : lot … » et bouton
    « Afficher tous les lots ») ;
  - un **voyant** ouvre l'endroit où corriger (prix unitaires sans prix, Audit, lot NC, TVA et
    devise, identité du projet) ;
  - un **article du Pareto** ouvre le BOQ sur cet article, avec son détail du métré.
- Le bouton rond **⊙** (lots, Pareto, quantités clés) **sélectionne et zoome les éléments dans
  Revit** (lecture seule, aucune modification du modèle).

## 4 septvicies. Tableau de bord : anneau, origine des montants, prix à saisir (0.23.0)

Nouvelle rangée de trois panneaux, tous cliquables :
- **Anneau des lots** : un secteur par lot, à la couleur du lot. Au survol, le montant et la
  part s'affichent ; un clic ouvre le BOQ filtré sur ce lot.
- **Origine des montants** : barre empilée Mesuré (vert) / Estimé (ambre) / Manuel (violet).
  Un clic sur Mesuré ou Estimé ouvre l'onglet Audit, un clic sur Manuel ouvre les Forfaits.
- **Prix à saisir** : les 8 premiers articles sans prix, avec leur quantité. Un clic ouvre
  Paramètres > Prix unitaires, déjà filtré sur cet article.

Les secteurs de l'anneau sont calculés dans Core (`DonutGeometry`) et testés.

## 4 duodetricies. Diagramme du métré dans Revit, à côté de la vue 3D (0.24.0)

Nouveau bouton **Diagramme 3D** (onglet DanCI), aussi accessible depuis la fenêtre
(« ▮▮ Diagramme dans Revit »). Il ouvre un **panneau ancrable** dans l'interface de Revit, à
droite par défaut (déplaçable, détachable), qui reste ouvert pendant que vous naviguez dans la vue 3D.

- **Par lot / par statut / par prix** : une barre par groupe, aux mêmes couleurs que la vue 3D
  colorée, le BOQ, le PDF et Excel. Chaque barre indique le montant, sa part, le nombre
  d'éléments et de lignes, et les quantités cumulées par unité (m³, m², kg…).
- **Hauteur : Montant ou Éléments**. Sans prix, le nombre d'éléments est choisi automatiquement.
- **Clic sur une barre** : ses éléments sont **isolés temporairement** dans la vue active
  (comme les lunettes de Revit). **Afficher tout** annule l'isolement. **⊙** sélectionne et zoome
  les éléments, liens compris.
- **Barres 3D dans la vue (temporaire)** : le diagramme est dessiné **dans la vue 3D elle-même**,
  devant la façade sud du modèle (Y min), à la largeur du modèle, numérotées de gauche à droite
  comme dans le panneau. C'est un affichage seulement (DirectContext3D) : rien n'est écrit dans
  le modèle ni enregistré avec le projet, et les barres ne sont ni sélectionnables, ni imprimées,
  ni exportées. Les barres se mettent à jour quand vous changez de mode ou de grandeur, et après
  chaque analyse.
- **Colorer la vue 3D…** crée la vue « DanCI — BOQ par … » aux couleurs du panneau. Cette action
  modifie le modèle (une vue) : une confirmation est demandée.

Limites : un élément d'un lien RVT n'est pas isolable un par un (il reste sélectionnable par ⊙).
Les barres 3D ne portent pas de texte (DirectContext3D ne dessine pas de texte) : les numéros et
les valeurs sont dans le panneau. L'Autotest contrôle le panneau (6 captures) et son
enregistrement dans Revit.

## 4 undetricies. Couleur de fond du logiciel (0.25.0)

Nouvel onglet **Paramètres du projet > Interface** :
- **8 teintes proposées** : Nuit (par défaut), Bleu marine, Ardoise, Anthracite, Noir, Violet
  nuit, Vert forêt, Bordeaux. Un clic suffit pour essayer une teinte.
- **Couleur personnalisée** au format #RRGGBB, avec un échantillon et les boutons **Essayer**,
  **Enregistrer** et **Rétablir la nuit (défaut)**.
- Le changement s'applique **tout de suite** à la fenêtre Métré & BOQ, au panneau Diagramme, à
  l'aperçu avant export et à la barre de progression. Les panneaux, les champs, les filets et le
  dégradé du tableau de bord sont nuancés automatiquement à partir du fond choisi.
- C'est une **préférence de votre poste**, valable pour tous les projets :
  `%AppData%\DanCI\BOQ\interface.json`. Elle ne change ni le BOQ, ni le PDF, ni Excel.
- Le texte de l'interface est clair : une teinte trop claire (luminance supérieure à 6 %) est
  **refusée** avec un message, pour que le texte reste lisible. Un fichier modifié à la main avec
  une teinte claire est ignoré : le fond par défaut est alors utilisé.

## 4 duodetricies bis. Style classique (clair, comme avant) ou futuriste (0.26.0)

**Paramètres du projet > Interface > Style de l'interface** propose deux cartes, et le choix
s'applique tout de suite :
- **Futuriste** : le style sombre actuel, avec la couleur de fond au choix (0.25.0).
- **Classique** : fond clair et contrôles Windows standard, comme les premières versions. Les
  textes, montants, prix, statuts et en-têtes de lots passent en couleurs foncées pour rester
  lisibles sur fond blanc (contraste vérifié par les tests).

Dans les deux styles, le **tableau de bord** et le **panneau Diagramme** restent sombres : ce sont
des « cockpits ». Les couleurs des statuts et des lots déjà affichées s'ajustent à la prochaine
ouverture de la fenêtre. Le choix est enregistré dans `%AppData%\DanCI\BOQ\interface.json`
(clé `style`). L'Autotest capture aussi chaque onglet en style classique.

## 4 tricies. Matériaux par couche : murs, sols, toitures, plafonds composites (0.27.0)

Chaque élément composite est décomposé **couche par couche**. Pour chaque matériau de la
structure du type (enduit, bloc, isolant, plaque de plâtre, béton, chape, membrane…) :
- **surface en m²** (Element.GetMaterialArea) et **volume en m³** (Element.GetMaterialVolume),
  calculés par Revit sur la géométrie réelle de l'élément : ouvertures percées et jointures
  appliquées, épaisseur variable comprise ;
- **épaisseur**, **fonction** (Structure, Substrat, Isolation, Membrane, Lame d'air,
  Finition 1/2), numéro de la couche, niveau, type et lien.

Cas particuliers, tous signalés comme **estimés** avec leur hypothèse :
- un matériau présent dans plusieurs couches : volume réparti au prorata des épaisseurs,
  surface à parts égales ;
- une couche « par catégorie » (sans matériau) : surface de l'élément × épaisseur.

Si Revit donne une surface nulle, elle est déduite du volume ÷ épaisseur. Un élément découpé
en pièces (Parts) est signalé dans l'Audit.

Où voir les résultats :
- **Onglet « Couches »** : un récapitulatif par matériau et par fonction (surface, volume,
  épaisseurs, ouvrages, nombre d'éléments). Sélectionnez un matériau pour voir le détail de
  chaque couche de chaque élément. Un double-clic sélectionne et zoome dans Revit.
- **Excel, feuille « Matériaux par couche »** : le récapitulatif avec ses totaux, puis le détail
  filtrable ligne par ligne, la méthode étant en commentaire.

Rapport au BOQ, sans double comptage :
- la décomposition est **informative** : le béton (03.x), la maçonnerie (05.x) et les finitions
  (08.x) restent métrés par leurs propres méthodes ;
- seules les **couches isolantes** sont ajoutées au devis, dans le nouvel article
  **08.07 Isolation thermique / acoustique**, ventilé par isolant et épaisseur. Une couche est
  isolante si sa fonction est Isolation ou si le nom de son matériau correspond
  (laine, polystyrène, XPS, polyuréthane, liège…) ;
- un isolant déjà compté en finition (étanchéité, enduit) n'est pas repris.

Réglages : `config\extraction.json`, rubrique `couches` (`actif`, `isolationAuDevis`,
`motifsIsolation`).

## 4 untricies. BOQ niveau par niveau (0.28.0)

Pour chaque niveau Revit (Fondation, RDC, Étage 1, Toiture…), l'extension montre **ce qui est
modélisé à ce niveau**, classé **lot par lot** puis **article par article** :
- quantité nette mesurée, quantité du devis, PU, montant, nombre d'éléments et statut ;
- sous-total par lot et total du niveau ;
- les **matériaux des couches** modélisées à ce niveau (murs, sols, toits et plafonds
  composites : surface, volume, épaisseur).

Règle de répartition, sans création ni perte de quantité :
- chaque ligne du BOQ est répartie entre les niveaux de ses éléments **au prorata de leurs
  quantités nettes mesurées** ; la quantité du devis (coefficients compris) et le montant suivent
  la même part ;
- les arrondis au centime sont absorbés par la plus grosse part : la **somme des niveaux redonne
  exactement** chaque ligne et le total du BOQ (vérifié par les tests) ;
- les forfaits et les éléments sans niveau vont dans « (sans niveau / forfaits) ».

Les niveaux sont classés du bas vers le haut, dans l'ordre des altitudes Revit. Le niveau d'un
élément est son niveau Revit : niveau de référence, niveau de base pour un mur ou un poteau.

Où voir les résultats :
- **Onglet « Par niveau »** : la liste des niveaux avec leur montant et leurs lots. Pour le
  niveau choisi, ses articles groupés par lot et les matériaux de ses couches. Un double-clic sur
  un article sélectionne ses éléments dans Revit ; le bouton « ⊙ Voir ce niveau dans Revit »
  sélectionne tout le niveau.
- **Excel, feuille « BOQ par niveau »** : le récapitulatif **lots × niveaux** (montants HT, en
  formules), puis le détail de chaque niveau.

## 4 duotricies. Inventaire de tous les matériaux et éléments génériques (0.29.0)

**Inventaire complet.** Tous les éléments du modèle sont inventoriés, au-delà des lots : chaque
élément dont la catégorie porte des matériaux (murs, sols, toits, plafonds, poteaux, poutres,
fondations, escaliers, menuiseries, familles, mobilier, modèles génériques…). Les couches des
éléments multicouches sont comprises. Pour chaque matériau de chaque élément, Revit calcule la
surface (GetMaterialArea) et le volume (GetMaterialVolume). Cas particuliers :
- un élément sans aucun matériau est inscrit avec le volume de sa géométrie ;
- une couche « par catégorie » est estimée : surface × épaisseur.

L'inventaire est informatif : rien n'est ajouté au BOQ.

**Éléments génériques signalés, un par un :**
- tous les **modèles génériques** (catégorie entière) ;
- les **types ou familles** dont le nom contient Générique / Generic / Par défaut / Default ;
- les **matériaux** génériques (« Default Wall »…) ou « par catégorie » ;
- les éléments **sans aucun matériau**.

Où voir les résultats :
- **Onglet « Matériaux »**, avec trois sous-onglets :
  1. *Tous les matériaux modélisés* : récapitulatif par matériau (ouvrages, niveaux, surface,
     volume, éléments, état) puis ses éléments ;
  2. *Multicouches : par couche* : l'ancien onglet Couches ;
  3. *Éléments génériques* : la liste avec la raison de chaque signalement, et le bouton
     « Sélectionner tous dans Revit ».
- **Onglet Audit**, rubrique Matériaux : un constat par raison et par type, sans doublon avec
  les constats existants (sans matériau, matériau par défaut).
- **Onglet « Par niveau »** et feuille **« BOQ par niveau »** : tous les matériaux modélisés à
  chaque niveau.
- **Excel** : feuilles **« Inventaire matériaux »** (récapitulatif et détail filtrable) et
  **« Éléments génériques »**.

Réglages : `config\extraction.json`, rubrique `inventaire` (`actif`, `motifsGeneriques`,
`categoriesGeneriques`).

## 4 tertricies. Corrections : couleurs de l'interface, fond de « Par niveau » (0.29.1)

- **Paramètres > Interface** : un clic sur une teinte proposée ne faisait rien. Les boutons des
  teintes cherchaient leur commande sur l'onglet, alors que le contenu d'un onglet WPF n'est pas
  affiché dans l'onglet lui-même : la commande n'était jamais trouvée. Corrigé : un clic applique
  la teinte tout de suite. Les boutons « Essayer » et « Enregistrer » marchaient déjà.
- **Onglet « Par niveau »** : la liste des niveaux avait le fond blanc d'une liste Windows, avec
  un texte clair illisible. Chaque niveau est maintenant une carte au fond du panneau, entourée
  d'un liseré : cyan au survol, vert quand le niveau est choisi. Cela marche dans les deux styles
  et avec toutes les teintes. Les autres listes du thème futuriste ont aussi un fond sombre.

## 4 quatertricies. Matériaux par niveau en 3D et BOQ en nomenclature Revit (0.30.0)

**Panneau « Diagramme » : deux nouveaux modes.**
- **Par niveau** : une barre par niveau. La hauteur peut porter le montant, le nombre d'éléments,
  le volume ou la surface des matériaux. En 3D, chaque barre est posée **à l'altitude de son
  niveau**.
- **Matériaux** : tous les matériaux modélisés, couches comprises, pour tous les niveaux ou pour
  un niveau choisi dans la liste. La hauteur porte le volume, la surface ou le nombre d'éléments.
  En 3D :
  - pour **tous les niveaux**, une rangée de barres par niveau, posée à l'altitude du niveau
    devant la façade sud. Une même colonne et une même couleur désignent le même matériau à tous
    les étages, et toutes les rangées ont la même échelle ;
  - pour un seul niveau, une rangée à l'altitude de ce niveau.
  - La hauteur maximale tient dans le plus petit écart entre deux niveaux.
- Comme avant : un clic sur une barre isole ses éléments, ⊙ les sélectionne, et les barres 3D
  sont un simple affichage, rien n'est écrit dans le modèle.

**BOQ dans les nomenclatures du projet.** Le bouton **« ▤ Nomenclatures BOQ »** de la fenêtre
crée, ou met à jour, deux vues de nomenclature Revit : **« DanCI — BOQ »** et **« DanCI — BOQ
par niveau »**.
- Elles se trouvent dans le navigateur de projet, sous *Nomenclatures/Quantités*, et se posent
  sur une feuille comme toute nomenclature.
- Elles contiennent les lots, les articles (N°, désignation, unité, quantité, PU, montant,
  statut), les sous-totaux, les majorations, la TVA et les totaux HT et TTC, ou les mêmes
  informations niveau par niveau. Les en-têtes, les lots et les totaux sont mis en forme.
- Revit n'accepte dans le corps d'une nomenclature que des éléments du modèle. Le BOQ est donc
  écrit dans l'**en-tête** de la nomenclature ; le corps est une nomenclature de modèles
  génériques filtrée pour rester vide.
- Le tableau est un **instantané** : relancez la commande après une nouvelle analyse. Une
  nomenclature existante est mise à jour sur place et reste posée sur ses feuilles.
- Cette commande modifie le modèle (deux vues) : une confirmation est demandée, puis une seule
  transaction est faite, annulable par Ctrl+Z. En cas d'échec, rien n'est modifié et la raison
  est affichée.

## 4 quintricies. VRD : dalles d'étage exclues ; fouilles sous tous les murs (0.31.0)

**VRD : pourquoi des dalles entre niveaux y tombaient.** Un sol est classé VRD quand le nom de
son type correspond à un motif (voirie, pavé, parking, allée…). Le motif « *bitum* » attrapait
aussi des dalles d'étage et des toitures-terrasses dont le type mentionne une étanchéité au
bitume. Leur béton, leur coffrage et leurs armatures partaient alors en VRD (11.02 à 11.04), et
« voir dans Revit » sélectionnait ces dalles. Corrections :
- un sol posé **à plus de 1 m au-dessus du niveau bas** (le terrain naturel s'il est désigné,
  sinon le plus bas niveau portant des murs ou des sols) n'est **jamais** VRD, quel que soit son
  nom. Il reste en gros œuvre / finitions, et l'Audit le signale (VRD_SOL_EN_ETAGE), avec les
  éléments à sélectionner ;
- « *bitum* » est retiré des motifs VRD ;
- chaque quantité classée VRD dit pourquoi, dans le détail du métré : « Classé en VRD : le nom
  du type « … » correspond au motif « … » ».

**Fouilles en rigole sous les murs** (nouvel article **01.06**, toujours ESTIMÉ). Partout où
passent les murs du **niveau bas** (ceux qui partent du sol) :
- longueur = tracé du mur, moins une demi-largeur à chaque extrémité jointe à un autre mur
  (croisements non comptés deux fois) ;
- largeur = épaisseur du mur + 2 × 0,20 m, au minimum 0,40 m ;
- profondeur = 0,80 m sous le terrain naturel, ou sous la base du mur si le TN n'est pas
  désigné ;
- un mur posé sur une **semelle filante modélisée** n'est pas recreusé : sa fouille est déjà
  comptée avec la semelle (01.01) ;
- remblai et évacuation : on déduit le volume enterré du mur (épaisseur × profondeur), jamais le
  béton de tout le mur.

Réglages : `config\extraction.json`, rubrique `fouillesSousMurs` (`actif`, `profondeurM`,
`surlargeurParCoteM`, `largeurMinM`, `murPorteursSeulement`, `exclureSiSemelleFilante`).

## 4 sextricies. Fouilles dessinées en 3D ; VRD au niveau bas (0.32.0)

**Fouilles visibles en 3D.** Les fouilles sont calculées, pas modélisées. Elles sont maintenant
**dessinées dans les vues 3D**, à l'emplacement exact de leur tracé :
- fouilles en rigole sous murs (01.06) : un volume le long de chaque mur, de la largeur et de la
  profondeur calculées, coupé aux croisements, segment par segment pour les murs courbes ;
- fouilles sous fondations (01.01) : une fosse autour de chaque semelle, avec la surlargeur au
  fond et le talus en tête.

Couleur : terre semi-transparente, pour voir les murs et les semelles au travers.

Quand ces fouilles apparaissent :
- **BOQ filtré sur le lot 01**, par exemple par un clic sur le lot 01 du tableau de bord ;
- **une ligne de fouilles sélectionnée** dans le BOQ ;
- **clic sur la barre « Lot 01 »** du panneau Diagramme.

La case « Fouilles en 3D » du bandeau de filtre permet de les masquer. Le dessin est un simple
affichage (DirectContext3D) : rien n'est écrit dans le modèle, et il n'est ni imprimé ni exporté.
Le tracé est calculé à l'analyse et conservé avec chaque quantité (paramètre `Geo3D`, visible
dans le CSV brut). Les éléments des liens sont replacés dans les coordonnées du modèle hôte.

**VRD au niveau bas.** Dans tout le « par niveau » (onglet, feuille Excel, nomenclature « DanCI —
BOQ par niveau », diagramme 3D par niveau), le **lot 11 VRD** est rangé au **niveau bas** : le
niveau du terrain naturel s'il est désigné et présent, sinon le plus bas niveau du modèle. Les
autres lots restent au niveau Revit de leurs éléments.

## 4 septtricies. VRD : voir pourquoi, et décider (0.33.0)

- **Panneau Diagramme** : sous chaque lot, la liste des **types Revit** qu'il contient (les
  plus fréquents d'abord). Pour la VRD, chaque type est suivi du **mot-clé** qui l'a classé, par
  exemple « « Dalle parking 20 » (mot-clé *parking*) ». La liste complète apparaît au survol.
- **Paramètres du projet > Réglages du métré > VRD**, nouvelle rubrique :
  - la liste des types de sols et de garde-corps classés VRD à la dernière analyse, avec leur
    mot-clé et leur nombre d'éléments, et un bouton **« Exclure du VRD »** par type ;
  - le champ **« Types jamais VRD »** : noms exacts ou motifs avec *, séparés par « ; » ;
  - la case **« Classer en VRD d'après le nom du type »** : décochée, aucun sol ni garde-corps
    n'est classé VRD. Les stationnements, plantations et équipements de site restent en VRD par
    leur catégorie.
  - Ces réglages sont enregistrés dans le fichier du projet (`metre.vrdParNomDeType`,
    `metre.vrdTypesExclus`). Il faut enregistrer, puis relancer l'analyse.
- Rappel : un sol posé à plus de 1 m au-dessus du niveau bas n'est jamais VRD (0.31.0).

## 4 octotricies. Doublons : détection renforcée et garde-fou de l'extraction (0.34.0)

- **Correction** : les fouilles sous murs (0.31.0) pouvaient compter deux fois un membre de
  **mur empilé**, renvoyé à la fois par la collecte et par son mur parent. Il n'est plus compté
  qu'une fois.
- **Garde-fou de l'extraction** : une quantité relevée deux fois pour le même élément (même
  document, même instance de lien, même nature, unité, matériau, méthode, ouvrage, couche et
  valeur) ne peut venir que d'un élément parcouru deux fois. Le doublon est retiré du métré et
  signalé dans l'Audit, rubrique Doublons (QUANTITE_EN_DOUBLE). Deux mesures différentes d'un
  même élément sont conservées (béton et coffrage, par exemple).
- **Doublons probables dans le modèle** (nouveau constat DOUBLON_PROBABLE, rubrique Doublons) :
  deux éléments de la même catégorie dont les boîtes englobantes se recouvrent à au moins 90 %
  et ont une taille voisine (rapport des volumes ≥ 0,8). Cela détecte une dalle ou un mur
  copié-collé sur place avec un autre type. Une petite dalle dans l'emprise d'une grande, ou la
  même dalle à l'étage au-dessus, n'est pas signalée. Les doublons exacts (même type, même
  position) restent signalés en erreur (DOUBLON_POSITION), et ceux que Revit signale lui-même en
  DOUBLON_REVIT.
- **Tableau de bord** : un voyant « N doublon(s) d'éléments à vérifier » renvoie à l'onglet Audit.

## 4 novemtricies. Parcourir et sélectionner élément par élément, niveau par niveau (0.35.0)

L'onglet **« Par niveau »** gagne, sous la liste des articles, un sous-onglet **« Éléments »** :
- **tous les éléments du niveau, un par ligne** : n°, ElementId, lien, ouvrage, type, matériaux,
  articles du BOQ où il est compté, quantités nettes (par unité) et statut. Les éléments
  modélisés qui ne sont dans aucun article sont aussi listés (« hors BOQ »), grâce à
  l'inventaire ;
- **choisir un article** dans la liste du dessus limite la liste à ses éléments, et **« Tout le
  niveau »** retire ce filtre ;
- **un clic sur un élément le sélectionne et le zoome dans Revit** (case « Sélectionner dans
  Revit à chaque clic ») ;
- **◀ ▶** passent à l'élément précédent ou suivant, avec un compteur « 12 / 87 » ;
- **« Isoler l'élément »** : seul l'élément choisi reste visible dans la vue active. C'est un
  isolement temporaire, comme les lunettes de Revit ; décocher la case rend la vue normale ;
- **« ⊙ Voir »** resélectionne l'élément courant.

Les matériaux du niveau passent dans le sous-onglet voisin, « Matériaux du niveau ».

## 4 quadragies. Planification des travaux et diagramme de Gantt (0.36.0)

**Planning calculé à partir du BOQ, du niveau bas vers le niveau haut.**
- **Une tâche par lot et par niveau.** Sa durée est la somme, pour ses articles, de la quantité
  du niveau ÷ le rendement d'une équipe par jour, divisée par le nombre d'équipes du lot et
  arrondie au jour supérieur. Les durées sont ESTIMÉES et le calcul est affiché pour chaque
  tâche.
- **Enchaînements réalistes :**
  - installation de chantier → démolitions → terrassements → fondations ;
  - puis, **niveau par niveau** : gros œuvre (le niveau suivant démarre après le délai de
    décoffrage, 7 jours) → maçonnerie (3 jours après le gros œuvre du niveau) → réseaux
    (plomberie, électricité, CVC) → menuiseries et finitions (après la maçonnerie et les
    réseaux du niveau) ;
  - toiture après le gros œuvre et la maçonnerie du dernier niveau ; VRD au niveau bas, après
    la maçonnerie.
- **Une équipe ne travaille que sur un niveau à la fois** : pour un même lot, le niveau n+1
  commence après le niveau n.
- **Calendrier** : jours ouvrés (6 j/semaine par défaut), dimanches et jours fériés chômés.
  Le démarrage est la date de l'Échéancier, sinon le lundi qui suit.
- **Chemin critique** : calcul au plus tôt et au plus tard, marge de chaque tâche ; les tâches à
  marge nulle sont cerclées de rouge. Le jalon « Réception des travaux » marque la fin.
- Les lignes non classées (NC) ne sont pas planifiées, et une note le rappelle.

**Où voir le planning :**
- **Onglet « Planning »** : le Gantt, avec les sections par niveau, les durées, les dates, les
  marges, les barres à la couleur des lots et l'échelle des mois et des semaines. Le calcul de
  chaque tâche apparaît au survol.
- **PDF** : une ou plusieurs pages « Planning des travaux — diagramme de Gantt » en A4
  paysage, avec les liens de précédence et la légende.
- **Excel**, feuille **« Planning »** : le tableau des tâches (dates, durées, marges, montant,
  prédécesseurs, calcul en commentaire) et le Gantt en cellules colorées, une colonne par
  semaine.

**Hypothèses à adapter** dans `config\planning.json` : rendements par article et par unité,
équipes par lot, jours ouvrés par semaine, jours fériés, délais entre niveaux.

## 4 unquadragies. Simulation 4D dans Revit et trésorerie des travaux (0.37.0)

**Simulation 4D** : panneau « Diagramme », nouveau mode **« Planning 4D »**.
- Un **curseur de date** va du démarrage à la réception, jour ouvré par jour ouvré. Les boutons
  **◀◀ semaine / semaine ▶▶** avancent ou reculent d'une semaine, et **▶ Lecture** avance
  automatiquement, une semaine toutes les 1,3 s.
- La **vue 3D montre le bâtiment qui monte niveau par niveau**. À la date choisie, seuls les
  éléments des tâches **terminées et en cours** restent visibles, par isolement temporaire comme
  les lunettes de Revit : rien n'est écrit dans le modèle. « Afficher tout » rend la vue
  normale.
- La liste montre chaque tâche avec son état (✓ terminée, ▶ en cours, · à venir), son
  avancement en % et ses dates. Un clic isole les éléments d'une tâche, ⊙ les sélectionne.
- En tête : la date, le nombre de tâches terminées et en cours, et l'avancement en % du
  montant.
- C'est le même planning que l'onglet Planning : même date de démarrage (Échéancier), mêmes
  rendements (planning.json).

**Trésorerie des travaux** : montant HT par mois.
- Le montant de chaque tâche est réparti à parts égales sur ses jours ouvrés, puis cumulé par
  mois calendaire. La somme des mois égale le total, au centime près (vérifié par les tests).
- **Onglet Planning** : des barres pour le montant du mois et une courbe orange pour le cumul
  (courbe en S), avec le montant et le % cumulé de chaque mois.
- **Excel**, feuille Planning : un tableau Mois / Montant / Cumul / Cumul %, en formules. C'est
  la base de l'échéancier des situations de travaux.

## 4 duoquadragies. Gantt interactif (0.38.0)

Le Gantt de l'onglet **Planning** n'est plus une image figée : on peut le modifier, et le
planning se recalcule aussitôt.
- **Durée modifiable** dans la colonne « Durée » : saisir une valeur puis Entrée ou Tab. Un
  champ vide rétablit la durée calculée. Une tâche à durée imposée est marquée ✎, et la durée
  calculée reste visible au survol.
- **Glisser une barre à la souris** décale le début de la tâche, en jours ouvrés, après ses
  prédécesseurs (jamais avant). Toutes les tâches qui en dépendent suivent. Le décalage est
  affiché (+N j).
- **Un simple clic sur une barre** sélectionne et zoome les éléments de la tâche dans Revit.
- **Équipes par lot** : une liste de choix par lot, de 1 à 10 équipes ; plus d'équipes donnent
  des tâches plus courtes.
- **Zoom** de l'échelle de temps.
- **Curseur de date** : une ligne verte sur le Gantt. Le bouton « ⊙ Voir dans Revit à cette
  date » isole ce qui est construit à cette date.
- **« ↺ Réinitialiser le planning »** revient aux durées calculées, sans décalage, avec les
  équipes de planning.json.
- Les durées et les équipes sont recalculées, ainsi que le chemin critique, les marges, les
  dates, la trésorerie et la simulation 4D du panneau Diagramme.

Les modifications sont **enregistrées dans le fichier du projet** (`planning` : `durees`,
`decalages`, `equipes`) et reprises dans le PDF (Gantt, avec ✎ et les décalages) et dans Excel
(feuille Planning).

## 4 terquadragies. Planning de chantier : 4D complète, Gantt qui défile, jalons, référence, avancement (0.39.0)

**Simulation 4D complète.** Avant, seuls les éléments comptés dans un article du BOQ se
construisaient pendant la simulation. Désormais, **chaque élément modélisé** qui n'est dans
aucune tâche est rattaché à une tâche selon son niveau et sa catégorie : lot NC, modèles
génériques, familles hors BOQ, mobilier, équipements… Exemples :
- modèle générique, poteau ou dalle → gros œuvre de son niveau ;
- mur → maçonnerie ;
- porte ou fenêtre → menuiseries ;
- sanitaire → plomberie ;
- luminaire → électricité ;
- mobilier et divers → finitions du niveau ;
- site → VRD ;
- sans niveau → rattaché quand même.

Le panneau indique « dont N hors BOQ » pour chaque tâche. À la fin de la simulation, tout est
construit (vérifié par les tests).

**Le Gantt défile pendant la simulation.**
- Dans le panneau 4D, chaque tâche a un **mini-Gantt** : sa barre sur toute la durée du
  chantier, la part réalisée qui se remplit, et la ligne de date qui avance. La liste
  **défile toute seule** vers la tâche en cours.
- Le **Gantt de la fenêtre suit la même date** : la ligne verte avance et l'échelle de temps
  défile. Le curseur de la fenêtre et celui du panneau sont synchronisés dans les deux sens.

**Un vrai planning de chantier :**
- **Jalons** : fin du gros œuvre de chaque niveau, **hors d'eau** (toiture terminée),
  **hors d'air** (menuiseries posées), **réception**. Ils sont affichés en losanges violets
  dans la fenêtre, le PDF et Excel.
- **Planning de référence** : le bouton « 📌 Figer la référence » enregistre le planning actuel.
  Chaque barre montre ensuite sa position de référence (trait gris) et son **glissement**
  (« +5 j / réf. »). Le PDF et Excel donnent la fin de référence et le glissement.
- **Avancement réel** : la colonne « Réel % » se saisit par tâche. La partie réalisée de la
  barre est assombrie. À la **date d'état** (le curseur), une tâche dont l'avancement réel est
  inférieur au prévu (tolérance de 5 points) est marquée **⚠ en retard**, avec un résumé des
  retards en haut du Gantt.
- Tout est enregistré dans le fichier du projet (`planning` : `avancement`, `reference`,
  `referenceLe`) et repris dans le PDF et Excel.

## 4 quaterquadragies. BOQ par niveau, coffrage limité à l'ossature, armatures, liens du Gantt (0.40.0)

**BOQ présenté par niveau (par défaut).** Les grands chapitres sont maintenant les **niveaux**,
du plus bas au plus haut. Chaque niveau contient ses **sous-lots** (terrassement, ossature
béton, maçonnerie, plomberie, électricité, finitions…), rangés comme Revit range ses familles
par catégorie. Les éléments **sans niveau** ont leur propre chapitre.
- Chaque niveau affiche sa **cote en mètres**, par exemple « Étage 1 (+3,20 m) » ou
  « Sous-sol (−3,00 m) ». Cela évite toute confusion avec les pieds internes de Revit.
- Un article partagé entre plusieurs niveaux est réparti au prorata de ses quantités nettes,
  avec la mention « [x % de l'article] ».
- La somme des niveaux est **exactement** égale au total de l'article : dans Excel, la plus
  grosse part prend le reste.
- Le BOQ se termine par un **récapitulatif par niveau**, puis un **récapitulatif par lot**.
- Ce mode est utilisé dans la fenêtre (onglet BOQ : « Par niveau » ou « Par lot »), dans Excel
  et dans le PDF. Il se règle dans *Devis → Présentation du BOQ* (`"presentation": "niveau"`
  ou `"lot"`).

**Coffrage seulement sur l'ossature.** Les surfaces de coffrage ne sont plus calculées sur
tout le béton. Elles concernent seulement :
- les **poteaux, poutres, dalles**, rives de dalle, fondations, escaliers et toitures béton
  (`categoriesOssature`) ;
- les éléments **déclarés structurels** dans Revit : mur porteur (« Structurel » coché), sol
  structurel, famille dont le type structurel est poteau ou poutre.

Le béton non structurel n'est pas coffré. Il est compté dans le rapport (« Coffrage : béton hors
ossature »). Ce comportement se désactive dans *Réglages du métré → Coffrage et armatures du
béton* (`"ossatureSeulement": false`).

**Armatures estimées depuis le béton.** Le poids d'acier est calculé ainsi : **volume de béton ×
ratio en kg/m³**, avec un ratio par type d'ouvrage. Exemples : poteaux 150, poutres 120,
dalles 90, voiles 70, fondations 60, escaliers 90, rives de dalle 100, toitures-terrasses 90. Ces ratios se
modifient dans les réglages du métré (de 0 à 400 kg/m³) et sont enregistrés dans le projet
(`ratiosArmatures`). L'article d'armatures est toujours signalé comme **estimation par ratio**,
et non comme un métré.

**Gantt : liens et filtres.**
- **Flèches de précédence** entre la fin d'une tâche et le début de la suivante, en **rouge**
  sur le chemin critique. La case « Afficher les liens » les masque.
- **Filtres** : par niveau, par lot et « chemin critique seulement ». Les liens ne relient que
  les tâches visibles.

## 4 quinquadragies. Finitions estimées comme un BOQ réel, gros œuvre / second œuvre par niveau (0.41.0)

**Les finitions sont estimées quand la maquette ne les modélise pas.** Le calcul suit la méthode
d'un BOQ de projet réel. Chaque quantité reste rattachée à **son élément Revit** (mur, poteau,
poutre ou pièce) et à **son niveau**. Un double-clic la sélectionne dans Revit. Elle est toujours
signalée **⚠️ estimée**, avec son hypothèse.

| Article | Ouvrage | Mesure |
|---|---|---|
| 08.14 | Carrelage de sol | Surface nette de chaque pièce Revit |
| 08.04 | Plinthes en carrelage h = 10 cm | Périmètre des pièces carrelées moins les portes (ml), et surface en m² (0,10 m²/ml) |
| 08.08 | Enduit intérieur au mortier de ciment | Les 2 faces des murs intérieurs, la face intérieure des façades, les faces apparentes des poteaux et poutres en béton |
| 08.09 | Crépissage et enduit extérieur | Face extérieure des murs de façade (fonction « Extérieur » du type de mur) |
| 08.10 / 08.13 | Enduit et peinture sous plafond | Surface des pièces |
| 08.11 / 08.12 | Peinture intérieure et peinture de façade | Mêmes surfaces que l'enduit |
| 08.15 | Faïence des pièces humides | (Périmètre − portes) × 2,10 m |

Comment les surfaces sont calculées :
- Les faces des murs sont calculées par Revit (`HostObjectUtils.GetSideFaces`). Les ouvertures
  sont donc déduites.
- Pour l'ossature, une face plaquée contre un mur, un sol ou un autre élément n'est pas comptée.
  C'est contrôlé au centre de chaque face.
- Ne sont pas enduits : les murs de fondation, la face côté terre d'un mur de soutènement, les
  murs-rideaux, les bardages, les cloisons en plaques de plâtre et les clôtures.
- Les niveaux dont le nom contient « fondation » ou « TN » n'ont pas de finitions.

**Pas de double compte.**
- Un élément qui porte déjà un enduit ou une peinture **modélisés** n'a pas d'estimation pour cette
  finition.
- Un niveau dont les sols portent un revêtement modélisé n'a pas de carrelage estimé par pièce.
- Le rapport indique ce qui a été écarté (`FINITION_ESTIMEE_NON_RETENUE`).

**Sans pièces Revit**, le carrelage, les plinthes, les plafonds et la faïence **ne sont pas
estimés**. Un avertissement `PIECES_ABSENTES` le signale : aucune quantité n'est inventée.

**Réglages.** Dans *Réglages du métré → Finitions non modélisées* : activation et hauteur de
faïence. Les motifs se règlent dans `extraction.json`, rubrique « finitionsEstimees » : pièces
humides, pièces sans carrelage, types de murs sans enduit, niveaux sans finitions. Les rendements
de ces articles ont été ajoutés dans `planning.json`.

**Gros œuvre / second œuvre dans chaque niveau.** Le BOQ par niveau range les lots ainsi :
- **GROS ŒUVRE** : installation, terrassements, fondations, béton armé, charpente, maçonnerie ;
- **SECOND ŒUVRE** : toiture, menuiseries, revêtements-enduits-peinture, plomberie, électricité,
  CVC ;
- **VRD**.

Chaque corps d'état a son sous-total, dans Excel (formules) comme dans le PDF. L'en-tête de
chaque niveau dans la fenêtre donne les montants par corps d'état. Le corps d'état d'un lot peut
être imposé par `"corpsEtat"` dans `regles_mapping.json`.

## 4 sexquadragies. Planning : dates de début et de fin imposées par l'utilisateur (0.42.0)

Les dates calculées par le planning sont une **proposition**, pas une obligation. Dans le Gantt de
la fenêtre (onglet Planning), les colonnes **Début** et **Fin** se modifient pour chaque tâche.

Saisir une date :
- tapez la date au format `jj/mm/aa` (par exemple `15/03/27`, ou `15/03/2027`) ;
- validez avec **Entrée** ou **Tab** ;
- une date imposée s'affiche **en gras**, et la tâche porte « ✎ ».

**Début imposé.** Il prime sur les enchaînements. Si cette date tombe avant la fin des tâches
précédentes, elle est **conservée** mais l'incohérence est **signalée** : « ⚠ » sur la tâche,
détail dans l'info-bulle et le résumé du planning.

**Fin imposée.** La durée en découle, en jours ouvrés, dimanches et jours fériés exclus. Une fin
placée avant le début est refusée et signalée.

**Effets sur le reste du planning.**
- Les **tâches suivantes se recalent** automatiquement.
- Le chemin critique, les jalons, la trésorerie, la simulation 4D, le PDF et Excel suivent.
- **Glisser la barre** d'une tâche à dates imposées déplace ces dates, en gardant la durée.

**Revenir au calcul.** Videz la case pour revenir à la date calculée. Le bouton « Réinitialiser le
planning » efface toutes les dates imposées.

Les dates imposées sont enregistrées dans le fichier du projet : rubrique `planning`, clés
`debuts` et `fins`.

## 4 septquadragies. Studio 4D : vue 3D dédiée, bâtiment qui tourne, Gantt et liens qui défilent (0.43.0)

Le Studio 4D s'ouvre avec le bouton **🎬 Studio 4D** de l'onglet Planning. Il permet de regarder
le chantier se construire.

**Dans Revit**, une vue 3D dédiée **« DanCI — Planning 4D »** est créée une seule fois, puis
activée. Elle est en ombré avec arêtes, au niveau de détail moyen.
- Les tâches **terminées** ont leur aspect normal.
- Les tâches **en cours** sont **colorées dans la couleur de leur lot**.
- Les tâches **à venir** sont masquées. On voit donc les éléments **s'élever** niveau après
  niveau.
- Pendant la lecture, **le bâtiment tourne** : la caméra fait le tour en orbite, 25° au-dessus
  de l'horizon, de 6° par pas.
- Le cadrage reste fixe, calé sur l'emprise de tout le bâtiment, pour que l'image ne saute pas.
- Les boutons ⟲ ⟳ tournent la vue de 30°.
- À l'arrêt, vous gardez votre propre point de vue.

**Dans la fenêtre du Studio**, placée en bas de l'écran sous la vue 3D :
- la date du jour simulé en grand, le jour sur le total, et la date de réception ;
- les tâches terminées, les tâches en cours, et l'avancement en montant ;
- la **lecture** (▶ / ⏸, pas d'un jour ou d'une semaine, vitesse lente, normale ou rapide), et un
  curseur de date que l'on peut faire glisser ;
- le **Gantt complet**, qui **défile tout seul** : horizontalement avec la date, verticalement
  vers les tâches en cours ;
- les tâches en cours sont surlignées et leur barre est pleine, les tâches terminées sont cochées ✓ ;
- les **liens** de précédence des enchaînements en cours sont **animés** : des pointillés défilent
  de la tâche précédente vers la suivante. Les liens rouges indiquent le chemin critique, et les
  liens des tâches terminées s'estompent ;
- la liste des tâches en cours, avec leur pourcentage.

**Ce que le Studio modifie dans le projet.** Il ne touche que la vue « DanCI — Planning 4D » :
isolement temporaire et couleurs de cette vue. Rien n'est écrit sur les éléments.
- À la fermeture du Studio, les couleurs et l'isolement sont retirés. La vue est conservée.
- Chaque image de la simulation est une petite transaction de vue. Elle apparaît donc dans la
  liste « Annuler » de Revit.
- Les éléments des **liens RVT** ne peuvent pas être isolés un par un : ils restent visibles.

Le panneau « Diagramme » et le Gantt de la fenêtre BOQ suivent la même date. Pendant que le Studio
est ouvert, c'est lui seul qui pilote la vue 3D.

## 4 octoquadragies. Bordereau des prix unitaires dynamique, prix selon les types et matériaux du modèle (0.44.0)

**Bordereau des Prix Unitaires (BPU).** Il est disponible dans un nouvel onglet de la fenêtre,
dans une feuille Excel « Bordereau des prix (BPU) » et dans une section du PDF. Il est
**reconstruit à chaque analyse** à partir de ce qui est réellement modélisé.
- Chaque **article présent** dans le modèle est listé avec son PU en chiffres, son **PU en toutes
  lettres** et l'origine du prix.
- Sous chaque article apparaissent ses **variantes du modèle** : famille, type et matériau Revit
  réellement présents, avec leur quantité, leur nombre d'éléments et le prix qui s'y applique.
- Un **nouveau type ou matériau** modélisé apparaît tout seul à l'analyse suivante. Il prend le
  prix général de l'article, ou il est marqué **« À CHIFFRER »** s'il n'en a pas.

**Prix par type, famille ou matériau.** La bibliothèque de prix accepte un nouveau critère
`"materiau"`, en plus de `"type"`, `"famille"` et `"valeur"`. Ces critères s'appliquent
maintenant à **tous** les articles, et plus seulement aux articles ventilés par type.

Exemple :

```json
{ "code": "03.01", "pu": 180, "devise": "USD" },
{ "code": "03.01", "pu": 205, "devise": "USD", "materiau": "*C30/37*" },
{ "code": "05.03", "pu": 24,  "devise": "USD", "materiau": "*brique*", "type": "*20*" }
```

Comment le prix est choisi :
- Chaque variante prend le prix **le plus précis** qui lui correspond, c'est-à-dire celui qui a
  le plus de critères.
- Sans prix précis, elle prend le **prix général** de l'article.
- Le **PU de la ligne** est la **moyenne pondérée par les quantités**. Le détail est donné dans
  l'origine du prix, par exemple « PU pondéré selon 2 variantes : … ».
- Une variante sans aucun prix laisse la ligne **sans montant**, avec un signalement. Rien n'est
  inventé.

**Saisie dans l'onglet BPU.**
- Tapez un PU sur une ligne d'article pour fixer le prix général.
- Tapez un PU sur une ligne « – » pour fixer le prix de **cette variante**. Les noms exacts de la
  famille, du type et du matériau du modèle sont alors repris.
- Cliquez sur **« Enregistrer les prix et recalculer »**. Les prix sont écrits dans la
  bibliothèque de prix du projet, puis le BOQ est recalculé.
- Une nouvelle saisie remplace l'ancienne. Un PU vidé sur une variante la renvoie au prix général.

## 4 octoquadragies bis. Correctif du Studio 4D : la lecture ne démarrait pas (0.44.1)

**Cause.** Depuis la 0.41, les tâches de finitions contiennent des **pièces Revit** : carrelage,
plafonds, faïence. Une pièce ne peut être ni masquée ni colorée dans une vue 3D. Revit refusait
donc **toute l'image** de la simulation. Au jour 0, il fallait masquer tout le bâtiment, et cela
échouait à chaque fois. L'erreur s'affichait dans la fenêtre BOQ, pas dans le Studio.

**Corrections.**
- Seuls les éléments qu'une vue 3D sait masquer et colorer sont envoyés. Les pièces, surfaces,
  espaces et annotations sont ignorés, et leur nombre est indiqué.
- Chaque étape d'une image est protégée séparément : affichage, couleurs, rotation. Un élément
  refusé n'arrête plus l'image.
- Le Studio affiche maintenant en bas **ce que Revit a fait de chaque image**, ou pourquoi il l'a
  refusée. Exemple : « vue 3D verrouillée : rotation impossible ».
- Si Revit refuse une demande, par exemple parce qu'une commande ou un dialogue est en cours,
  le Studio n'est plus bloqué : l'image suivante repart.
- À l'ouverture de la vue « DanCI — Planning 4D », une seconde image est envoyée automatiquement
  pour la cadrer.

## 4 octoquadragies ter. Studio 4D : zoom stable pendant la rotation (0.44.2)

**Avant.** Le zoom était recalculé à chaque image sur la boîte englobante du bâtiment. Vue de
biais, cette boîte change de taille à l'écran selon l'angle. Pendant la rotation, le zoom
sautait donc d'une image à l'autre.

**Maintenant, le cadrage est constant pendant toute la rotation.**
- Le cadre est un carré posé dans le plan de l'écran, centré sur le bâtiment.
- Son côté vaut le diamètre de la sphère qui englobe le bâtiment, plus 15 % de marge.
- Le bâtiment entier reste visible à tous les angles, toujours à la même taille.
- On voit donc bien le bâtiment tourner et s'élever.

Un test vérifie ce comportement sur un tour complet (`Sim4DCamera`).

**Éléments éloignés.** Quelques éléments très éloignés, comme la topographie, des éléments de
site ou un élément égaré, ne gonflent plus le cadrage. 2 % des extrêmes de chaque côté sont
écartés quand il y a au moins 50 éléments.

## 4 octoquadragies quater. Studio 4D : simulation plus rapide, cadence régulière (0.44.3)

**Vitesses.** Cinq vitesses sont proposées : 1, 2, **4 (par défaut)**, 6 images par seconde, et
« maximale », au rythme de Revit. Avant, le Studio allait de 1 image toutes les 2 secondes à
2 images par seconde.

**Pas d'avancement.** Chaque image fait avancer le chantier de 1, 2 (par défaut) ou 3 jours,
ou de 1 ou 2 semaines.
- Un petit pas donne une construction plus fluide.
- Un grand pas parcourt le chantier plus vite.

**Une cadence régulière.**
- Chaque image **attend que Revit ait dessiné la précédente**, avec au plus 3 secondes
  d'attente. Aucune image n'est sautée et tous les pas sont égaux, même sur un modèle lourd.
- Sur un modèle lourd, c'est donc Revit qui impose le rythme, au lieu d'avancer par à-coups.
- La **cadence réelle** s'affiche en bas du Studio, en images par seconde, avec le temps de
  dessin de Revit.

**Rotation régulière.** Le bâtiment tourne par petits angles : 2,5° à 6° par image selon la
vitesse. Plus la cadence est rapide, plus le mouvement est fin.

**Images plus légères pour Revit.** Le tri des éléments affichables et la recherche du motif
plein ne sont plus refaits à chaque image : ils sont calculés une fois par vue.

## 4 octoquadragies quinquies. Studio 4D : le bâtiment remplit l'écran (0.44.4)

**Cadrage serré, toujours fixe.** Le cadre suit maintenant la vraie silhouette du bâtiment, et
non plus la sphère qui l'entoure, qui était trop large.
- Largeur du cadre : la diagonale en plan, c'est-à-dire la plus grande largeur visible.
- Hauteur du cadre : la plus grande hauteur apparente sur un tour complet.
- Marge : 6 %.

Résultat : à l'angle le plus large, le bâtiment occupe presque tout l'écran. Il ne déborde à aucun
angle, et le zoom reste fixe pendant la rotation. Un test le vérifie sur un tour complet : les
8 coins restent dans le cadre et le remplissage dépasse 90 %.

**Fenêtre du Studio plus discrète.**
- Sa hauteur passe de 560 à 340 px.
- Le bouton « ▾ Masquer le Gantt » ne laisse qu'un bandeau compact, collé au bas de l'écran.
  La vue 3D de Revit occupe alors presque tout l'écran.
- « ▴ Afficher le Gantt » le fait revenir.

## 4 octoquadragies sexies. Studio 4D : correctifs de génération (0.44.5)

Depuis la 0.44.3, la simulation pouvait mal fonctionner. Quatre causes ont été corrigées.

1. **Éléments exclus à tort.** Le tri des éléments affichables était gardé en mémoire alors qu'il
   pouvait avoir été calculé sur une vue encore isolée par une lecture précédente. Des éléments
   masqués à ce moment-là restaient alors exclus, et le bâtiment ne se construisait plus.
   - Le tri est maintenant fait *après* la sortie du mode temporaire, sur la vue entière.
   - Il est recalculé dès que la liste des éléments du planning change.
2. **Saccades de 3 secondes.** Une demande refusée par Revit laissait le Studio attendre 3 s.
   - Le Studio est maintenant libéré immédiatement.
   - L'attente maximale passe à 1,5 s.
3. **Revit saturé.** Un petit temps libre est laissé à Revit entre deux images : au moins 40 ms,
   ou 35 % du temps de dessin. Les boutons, la souris et le curseur restent réactifs.
4. **Travail inutile à chaque image.** Pendant le Studio, le panneau « Diagramme » ne reconstruit
   plus sa liste de tâches à chaque image. Il se remet à jour à la fermeture du Studio.

## 4 noviesquadragies. Studio 4D : construction progressive, mur par mur et rang par rang (0.45.0)

**Avant**, dès qu'une tâche démarrait, tous ses éléments apparaissaient d'un coup. Sur un
bâtiment d'un seul niveau, la tâche « Maçonnerie RDC » faisait surgir tous les murs le premier
jour.

**Maintenant**, pour chaque tâche en cours :

1. **Les éléments suivent l'ordre du chantier.**
   - Ils sont groupés du bas vers le haut, par tranches de 1,50 m de cote.
   - Dans chaque tranche, l'ordre est le suivant : fondations, puis poteaux et murs, puis
     poutres, puis dalles et escaliers, puis toiture, puis le reste.
   - Chaque groupe reçoit une part de la durée de la tâche, proportionnelle à son nombre
     d'éléments.
   - Les éléments d'un même groupe montent ensemble, comme des maçons qui lèvent tous les murs
     d'un niveau en même temps.
2. **Chaque élément se construit petit à petit**, en dessin 3D dans la couleur de son lot.
   - **Mur** : il monte **assise par assise**, avec des rangs de 20 cm et des joints visibles.
     La dernière assise se pose **le long du mur, brique après brique**.
   - **Poteau** : il monte.
   - **Élément plat** (dalle, poutre basse, rive) : il se coule d'un bout à l'autre, dans sa plus
     grande longueur.
   - Quand l'élément est fini, le **vrai élément Revit** apparaît, avec ses ouvertures et ses
     couches.

**Ce que le Studio ne modifie pas.** Les formes en construction sont simplifiées : tracé du mur ×
épaisseur, ou boîte de l'élément. Elles sont dessinées sans rien écrire dans le modèle, et
retirées à la fermeture du Studio.

**Pas par défaut.** Il passe à **1 jour par image**, pour voir les murs monter rang par rang.

**Vérifications.** Trois tests couvrent ce comportement :
- assises complètes, puis assise partielle le long du mur ;
- dalle coulée en longueur et poteau qui monte ;
- ordre du chantier dans une tâche, et murs d'un même niveau qui montent ensemble.

## 4 noviesquadragies bis. Studio 4D : vitesse élevée sans aucun mur qui surgit (0.45.1)

Deux situations faisaient encore surgir des murs entiers d'un coup. Elles sont corrigées.

1. **Tâche plus courte que le pas de lecture.** Par exemple, une tâche de 2 jours lue avec un pas
   d'une semaine passait directement de « pas commencée » à « finie » entre deux images.
   - L'avancement **affiché** de chaque tâche suit maintenant l'avancement réel, mais il ne monte
     jamais de plus de **1/12 par image** pendant la lecture.
   - Une tâche met donc toujours au moins 12 images à se construire, quelle que soit la vitesse.
   - Si la date de lecture va plus vite, la 3D rattrape en douceur. À la fin du planning, la
     lecture continue jusqu'à ce que tout soit monté.
2. **Petits groupes dans une tâche**, par exemple 2 murs sur 40. Ils ne recevaient qu'une petite
   part de la durée de la tâche.
   - Chaque groupe (tranche de cote × catégorie) dure maintenant au moins **40 % de la tâche**.
   - Les groupes **se chevauchent**, toujours dans l'ordre du chantier.

**Ce qui est déjà construit n'est pas touché.** En recul, ou quand la date est déplacée à la
main, l'affichage se recale directement sur la date, sans animation.

**Vérifications.** Des tests couvrent ces deux comportements :
- chaque groupe dure au moins 40 % de la tâche ;
- une tâche finie d'un coup se construit quand même en 12 images ;
- l'affichage se recale directement en recul.

## 4 quinquagies. Assemblages de charpente métallique reconnus dans le modèle (0.46.0)

**Avant**, les assemblages n'étaient qu'**estimés**, à 10 % de la masse des profilés.
**Maintenant**, l'extraction **reconnaît les assemblages modélisés** dans la maquette.

### Ce qui est reconnu

1. **Assemblages acier Revit** : onglet Acier, catégorie « Assemblages structurels ».
   - Ils sont comptés **par type**, en unités.
   - Leur masse est mesurée sur leur géométrie : volume × 7 850 kg/m³.
   - Les profilés qu'ils relient sont mémorisés.
2. **Pièces d'assemblage** :
   - **pesées** : platines, profilés d'assemblage, autres pièces ;
   - **comptées par type** : boulons, tiges d'ancrage, goujons ;
   - **comptées** : soudures.
3. **Familles d'assemblage reconnues par leur nom**, de famille ou de type : platine, gousset,
   jarret, éclisse, raidisseur, pied de poteau, platine d'about, boulon, tige d'ancrage, et les
   équivalents anglais.
   - Elles sont cherchées dans les catégories Assemblages structurels, Modèles génériques,
     Ossature, Poteaux, Raidisseurs et Équipements spécialisés.
   - Un gousset modélisé comme une ossature acier n'est **plus compté une seconde fois** comme
     profilé.

### Nouveaux articles

| Article | Contenu | Unité |
|---|---|---|
| **04.03** | Assemblage de charpente modélisé, une ligne par type | U |
| **04.04** | Boulonnerie et ancrages modélisés, une ligne par type | U |
| **04.02** | Masse des assemblages : modélisés, ou estimés en % | kg |

### Pas de double compte

Quand des assemblages sont modélisés, l'estimation « % de la masse » est **retirée** :
- pour les profilés reliés à un assemblage acier Revit ;
- ou pour tout le document, si les assemblages modélisés n'indiquent pas leurs profilés, comme
  les familles et les platines.

Le rapport le signale avec le code `ASSEMBLAGES_MODELISES`. L'option
`garderEstimationSiModelises` garde l'estimation.

Un assemblage « générique » sans détail (simple symbole) est compté, mais sa masse est marquée
**manquante** : rien n'est inventé.

### Réglages

Dans `extraction.json`, rubrique `acier` :
- `assemblagesModelises` ;
- `motifsAssemblages` ;
- `categoriesAssemblages` ;
- `garderEstimationSiModelises`.

## 4 quinquagies bis. Relecture générale : deux correctifs (0.46.1)

**Contrôles passés.**
- Compilation sans avertissement pour Revit 2025, 2026 et 2027.
- 384 tests verts.
- Configuration cohérente : aucune règle ne pointe vers un article inconnu, aucun ordre n'est en
  double, aucun article n'est sans règle, et tous les fichiers JSON se lisent.

**Correctif 1 — Studio 4D : un élément déjà construit ne disparaît plus.**
- Le problème : depuis les finitions estimées (0.41), un mur appartient à plusieurs tâches, la
  maçonnerie puis l'enduit et la peinture. Quand la tâche d'enduit démarrait, le mur était masqué
  puis remontait assise par assise.
- La correction : un élément n'est **construit qu'une fois**, par la première tâche qui le
  contient. Les tâches suivantes ne font que le **colorer**, une fois qu'il est debout.
- Cette logique a été déplacée dans le Core (`Build4DState`) et un test la vérifie.

**Correctif 2 — Assemblages : pas de double compte d'un élément en béton.**
- Le problème : un élément déclaré en béton (ou en bois, en maçonnerie…) dont le nom contient
  « pied de poteau » ou « about » aurait été compté aussi comme assemblage acier.
- La correction : la reconnaissance par le nom ignore maintenant les éléments déclarés dans un
  autre matériau que l'acier.

## 4 unquinquagies. Touche graphique : PDF, Excel, Studio 4D (0.47.0)

**PDF du BOQ et du bordereau des prix.**
- **Bandeaux de niveau** : fond nuit avec un filet cyan à gauche, et la **cote du niveau dans une
  étiquette** (par exemple « −1,50 m »).
- **Bandeaux de corps d'état** (GROS ŒUVRE, SECOND ŒUVRE) : filet bleu à gauche et lettres
  espacées.
- **En-têtes de lot** : **pastille de la couleur du lot**, la même que dans la fenêtre, le Gantt
  et le Studio 4D, avec un filet de cette couleur sous l'en-tête.
- **Lignes alternées** (zébrage léger) : on suit une ligne d'un coup d'œil. Les codes sont en gris
  et les montants en demi-gras.
- **Sous-totaux** : montant **encadré**. Ceux de lot sont discrets, ceux de corps d'état sont
  marqués.
- **Total de niveau** : bandeau nuit, avec le montant en cyan.
- Bordereau des prix : même présentation, et « À CHIFFRER » en rouge.

**Excel.** La feuille BOQ par niveau reprend la même présentation : pastille de couleur du lot,
zébrage, total de niveau sur fond nuit.

**Correctif.** Le bandeau rouge affichait « 0 ligne(s) sans prix » alors qu'aucune ligne n'en
manquait. Il indique maintenant le vrai motif : le nombre de lignes sans prix s'il y en a,
sinon « devis incomplet, voir l'audit ».

**Studio 4D.**
- Les indicateurs (terminées, en cours, avancement) deviennent des **cartes**, avec un filet de
  couleur en haut.
- La barre d'avancement passe en **dégradé** du vert au cyan.
- La date est mise en valeur par un léger halo.

## 4 unquinquagies bis. Planche du tableau de bord : chevauchements corrigés, pleine page (0.47.1)

**Chevauchements corrigés.**
- **Bandeau « Dynamique du devis »** : les mini-graphiques débordaient sur le titre suivant. Par
  exemple, les barres jaunes de « Prix » recouvraient le mot « Mesuré ». Les barres sont
  maintenant plus fines et restent dans leur colonne.
- **Répartition par lot** : le message « aucun montant » passe sous les barres au lieu d'être
  écrit dessus.
- **Voyants** : le libellé est plus long (30 caractères), donc moins souvent coupé.

**PDF.** La planche reste **vectorielle**, nette à tout zoom. Le fond dégradé couvre maintenant
**toute la page A4 paysage** : plus de bande sombre en haut et en bas.

**Fenêtre.** La vue « Planche » est rendue 1,5 fois plus nette, en 2400 × 1500 pixels.

## 4 unquinquagies ter. Thème de la fenêtre : finition professionnelle (0.47.2)

Ces retouches concernent uniquement le style futuriste. Le style classique reste inchangé.

**Tableaux** : BOQ, prix, bordereau, audit, matériaux…
- Lignes horizontales seules, plus discrètes. Les lignes verticales sont retirées.
- Hauteur de ligne d'au moins 24 px, avec une marge intérieure dans les cellules (6 × 3 px).
- La ligne survolée est **mise en surbrillance**.
- En-têtes de colonnes plus discrets : texte atténué en 11 px, plus d'espace, filet cyan affiné.

**Onglets**
- Coins supérieurs arrondis et un peu plus d'espace.
- Au survol, léger fond et filet.

**Cadres de groupe** (réglages, paramètres)
- Filet cyan vertical devant le titre.
- Coins plus arrondis.

**Info-bulles** : plus de marge intérieure, et une largeur limitée pour qu'elles restent lisibles.

**Boutons** : coins un peu plus arrondis, hauteur légèrement augmentée.

## 4 unquinquagies quater. Studio 4D : plus aucun élément qui surgit (0.47.3)

**Le problème.** Sur un vrai projet, des murs et d'autres éléments surgissaient encore d'un coup.

**Les causes**, que les tests ne voyaient pas :
1. **Deux montées par pas.** Chaque pas de lecture produisait deux images : la date, puis la
   position du curseur. La limite de montée par image était donc appliquée deux fois.
2. **Images sautées par Revit.** Quand une image en remplaçait une autre encore en attente, le
   Studio était libéré tout de suite et envoyait la suivante. Revit ne dessinait alors qu'une
   image sur plusieurs, et un mur passait de rien à presque fini entre deux images affichées.
   Sur un modèle lourd, l'attente maximale de 1,5 s produisait le même effet.

**Les corrections :**
- **Une seule montée par pas.** Un événement en double pour la même date ne fait plus avancer la
  construction (modes Avance / Maintien / Recalage, testés).
- **Le Studio attend vraiment que Revit ait dessiné l'image**, jusqu'à 10 s sur un modèle lourd.
  Aucune image n'est sautée.
- **Montée plus fine.** Une tâche se construit en au moins **16 images** (au lieu de 12).
- **Élément sans forme connue** (pas de boîte englobante) : il apparaît **à la fin** de sa tâche,
  et non plus au début.

## 4 unquinquagies quinquies. Studio 4D : lecture rapide, construction graduelle (0.47.4)

**Objectif.** La lecture doit être **rapide**, et chaque élément doit monter **graduellement**.

**Ce qui ralentissait.** Chaque image refaisait toute la mise à jour de la vue Revit dans une
transaction : isolement de tous les éléments, couleurs et rotation. C'était le cas même quand
seule une assise de mur avait monté.

**Images légères et images complètes.**
- **Image légère**, la plupart du temps : seules les formes en construction (assises, coulage) sont
  redessinées, sans transaction. C'est très rapide.
- **Image complète**, seulement quand quelque chose change dans la vue Revit :
  - un élément vient d'être fini et le vrai élément apparaît ;
  - une couleur de tâche change ;
  - la vue tourne : seule l'orientation est alors modifiée ;
  - le planning change.
- **Cadrage** : il n'est refait qu'à la rotation, ou à l'ouverture de la vue.
- La ligne d'état indique « (image légère) » quand c'est le cas.

**Vitesse.** Nouvelle vitesse « Ultra rapide (8 images / s) ». La montée graduelle reste
garantie : au moins 16 images par tâche, et aucune image n'est sautée.

## 4 unquinquagies sexies. Studio 4D : fin de simulation sur la vue de face, en douceur (0.47.5)

**La simulation se termine toujours sur la vue de face.** Il s'agit de la face **« Avant » du
ViewCube** : la caméra est au sud, à l'horizontale, et regarde vers le nord.

**Le mouvement.** Quand tout est construit, la caméra se pose en **24 images** :
- elle finit sa rotation par le **chemin le plus court**, au plus un demi-tour ;
- elle redescend de 25° à 0° au-dessus de l'horizon ;
- elle suit une **courbe douce**, avec un départ et une arrivée ralentis ;
- le cadrage s'ajuste pour que la façade remplisse l'écran.

**Quand l'atterrissage se produit.**
- À la fin de la lecture, que la rotation soit activée ou non.
- Avec le bouton ⏭, qui fait le même atterrissage.
- Une nouvelle lecture repart en vue plongeante.

**Vérification.** Un test couvre plusieurs angles de départ : la caméra arrive toujours face
Avant et à l'horizontale, par le chemin le plus court, sans saut de plus de 12° par image.

## 4 duoquinquagies. Studio 4D façon SYNCHRO : contexte, couleurs d'état, courbe en S, vidéo (0.48.0)

Ces évolutions s'inspirent des vidéos 4D de type SYNCHRO.

**Le contexte reste visible.**
- Seuls les éléments du planning **pas encore construits** sont masqués.
- Le terrain, les bâtiments voisins, une grue modélisée et les éléments hors planning restent à
  l'écran, comme dans une vraie vidéo de chantier.
- Les liens RVT qui portent des éléments du planning restent masqués : leurs éléments ne peuvent
  pas être masqués un par un.

**Couleurs d'état (par défaut).**
- Ce qui se construit est en **jaune**.
- Ce qui est fini prend sa **couleur réelle**.
- La case « Couleurs d'état » décochée revient à la couleur du lot.

**Courbe en S et histogramme**, à droite du Gantt du Studio :
- **courbe en S** du montant cumulé prévu, avec la partie réalisée en cyan, le curseur de date et
  le cumul en montant et en % ;
- **montant par semaine** : semaines passées en cyan, semaine en cours en jaune.
- Ces données sont calculées par `WorkPlan.WeeklyAmounts`. Un test vérifie que la somme des
  semaines est égale au total et que le cumul est croissant jusqu'à 100 %.

**Enregistrer la vidéo** (bouton ⏺) :
- La simulation repart du début et chaque image de la vue 3D est capturée.
- La **date est incrustée en grand** en bas à gauche, avec le nom du projet et une barre
  d'avancement en haut.
- L'enregistrement s'arrête de lui-même à la fin, sur la vue de face.
- Le fichier est une **vidéo AVI (Motion JPEG)** sans dépendance externe, lisible par VLC, le
  Lecteur Windows Media et PowerPoint.
- L'écrivain AVI est vérifié par un test, et le fichier produit est validé par ffprobe et
  ffmpeg : codec mjpeg, cadence et nombre d'images exacts, décodage sans erreur.
- **Capture** : la fenêtre de la vue est copiée, même si une autre fenêtre la recouvre. Si
  Windows ne le permet pas, c'est l'écran qui est copié : gardez alors la vue 3D dégagée.

## 4 duoquinquagies bis. Studio 4D : croissance garantie, hauteur par hauteur (0.48.1)

**Défaut corrigé : dessin vide sur les gros modèles.** Le dessin 3D des éléments en construction
numérotait ses sommets sur 16 bits, soit 65 535 sommets au plus.
- Quand beaucoup de murs montent ensemble, par exemple 200 murs de 15 assises, la limite était
  dépassée et le dessin devenait faux ou vide.
- On ne voyait alors que le vrai mur, une fois terminé, et il surgissait d'un coup.
- Le dessin est maintenant découpé en tampons de 2 700 volumes au plus : il reste juste quelle
  que soit la taille du modèle.

**Profil « actif » à la façon de SYNCHRO.** Dès qu'un élément commence à se construire :
- son vrai volume apparaît en **fantôme**, très transparent (85 %) et en demi-teinte ;
- les assises opaques le remplissent de bas en haut ;
- une fois l'élément fini, le vrai élément s'affiche normalement.

Même si le dessin 3D échouait, plus rien ne surgit de nulle part : on voit le fantôme apparaître,
puis l'élément se remplir.

## 4 duoquinquagies ter. Studio 4D : le bon lot construit chaque élément, rangs de 20 cm, fouilles creusées (0.48.2)

**Le symptôme.** Pendant environ 40 jours, rien n'apparaissait. Puis un mur entier surgissait.

**La cause.** Un mur appartient à plusieurs tâches :
- les fouilles sous le mur (lot 01), qui sont mesurées *sur* le mur ;
- la maçonnerie (lot 05) ;
- l'enduit (lot 08).

La construction de l'élément était confiée à la *première* tâche, c'est-à-dire au terrassement.
Tous les murs « montaient » donc pendant le terrassement. Ce dessin échouait sur un gros modèle
(défaut corrigé en 0.48.1), et à la fin du terrassement les murs apparaissaient entiers.

**Corrections.**
- **Le bon lot construit l'élément** : c'est la première tâche d'un lot *constructeur*
  (fondations, béton armé, charpente, maçonnerie, toiture, menuiseries, réseaux). Le
  terrassement, les finitions et les démolitions ne construisent jamais les éléments qu'ils
  mesurent.
- **Tout élément monte par rangs de 20 cm** : murs, poteaux, voiles, équipements. Le dernier
  rang se pose le long de l'élément. Les éléments plats, comme les dalles, se coulent d'un bout
  à l'autre.
- **Les fouilles se creusent à l'écran** pendant le terrassement : les fouilles calculées
  apparaissent d'un côté du chantier vers l'autre, en terre semi-transparente. Elles restent
  ouvertes jusqu'à la fin des fondations, puis disparaissent, comme au remblai.
- **Rotation plus rapide et réglable** : « lente », « normale » ou « rapide ». Elle est
  indépendante de la vitesse de construction.

**Vérification.** Un test couvre ce cas : un mur présent dans les fouilles, la maçonnerie et
l'enduit est construit par la maçonnerie. À la fin du terrassement, aucun mur n'apparaît. Un
poteau monte par rangs de 20 cm.

## 4 duoquinquagies quater. Studio 4D : rangs de 20 cm en volumes réels, fin de face en perspective (0.48.3)

### Rangs de 20 cm en volumes réels (option par défaut)

Chaque élément en construction reçoit un **volume temporaire** : un modèle générique
« DanCI 4D (temporaire) », créé par DirectShape.
- Ce volume monte **rang par rang de 20 cm** à chaque image, dans la couleur de la tâche.
- Revit l'affiche comme n'importe quel élément, donc **à coup sûr, même pendant la rotation**.
- Il est **supprimé** dès que le vrai élément est fini.
- Tous les volumes temporaires restants sont effacés à la fermeture du Studio.
- Un volume n'est remis à jour que s'il a monté depuis l'image précédente.

La case « Rangs en volumes réels » décochée revient au dessin superposé, plus rapide, mais qui ne
s'affiche pas sur toutes les configurations.

### Fin sur la vue de face, en perspective

- La caméra se pose sur la face **Avant** du ViewCube, **légèrement au-dessus de l'horizon
  (10°)**.
- La vue **bascule en perspective**, puis se cadre sur tout le bâtiment.
- Une nouvelle lecture repart en vue isométrique, plongeante.

## 4 duoquinquagies quinquies. Studio 4D : un rang de 20 cm par image, plus de contour qui surgit (0.48.4)

**Les deux causes du symptôme « les murs et poteaux surgissent ».**
1. **Le fantôme de la 0.48.1.** Il faisait apparaître d'un coup le contour complet de
   l'élément : en mode « ombré avec arêtes », les arêtes ne deviennent pas transparentes. À l'œil,
   le mur entier surgissait, même si les rangs montaient à l'intérieur.
   - Il est **supprimé en mode « volumes réels »**, le mode par défaut. Seuls les rangs montent.
   - Il ne sert plus qu'en mode « dessin superposé ».
2. **Des paliers trop gros.** Un élément se construisait en environ 6 images, soit 40 à 60 cm par
   image pour un mur de 3 m.
   - Une tâche s'affiche maintenant en **au moins 40 images**.
   - Chaque élément dure au moins 40 % de sa tâche, soit environ **16 images par élément**.
   - Le mur monte ainsi **d'environ un rang de 20 cm par image**.

**Vérification.** Un test couvre le pire cas : une tâche finie d'un coup entre deux images.
- Le mur ne gagne jamais plus de 30 cm entre deux images, ce qui couvre un rang de 20 cm avec une
  marge de 50 %.
- Il monte en au moins 30 images.

## 4 duoquinquagies sexies. Studio 4D : LA cause des éléments qui surgissaient (0.48.5)

**La cause.** Depuis Revit 2024, `BuiltInCategory` est une énumération sur **64 bits**.
- La fonction qui calcule la forme d'un élément pour sa montée progressive vérifiait la catégorie
  avec `Enum.IsDefined(typeof(BuiltInCategory), (int)id)`.
- Le type passé (32 bits) ne correspond plus à celui de l'énumération : la vérification lève une
  exception.
- Cette exception était rattrapée en silence : **aucun élément n'avait de forme**.
- Ni les rangs dessinés (0.45 à 0.48.2), ni les volumes réels (0.48.3) ne pouvaient donc
  s'afficher. Les éléments restaient masqués jusqu'à la fin de leur tâche, puis apparaissaient
  entiers.
- Les tests ne pouvaient pas le voir : ils tournent sans Revit.

**La correction.**
- La catégorie est convertie dans son vrai type :
  `var bic = (BuiltInCategory)id; Enum.IsDefined(typeof(BuiltInCategory), bic)`.
- Une catégorie inconnue ne bloque plus le calcul de la forme.
- Une forme illisible est désormais **signalée** dans la ligne d'état du Studio et dans le
  journal, au lieu d'être ignorée.

**Preuve.**
- La cause a été reproduite avec une énumération sur 64 bits : l'ancien code lève
  `ArgumentException`, et le nouveau reconnaît `OST_Walls`. Le type 64 bits a été vérifié dans
  `RevitAPI.dll` de 2025 et 2027.
- Une lecture complète d'un vrai planning, image par image, a aussi été vérifiée par un test :
  aucun élément n'apparaît sans être passé par des rangs.

## 4 duoquinquagies septies. Studio 4D : rapide sur un gros modèle (0.48.6)

**Dessin superposé par défaut.**
- Avant la 0.48.5, aucun élément n'avait de forme : le dessin superposé et les volumes réels
  échouaient tous les deux. La cause est corrigée, et le dessin superposé fonctionne.
- Les rangs de 20 cm sont donc **dessinés par-dessus la vue**, sans opération sur la vue Revit. La
  plupart des images restent **légères**.
- Les **volumes réels** restent disponibles avec la case « Rangs en volumes réels ». Ils sont plus
  lents sur un gros modèle.

**Éléments finis révélés par paquets.**
- Avant, chaque élément terminé provoquait une opération sur la vue : masquage et couleurs. Sur un
  gros modèle, c'était à presque chaque image.
- Les éléments finis sont maintenant révélés **par paquets, toutes les 8 images**.
- En attendant, ils restent dessinés **à pleine hauteur** dans leur couleur. Rien ne disparaît,
  rien ne surgit.
- Un recul ou un déplacement de la date à la main s'applique tout de suite.

**Couleurs.** Elles ne sont recalculées que pour les éléments réellement affichés.

## 4 duoquinquagies octies. Studio 4D : rotation en degrés par seconde, réglage de montée, liens allégés (0.48.7)

**Rotation à vitesse constante.** Elle est maintenant en **degrés par seconde** : lente 10°/s,
normale 20°/s, rapide 40°/s, très rapide 60°/s.
- Elle garde sa vitesse **même si Revit dessine lentement**.
- Avant, elle avançait d'un angle fixe par image : sur un gros modèle, la rotation « rapide »
  restait lente.

**Réglage « Montée ».**
- **Fine** : 40 images par tâche, soit un rang de 20 cm par image.
- **Normale** (par défaut) : 20 images par tâche.
- **Rapide** : 10 images par tâche.

La montée reste toujours progressive. Le pas par défaut passe à **2 jours par image**.

**Moins de travail pour Revit.** La fenêtre du Studio tourne dans Revit lui-même : tout ce
qu'elle anime ralentit aussi la vue 3D.
- Seuls les **liens en cours** sont animés dans le Gantt. Avant, chaque lien avait une animation
  permanente.
- L'histogramme hebdomadaire n'est reconstruit qu'au **changement de semaine**.

## 4 duoquinquagies nonies. Studio 4D : cadence de 20 cm garantie par élément, date synchronisée, saut des périodes vides (0.48.8)

**Cadence par élément.** Chaque mur, poteau ou voile monte d'un nombre fixe de rangs de 20 cm par image :
- **fine** : 20 cm par image ;
- **normale** (par défaut) : 40 cm par image ;
- **rapide** : 60 cm par image.

Un élément dont la tâche est déjà finie à la date continue de monter rang par rang : il ne surgit
jamais. Une dalle se coule en 16, 8 ou 5 images selon le réglage.

**Date synchronisée.** Tant que des éléments montent encore, la date du Gantt attend. Le Gantt et la
3D restent donc au même jour, même quand des tâches très courtes se suivent. Un garde-fou relance la
date après 600 images d'attente.

**Accélération.**
- Quand aucune tâche ne construit d'élément, la date saute directement à la prochaine tâche.
- Le temps laissé libre à Revit entre deux images est réduit.

## 4 duoquinquagies decies. Studio 4D : vérification de non-régression de la 0.48.8 (0.48.9)

**Deux corrections après relecture.**
- **Tâches sans élément à construire.** Les études, les finitions qui ne font que colorer et les
  tâches sans élément suivent directement la date. Avant, elles pouvaient la retenir pour rien.
  Le terrassement garde son creusement progressif des fouilles.
- **Images à l'arrêt.** Quand vous changez une option à l'arrêt juste après un changement de vue,
  les murs en cours restent affichés à leur hauteur. Avant, ils pouvaient disparaître un instant.

**Nouveau test de lecture complète.** Il rejoue un planning réaliste avec une montée de 1, 2 et
3 rangs par image et vérifie que :
- la lecture se termine ;
- aucun élément ne monte de plus de rangs que prévu en une image ;
- aucun élément n'apparaît entier ;
- tout est construit à la fin.

## 4 duoquinquagies undecies. Studio 4D : seconde vérification de la simulation (0.48.10)

- **Terrassement jamais sauté.** Le saut des périodes vides tient compte du terrassement, même sans
  élément Revit. La date du Gantt reste sur le terrassement pendant que les fouilles se creusent.
- **Reprise après pause.** La 3D finit d'abord de rattraper la date, puis la date repart. Avant, la
  date avançait d'un pas dès la reprise.
- **Fantôme transparent rétabli.** En mode « dessin superposé », l'élément en construction est de
  nouveau visible en transparence, comme avant la 0.48.8. Seuls les éléments en retard sur la date,
  sans fantôme, restent masqués jusqu'à leur dernier rang.

## 4 duoquinquagies duodecies. Studio 4D : masquage incrémental et cadence adaptative pour les gros modèles (0.48.11)

**Masquage incrémental.** Avant, chaque fois que des éléments s'achevaient, Revit :
- coupait le masquage temporaire de la vue ;
- re-masquait **tous** les éléments pas encore construits, souvent des milliers ;
- redessinait toute la vue.

Maintenant, dans la vue dédiée « DanCI — Planning 4D », seuls les éléments qui changent d'état sont
masqués ou réaffichés, avec le masquage permanent de la vue. Tout est réaffiché à la fermeture du Studio.
Au démarrage, le Studio relit l'état réel de la vue, ce qui couvre aussi une session interrompue.
Les éléments finis sont révélés toutes les 3 images au lieu de 8.

**Cadence adaptative.** Le Studio mesure le temps que Revit met à dessiner une image.
- Au-delà de 150 ms, chaque image pose proportionnellement plus de rangs, **jusqu'à 1 m**.
- La vitesse de montée reste donc la même en secondes, sans qu'aucun élément ne surgisse.
- La ligne de cadence affiche la montée réellement utilisée (« montée 60 cm / image, adaptée au
  modèle lourd »).

## 4 tres et quinquagies. Images de la conception dans le PDF et le classeur Excel (0.49.0)

À chaque export, l'extension ajoute au rapport des images tirées du modèle Revit.

**Les images produites**
- **Vue 3D du modèle.** Vue axonométrique ombrée, sans annotations, cadrée sur tout le projet.
  - Elle est créée dans une vue temporaire, effacée aussitôt après l'export : le modèle n'est pas modifié.
  - Si le modèle est en lecture seule, l'extension utilise une vue 3D existante, de préférence « {3D} ».
- **Plan de chaque niveau.** Ce sont les vues en plan d'étage existantes : celle qui porte le nom du
  niveau, sinon la première. On en compte 8 au maximum, du niveau le plus bas au plus haut.

**Où elles apparaissent**
- **PDF.** Pages « Conception — vues du modèle » juste après le tableau de bord, une image par page
  A4 paysage, dans le thème de la page de garde.
- **Excel.** Feuille « Conception » juste après le tableau de bord, avec les images, leurs titres et
  leurs légendes.
- **Page de garde.** Si aucune image de projet n'est choisie dans les paramètres, la vue 3D illustre la
  page de garde du PDF et du classeur. Une image choisie reste prioritaire.
- **Fichiers.** Les PNG sont aussi livrés dans le dossier `<projet>_DanCI_<date>_conception`, à côté
  de l'export.

**Aperçu.** Il montre les mêmes pages. Les images y sont gardées 15 minutes, pour ne pas les refaire à
chaque aperçu.

**En cas d'échec.** Si une image ne peut pas être produite, l'export se fait quand même, avec un
avertissement dans le journal. Les images sont une illustration sans échelle : les quantités viennent
toujours du métré.

## 4 quater et quinquagies. Paramètres du projet > Prix unitaires : la liste du modèle, comme le BPU (0.50.0)

L'onglet « Prix unitaires » ne présente plus tout le catalogue de lots prédéfinis. Comme le bordereau
des prix unitaires, il part de **ce qui est réellement dans le modèle analysé**.

**Ce que montre la liste**
- **Chaque article présent**, avec sa quantité dans le modèle et son nombre d'éléments. Son prix
  général s'applique à toutes ses variantes.
- **Sous l'article, chaque variante** : famille, type et matériau Revit, avec leurs noms exacts.
  - La colonne **« Prix appliqué »** montre le prix qui s'applique aujourd'hui : prix général de
    l'article, prix de la bibliothèque pour ce type ou ce matériau, ou « À CHIFFRER ».
  - Saisir un PU sur une variante lui donne **son propre prix**, enregistré pour ces noms exacts.
    Un PU vide veut dire qu'elle suit le prix appliqué.
- **Mise à jour à chaque analyse.** Un nouveau type ou matériau modélisé apparaît tout seul. Une saisie
  en cours, non enregistrée, n'est jamais écrasée.

**Ce qui ne change pas**
- La case **« Catalogue complet »** affiche aussi, en grisé, les articles absents du modèle, pour saisir
  un prix à l'avance. Elle est décochée par défaut.
- Avant toute analyse, la liste est vide et invite à lancer l'analyse.
- Enregistrer sans rien changer ne modifie pas la bibliothèque. Les prix définis par motif
  (« *hydrofuge* », etc.) ne sont pas dupliqués. Les prix des articles absents du modèle sont conservés.
- Aucun prix n'est proposé par l'extension.

## 4 quinquies et quinquagies. Rapport de simulation 4D (0.51.0)

À la fin de la lecture, quand le bâtiment est complet et vu de face, le Studio 4D enregistre
automatiquement un **rapport de simulation PDF**. Le fichier `<projet>_DanCI_<date>_rapport_simulation_4D.pdf`
est placé dans le dossier des exports, puis ouvert. Le bouton **« 📄 Rapport »** le produit aussi à tout
moment ; il est alors marqué « partiel » si la lecture n'est pas finie.

**Contenu du rapport** (A4 paysage, thème de la page de garde) :
1. **Synthèse**
   - Les chiffres clés : début, réception, durée (jours ouvrés et calendaires), tâches et tâches
     critiques, jalons, éléments simulés, montant planifié.
   - La **courbe en S** et l'**histogramme hebdomadaire**.
   - Les **réglages** : pas, vitesse, montée, rotation, couleurs, rangs.
   - Le **déroulement** : lecture terminée ou non, images dessinées, cadence moyenne, durée de
     lecture, vidéo.
   - Les **points d'attention** : formes illisibles, éléments non affichables, conflits de dates
     imposées, tâches sans élément.
2. **Construction pas à pas** : captures de la vue 3D, date incrustée, deux par page.
   - Une capture au début du chantier, une à chaque dixième de la durée, et une vue de face finale.
   - Chaque capture est prise une fois que la 3D a rattrapé la date.
3. **Diagramme de Gantt** : mêmes pages que l'export.
4. **Tâches simulées et jalons** : lot, niveau, dates, durée, éléments, montant, marge ou « critique ».

Une nouvelle lecture depuis le début remet les captures et les statistiques à zéro. Le rapport
s'appuie uniquement sur le planning simulé et sur ce que Revit a réellement affiché.

## 4 sexies et quinquagies. Rapport de simulation 4D : présentation retravaillée (0.51.1)

Le contenu du rapport ne change pas ; seule sa présentation change.
- **Page de garde.**
  - Elle montre en grand la vue de face finale capturée à la fin de la simulation. À défaut, c'est
    la vue 3D de la conception, sinon un pictogramme.
  - Elle porte le titre « Rapport de simulation 4D », le projet, le client et le lieu.
  - Elle donne la période début → réception, quatre grands chiffres (jours ouvrés, tâches, éléments
    construits, montant) et un badge « Simulation complète » ou « Rapport partiel ».
- **En-têtes numérotés** (01 Synthèse, 02 Construction pas à pas, 04 Tâches) avec double filet.
  La pagination est en couleur.
- **Synthèse.**
  - Les chiffres clés sont présentés en cartes à bandeau de couleur.
  - La courbe en S a une aire en dégradé et des losanges qui marquent les jalons.
  - L'histogramme a des barres en dégradé et une ligne de moyenne.
  - Une **répartition par lot** en barres colorées a été ajoutée : montant et part de chaque lot.
- **Captures.**
  - Une **frise chronologique** situe les captures de la page dans le chantier.
  - Chaque capture a un cartouche (numéro, date, jour, pourcentage) et une barre d'avancement.
- **Tâches.**
  - Une **chronologie des jalons** sur une frise a été ajoutée.
  - Chaque tâche a une pastille de couleur de lot et une **mini-barre de planning** ; les tâches
    critiques sont cerclées de rouge.
  - La marge, ou un badge « critique », est indiquée pour chaque tâche.
- Les deux thèmes, sombre « futuriste » et clair « classique », sont pris en charge.

## 4 septies et quinquagies. Studio 4D : rendu réaliste en vraie géométrie, plus rapide (0.52.0)

**Vraie forme des éléments.** Avant, un élément en construction était dessiné comme une **boîte**
tirée de ses dimensions extérieures, en jaune, par-dessus un « fantôme » transparent. Un toit en
pente, une dalle avec trémie, une poutre inclinée ou un mur avec ouvertures paraissaient donc abîmés.
Désormais :
- Le **maillage réel** de l'élément est lu une fois dans Revit, puis **découpé au rang atteint**.
  - La découpe est calculée par l'extension (module `MeshClip`), sans opération booléenne de Revit.
  - La coupe est **refermée** : un mur à moitié monté reste un volume plein, sans trou.
- La montée reste **par paliers de 20 cm**. Le rang en cours se pose le long de l'élément, dans une
  teinte plus claire, ce qui rend le palier visible. Une dalle se coule d'un bout à l'autre.
- Chaque élément est dessiné à la **couleur de son matériau**.
- Une famille trop détaillée (plus de 6 000 triangles) ou illisible garde le volume simplifié.

**Couleurs.** Une liste remplace la case à cocher :
- **Réaliste** (par défaut) : vraies formes, couleurs des matériaux, **aucun élément recoloré** ;
- **Par état** : en cours en jaune, comme SYNCHRO ;
- **Par lot** : couleur du lot.

**Plus rapide.**
- En mode réaliste, Revit n'applique plus de surcharge graphique aux éléments à chaque image, et le
  fantôme transparent a disparu.
- La découpe est réutilisée tant que l'élément n'a pas monté d'un huitième de rang.
- La rotation tient sa vitesse même si Revit met jusqu'à 2 s par image. Sa vitesse par défaut passe
  à **40°/s**, soit un tour en 9 s.

## 4 octies et quinquagies. Studio 4D : vérification du rendu réaliste (0.52.1)

- **Correction bloquante.** En mode « Réaliste », un élément qui avait fini de monter était masqué
  jusqu'à la fin de sa tâche, puis réapparaissait d'un coup. La raison : la liste des éléments en cours
  servait à la fois aux couleurs et à l'affichage. L'affichage s'appuie maintenant sur la liste complète,
  indépendamment des couleurs. Un élément fini reste visible.
- **Plus de boîte de remplacement.** Une découpe vide (tout premier instant de la montée) ne dessine
  plus de volume simplifié.
- **Nouveau test.** Une section qui porte des points alignés, comme celles des maillages de Revit,
  reste bien fermée.

## 4 nonies et quinquagies. Studio 4D : aucune image ne peut bloquer (0.52.2)

**Symptôme.** Sur un gros modèle, la simulation pouvait se figer et la rotation s'arrêter.

**Cause.** La lecture des géométries réelles (des centaines d'éléments au début d'une tâche) et la
fermeture des coupes complexes n'avaient aucune limite de temps. Une image pouvait donc durer
plusieurs secondes, et le Studio l'attendait.

**Corrections.**
- **Budget de 70 ms par image** pour lire les géométries et découper.
  - Au-delà, les éléments restants gardent leur dernière découpe, ou un volume simplifié s'ils
    n'ont jamais été découpés, jusqu'à l'image suivante.
  - La lecture des géométries s'étale sur plusieurs images.
  - La ligne d'état affiche le temps passé (« formes N ms »).
- **Fermeture des coupes.**
  - Les points alignés sont retirés avant la triangulation : la section d'un poteau rond passe de
    720 à 360 points.
  - La triangulation est en O(n²) au lieu de O(n³).
  - Une section de plus de 3 000 points reste ouverte au lieu de bloquer.
- **Emprise du dessin 3D** calculée sans liste intermédiaire.
- **Attente de la 3D par la date du Gantt** limitée à 200 images, au lieu de 600.
- **Tests ajoutés.**
  - Section ronde de 360 côtés : coupe fermée, volume exact, moins de 200 ms.
  - Section de 2 000 côtés : moins de 500 ms, sans blocage.

## 4 decies et quinquagies. Studio 4D : plus de pauses, relevé du temps par étape (0.53.0)

**La « pause » venait de la synchronisation de la 0.48.8.** Depuis cette version, la date du Gantt
attendait que tous les éléments aient fini de monter. Avec des tâches courtes, elle restait à l'arrêt
environ 60 % du temps dans un planning type : la simulation semblait s'arrêter et repartir sans cesse.

**Désormais, la date ne s'arrête plus en cours de chantier.**
- Un élément à l'heure monte de ses rangs de 20 cm habituels.
- Un élément en retard **accélère** : il rattrape 35 % de son retard à chaque image, jamais plus
  d'un **cinquième de sa hauteur** par image. Il lui faut donc au moins 5 images : il ne surgit
  jamais.
- Une tâche en retard suit la même règle.
- Il ne reste qu'une courte attente en toute fin de chantier, le temps que les derniers éléments
  finissent de monter.
- Le test de lecture complète passe de 231 à 70 images en montée fine, avec 0 élément apparu
  d'un coup.

**Relevé du temps par étape** (nouveau module `Sim4DProfiler`).
- Chaque image est découpée en étapes : préparation, masquage, couleurs et volumes, rotation,
  validation Revit, dessin 3D, cadrage, affichage, vidéo et captures.
- La **ligne bleue** affiche les trois étapes les plus coûteuses, par exemple
  « Revit : rotation 180 · affichage 90 · préparation 40 ms ».
- La **ligne verte** affiche le temps de la fenêtre du Studio (« fenêtre Studio N ms »).
- Le **journal** reçoit le détail moyen toutes les 60 images.
- Le **rapport de simulation** indique où part le temps (« Temps Revit / image »).

## 4 undecies et quinquagies. Studio 4D : ce qui ralentissait au fil de la lecture (0.53.1)

**Symptôme.** La simulation devenait de plus en plus lente à mesure que le bâtiment montait.

1. **Coût au carré (cause principale).** Pour savoir si des éléments avaient disparu de la vue, chaque
   élément affiché était cherché dans une **liste** de tous les éléments visibles. Pour 10 000
   éléments, cela fait environ 100 millions de comparaisons par image. Les éléments visibles sont
   désormais gardés dans des **ensembles à accès direct** : coût linéaire.
2. **Tri à chaque image.** Les éléments affichés étaient triés pour calculer une empreinte de
   l'affichage. L'empreinte ne dépend plus de l'ordre et se calcule sans tri.
3. **Arêtes du bâtiment entier.** Pendant la lecture, la vue est en « ombrée » sans arêtes : en
   « ombrée avec arêtes », Revit redessinait les arêtes de tout ce qui est construit, un coût qui
   grandissait avec le bâtiment. La vue repasse en « ombrée avec arêtes » à l'arrêt et pour la vue
   de face finale. Les catégories d'annotation (niveaux, quadrillages, textes) sont masquées dans la
   vue dédiée « DanCI — Planning 4D ».
4. **Dessins en double.** Une image avec rotation était dessinée deux à trois fois : à la validation
   de la transaction, au cadrage, puis au rafraîchissement forcé. Ce rafraîchissement n'est plus forcé
   que pour les images légères, la vidéo et les captures du rapport.

Formes réelles, couleurs, montée par rangs, synchronisation, vue de face, vidéo et rapport sont
inchangés.

## 4 duodecies et quinquagies. Gantt détaillé avec sous-tâches, environnement de chantier 4D (0.54.0)

### Gantt détaillé : sous-tâches par ouvrage
Chaque tâche (lot · niveau) reste l'unité de planification : liens, dates imposées, équipes,
chemin critique et avancement réel ne changent pas. **Sous chaque tâche**, le Gantt montre
désormais ses **sous-tâches**, une par ouvrage du BOQ sur ce niveau, par exemple
« 03.07 · Béton pour poteaux » ou « 08.01 · Enduit ».

**Ordre du chantier**, déduit de la désignation (`WorkPlanner.SubTaskPhase`) :

| Étape | Ouvrages |
|---|---|
| 0 | Terrassement, fouilles |
| 1 | Coffrage |
| 2 | Armatures |
| 3 | Gros ouvrage (béton, maçonnerie, pose) |
| 4 | Enduits, chapes |
| 5 | Revêtements |
| 6 | Peinture |

**Placement.** Les sous-tâches se suivent dans la fenêtre de leur tâche. Chacune a une durée
proportionnelle à son travail estimé (quantité ÷ rendement), d'au moins un jour, et la dernière
finit avec la tâche. Les montants des sous-tâches s'additionnent exactement au montant de la tâche.

**Affichage.**
- **Fenêtre BOQ et Studio 4D** : lignes en retrait, barre fine plus claire, lecture seule. Un
  double-clic sélectionne les éléments dans Revit. La case **« Sous-tâches »** affiche ou masque
  les sous-tâches.
- **PDF** : lignes « └ » dans le diagramme de Gantt.
- **Excel**, feuille Planning : lignes groupées (plan Excel repliable), quantité, montant et
  semaines colorées en clair.

### Environnement de chantier dans la simulation 4D
La case **« Environnement de chantier »** est cochée par défaut. Rien n'est ajouté au modèle :
tout est dessiné dans la vue « DanCI — Planning 4D ».
- **Ciel en dégradé** en fond de la vue 4D dédiée.
- **Terrain** gazonné et **plateforme de chantier** en terre autour du bâtiment.
- **Palissade** de 2 m avec bandeau bleu et **portail** de 5 m ; **bungalows** de chantier
  superposés et **stock de matériaux**.
- **Grue à tour** : mât en treillis, cabine, flèche et contre-flèche avec lest, câble et crochet
  au-dessus de la zone en construction.
  - La flèche **pivote** pendant la lecture.
  - La grue est **montée dès les fondations** et **démontée à la fin du gros œuvre**.
- **Échafaudages** : montants, lisses et planchers de travail tout autour du bâtiment.
  - Ils **montent avec le gros œuvre**, jusqu'à 1 m au-dessus de la hauteur atteinte.
  - Ils sont **retirés pendant les finitions**.
- **Cadrage** élargi pour garder la grue et la palissade dans le champ.
- **Redessin** seulement quand l'état du chantier change.

## 4 terdecies et quinquagies. Scène de terrassement animée dans la simulation 4D (0.55.0)

Elle s'affiche avec la case « Environnement de chantier ». Tout est dessiné dans la vue
« DanCI — Planning 4D » ; le modèle n'est jamais modifié.

**Terrain au bon niveau.** Le terrain et la plateforme sont posés au **niveau du terrain naturel** :
le niveau choisi dans les réglages du métré, plus son décalage. À défaut, la tête des fouilles
calculées ; sinon, le niveau le plus bas. En 0.54.0, le terrain était posé au fond des fondations.
Les ouvrages enterrés sont désormais cachés sous le terrain, comme sur un vrai chantier.

**Fouilles creusées pour de vrai.** Les fouilles calculées du lot 01 (rigoles sous les murs,
fouilles des semelles, talus compris) s'ouvrent l'une après l'autre, d'un bout du chantier à l'autre.
- La plateforme est **découpée** autour de chaque fouille ouverte (`SiteEnvironment.PlaneWithHoles`).
- Chaque fouille a ses parois et son fond en terre : on voit dans le trou, puis les fondations s'y
  construire.
- À la fin des fondations, le **remblai** referme les trous.

**Engins animés pendant le terrassement.**
- **Pelle hydraulique** : chenilles, tourelle avec cabine vitrée et contrepoids, flèche, bras et
  godet. Elle se place au bord de la fouille en cours, du côté extérieur.
  - À chaque image, elle **creuse** : le godet descend au fond de la fouille.
  - Elle **pivote** ensuite vers le camion et **déverse**.
- **Camion-benne** à côté de la pelle, avec sa benne chargée de terre.
- **Tas de déblais** dans un coin de la plateforme, qui **grossit** avec le terrassement.
- La pelle et le camion **repartent** à la fin du terrassement. Le tas reste jusqu'au remblai.

Sans environnement de chantier, les fouilles restent affichées comme avant (volumes de terre
semi-transparents).

## 4 quattuordecies et quinquagies. Studio 4D : fouilles uniquement réelles (0.55.1)

**Aucune fouille inventée.** Les fouilles de la simulation viennent, dans l'ordre :
1. du **métré** (lot 01), calculées sous les fondations réelles, dans les coordonnées du modèle ;
2. à défaut, des **éléments du planning enterrés** : semelles, longrines, voiles, dalles et sous-sols
   situés à **au moins 40 cm** sous le terrain naturel (`DigPlanner.FromElements`).
   - Chaque fouille suit l'emprise réelle de l'élément, avec 30 cm de surlargeur de travail.
   - Son talus a un fruit de 3/10, plafonné à 1,50 m.
   - Elle descend jusqu'au bas réel de l'élément.
   - Un dallage posé juste sous le sol ne crée pas de fouille.

S'il n'y a rien sous le terrain : **ni fouille, ni pelle, ni camion**. Avant cette version, la pelle
se plaçait au coin du bâtiment même sans fouille réelle.

**Ouverture et remblai.** Sans tâche de terrassement (lot 01), les fouilles s'ouvrent pendant le premier
tiers des fondations (`DigPlanner.Earthwork`). Dans tous les cas, elles sont remblayées à la fin des
fondations. Avant cette version, sans lot 01, les fouilles ne s'ouvraient jamais.

**Sans ralentissement.** La plateforme trouée et les fouilles ne sont recalculées que lorsqu'une fouille
s'ouvre ou se referme, pas à chaque image de l'animation de la pelle.

## 4 quindecies et quinquagies. Studio 4D : contrôle de non-ralentissement de l'environnement (0.55.2)

**Mesures** (gros bâtiment de 100 × 50 × 40 m, 600 fouilles, grue, échafaudages et pelle) :
- calcul de l'environnement : **≈ 2,5 ms par image**, pour environ 8 000 triangles ;
- ouverture d'une nouvelle fouille (plateforme trouée recalculée) : **≈ 4,5 ms**.

**Corrections.**
- **Redessin seulement quand le chantier change.** L'angle de la grue n'entre dans la clé de mise à jour
  que si la grue est montée, et le cycle de la pelle seulement pendant le terrassement. Avant, le chantier
  était redessiné à chaque image, même sans grue.
- **Recherche rapide des éléments enterrés.** Sans fouilles calculées par le métré, les éléments enterrés
  sont trouvés par leurs **boîtes englobantes**, lues une seule fois. Avant, la forme détaillée de tous les
  éléments était lue à la première image, ce qui pouvait prendre plusieurs secondes sur un gros modèle.

**Inchangés.** Montée par rangs, date continue, budget de 70 ms par image pour les formes, relevé de temps
par étape, rotation, vue de face finale, vidéo et rapport.

## 4 sedecies et quinquagies. Studio 4D : rendu plus réaliste, dessin superposé allégé (0.56.0)

**Vitesse : tampons par calque.** Le dessin superposé DirectContext3D garde maintenant des tampons
**par calque** : formes en construction, environnement de chantier, fouilles, diagramme. Seul un calque
modifié est reconstruit et renvoyé à la carte graphique. Avant, tout était reconstruit à chaque image,
y compris le terrain, la palissade et les bungalows.

**Réalisme.**
- **Arêtes visibles par défaut pendant la lecture.** La 0.53.1 les avait retirées pour gagner du temps,
  ce qui rendait le bâtiment plat. La case **« Lecture rapide (sans arêtes) »** rétablit ce mode pour les
  très gros modèles.
- **Arêtes vives sur les formes en construction**, comme les éléments finis de Revit
  (`MeshEdges.Feature`).
  - Sont tracés : les bords libres et les arêtes dont les faces font un angle de plus de 25°.
  - Les diagonales internes des faces planes sont ignorées.
  - Calcul une fois par découpe, dans le budget de 70 ms par image. Les arêtes d'une ancienne découpe
    sont libérées dès qu'elle est remplacée.
- **Éclairage** des formes en construction et de l'environnement : lumière directionnelle proche de
  celle de Revit (dessus et un côté), plus une ambiance. Le passage de la forme en construction à
  l'élément fini est ainsi moins visible.

**Mesure.** Le calcul des arêtes de 300 murs complexes en une seule image prend 70 à 100 ms. C'est
pourquoi il est réparti sur les images grâce au budget de temps.

## 4 septendecies et quinquagies. Temps unitaires et BOQ descriptif (0.57.0)

### Temps unitaires de main-d'œuvre
Pour chaque article du BOQ (`UnitTimes.Build`) :

**Temps unitaire (heures-homme par unité) = heures par jour × effectif de l'équipe ÷ rendement journalier de l'équipe**

| Donnée | Origine |
|---|---|
| Rendements | `config\planning.json`, liste « rendements » (déjà utilisée par le planning) |
| Effectif | « effectif » sur un rendement, sinon « effectifs » par lot, sinon un effectif type par lot |
| Heures par jour | « heuresParJour », 8 par défaut |

**Résultats par article.**
- Heures-homme et jours d'équipe, avec des totaux par lot et un total général (heures-homme et
  jours-homme).
- **Taux horaire implicite** = main-d'œuvre du prix unitaire (décomposition saisie dans la bibliothèque)
  ÷ temps unitaire. C'est un contrôle de cohérence des prix.
- Les articles sans rendement dans le planning prennent un rendement par défaut **signalé**.
- Tout est une **ESTIMATION** à valider par l'entreprise.

**Où les retrouver.**
- Fenêtre : onglet **« Temps unitaires »**, groupé par lot.
- Excel : feuille **« Temps unitaires »**. Le rendement et l'effectif y sont modifiables, et les temps
  se recalculent par formules.
- PDF : section « Temps unitaires de main-d'œuvre ».

### BOQ descriptif
Chaque article du devis est accompagné de (`DescriptiveBoq.Build`) :
- **prescriptions** : la description du catalogue (`regles_mapping.json`, champ « description ») ; à
  défaut, un **texte type** selon la nature de l'ouvrage (fouilles, coffrage, armatures, béton,
  maçonnerie, menuiseries, enduits, revêtements, peinture, réseaux, VRD…). Il est en italique et
  marqué « à préciser dans le CCTP » ;
- **composition réelle** tirée du modèle : familles et types avec leur nombre, matériaux, niveaux ;
- **mode de métré** : origine de la mesure, part estimée, coefficients, quantité valorisée (nette ou
  brute) et fiabilité ;
- **quantités dérivées** ;
- quantité, PU et montant.

**Où le retrouver.**
- Fenêtre : onglet **« BOQ descriptif »**.
- Excel : feuille **« BOQ descriptif »**, texte enrichi.
- PDF : section « Bordereau des quantités descriptif ».

## 4 duodevicies et quinquagies. Studio 4D : ce qui ralentissait depuis les sous-tâches et les arêtes (0.57.1)

1. **Trait de la date dans le Gantt.** Chaque ligne du Gantt avait son propre morceau du trait vert de
   la date, déplacé à chaque image. Depuis les sous-tâches (0.54.0), cela faisait environ trois fois
   plus de lignes. Ce travail se fait sur le même fil que Revit. Il n'y a plus qu'**un seul trait**
   pour tout le Gantt, dans le Studio comme dans la fenêtre BOQ.
2. **Arêtes.** La **lecture rapide (sans arêtes)** est de nouveau active **par défaut**. Sinon, Revit
   redessine les arêtes de tout le bâtiment à chaque image. Les arêtes reviennent à l'arrêt et sur la
   vue de face finale. Pour les garder pendant la lecture, décochez la case.

Le BOQ descriptif et les temps unitaires (0.57.0) se calculent une seule fois, à l'analyse. Ils ne
participent pas à la simulation.

## 4 undevicies et quinquagies. Sous-détail des prix : le déboursé sec de chaque article (0.58.0)

Nouvel onglet **Sous-détail des prix** dans la fenêtre BOQ, nouvelle feuille Excel du même nom et
nouvelle section du PDF, après les temps unitaires. Pour chaque article réellement présent dans le
modèle :

| Poste | Calcul |
|---|---|
| Main-d'œuvre / u | temps unitaire (h.h/u, onglet Temps unitaires) × taux horaire chargé |
| Matériaux / u | quantités par unité (dosages de `materiaux.json`, pertes comprises) × prix d'achat |
| Matériel / u | % de la main-d'œuvre |
| **Déboursé sec / u** | main-d'œuvre + matériaux + matériel |
| **Prix de vente HT / u** | déboursé sec × K, avec K = (1 + frais de chantier)(1 + frais généraux)(1 + aléas)(1 + bénéfice) |

Compositions types par nature d'ouvrage :

- béton (ciment, sable, gravier, eau selon la classe) et béton de propreté ;
- acier HA (+ ligatures) et charpente métallique ;
- maçonnerie (blocs + mortier de pose) et enduits (mortier selon l'épaisseur) ;
- coffrage (panneau ÷ réemplois, huile) et peinture (couches ÷ rendement).

Pour les autres articles (portes, carrelage…), une composition propre se déclare dans
`config/sous_detail.json`, clé « compositions ».

Le sous-détail est **comparé au PU actuel** : un écart de plus de 15 % est signalé en rouge.

**Aucun prix n'est inventé.** Le fichier livré `config/sous_detail.json` ne contient ni taux horaire
ni prix d'achat, et les pourcentages valent 0. Tant qu'une valeur manque, l'article reste « à
renseigner » et la dernière colonne dit quoi compléter.

Le taux horaire, les pourcentages et les prix d'achat se saisissent dans l'onglet. Le bouton
**Enregistrer et recalculer** les garde dans le projet, et le PDF et l'Excel les reprennent. Les
matériaux réellement utilisés par le modèle sont listés en premier.

Le bouton **Donner le prix calculé aux articles sans prix** remplit la bibliothèque du projet,
décomposée matériaux / main-d'œuvre / matériel. Les prix existants ne sont jamais remplacés.

Dans Excel, les hypothèses et les prix d'achat sont des cellules modifiables : K, matériaux, déboursé
sec et prix de vente se recalculent par formules.

## 4 septuagies. Sous-détail : compositions des portes et du carrelage (0.59.0)

Compositions livrées dans `config/sous_detail.json`. Ce sont des **quantités par unité**, sans aucun
prix :

| Article | Composition par unité |
|---|---|
| 07.01 Porte (une ligne par type) | 1 **bloc-porte du type Revit** (ex. « Bloc-porte — Porte simple : 90x210 »), 1 ensemble de quincaillerie, scellement (4 kg de ciment, 0,01 m³ de sable) |
| 08.14 Carrelage de sol | 1 m² de **carreau du matériau Revit**, 5 kg de mortier-colle, 0,5 kg de joint |
| 08.15 Faïence murale | 1 m² de faïence du matériau Revit, 4 kg de mortier-colle, 0,3 kg de joint |
| 08.04 Plinthes h = 10 cm | 1 ml de plinthe, 0,5 kg de mortier-colle, 0,05 kg de joint |
| 08.03 Revêtement de sol, 08.06 Revêtement mural | même composition que le carrelage ou la faïence, **seulement si le matériau Revit est un carrelage** (carrelage, grès, céramique, faïence) ; un parquet ou une moquette reste sans composition |

Chaque type de porte et chaque carreau du modèle apparaît comme un matériau distinct dans l'onglet
**Sous-détail des prix**, avec son propre prix d'achat à saisir. Les pertes de coupe viennent de
`coefficients.json` quand le prix porte sur la quantité nette.

Les ratios de colle et de joint sont des hypothèses courantes, à valider avec la fiche technique du
produit. Les compositions de l'installation s'appliquent aussi aux projets déjà enregistrés en 0.58.0.
Les prix d'achat saisis dans le projet sont conservés.

## 4 unus et septuagies. Installateur unique, export MS Project / Primavera, hypothèses à valider, phases (0.60.0)

1. **Installateur unique.** Téléchargez tous les fichiers dans le même dossier. Décompressez **un**
   ETAPE1, puis double-cliquez sur `Installer.cmd`. L'installateur :
   - vérifie que la version de Revit du paquet est installée sur le poste, et sinon indique le bon
     fichier ;
   - affiche la version installée et la nouvelle, et demande confirmation avant un retour en arrière ;
   - installe les composants PDF (ETAPE2 et ETAPE3) directement depuis leurs zips, sans les
     décompresser ;
   - installe l'autre version de Revit si son paquet est téléchargé ;
   - contrôle la version réellement en place.

   Les fichiers restent sous 4 Mo chacun. Scénario vérifié en simulation (PowerShell 7) : Revit 2026
   et 2027, mauvaise année refusée.
2. **Planning pour MS Project et Primavera P6.** L'export ajoute `<projet>_Planning_MSProject.xml`
   (format XML de MS Project, que Primavera P6 importe aussi). Il contient :
   - le calendrier (jours ouvrés, fériés) ;
   - un récapitulatif par lot et les tâches lot × niveau ;
   - les liens fin-début avec leurs délais (séchage entre niveaux, maçonnerie après structure) ;
   - les débuts imposés, l'avancement réel, le planning de référence et les jalons ;
   - pour chaque tâche, le montant et les ouvrages (sous-tâches) en notes.

   Les sous-tâches ne sont pas des activités séparées, car P6 perd les liens entre tâches
   récapitulatives. Le fichier a été relu avec la bibliothèque MPXJ : 35 tâches, 31 liens, calendrier
   6 j/semaine avec dimanche et ferié chômés.
3. **Hypothèses à valider.** Nouvelle feuille Excel (juste après le récapitulatif) et nouvelle page
   PDF avec cases de visa. Elles rassemblent, pour le projet analysé uniquement :
   - les quantités estimées (avec le montant exposé) ;
   - les ratios d'armatures et les coefficients de pertes ;
   - les rendements et effectifs, le calendrier, les durées et délais forfaitaires ;
   - les dosages, le taux horaire et le coefficient K ;
   - les prix d'achat manquants, les compositions, les prix unitaires manquants et les textes types.

   Chaque ligne donne la valeur retenue, où elle intervient, où la modifier et son statut (À VALIDER,
   À RENSEIGNER, Validé).
4. **Phases.** Les pièces et espaces appartiennent à **une** phase. En rénovation, la même pièce
   existe en « Existant » et en « Nouvelle construction ». Seule celle de la phase métrée compte
   désormais (finitions estimées, plinthes, contrôles), sinon ses finitions étaient comptées deux fois.
   Les portes sont rattachées aux pièces de la phase métrée.
5. **Maquettes liées.** Un lien qui contient lui-même des liens est signalé (LIEN_IMBRIQUE) : ces
   liens imbriqués ne sont pas métrés. Liez-les directement dans le projet hôte.
6. **Armatures** : rien à changer. Les armatures modélisées (barres, armatures de surface et de
   chemin, treillis soudés) sont déjà comptées directement ; le ratio ne s'applique qu'aux éléments
   en béton sans armature modélisée.

## 4 duo et septuagies. Vidéo MP4 et guide utilisateur (0.61.0)

1. **Vidéo MP4.** Le bouton « Enregistrer la vidéo » du Studio 4D propose désormais le MP4 par
   défaut (l'AVI reste possible).
   - L'enregistrement se fait en AVI, puis un **programme séparé**
     (`DanCI.BOQ.VideoConvert.exe`, livré avec l'extension) le convertit en MP4 H.264, en arrière-plan.
   - Il utilise l'encodeur Media Foundation **intégré à Windows 10/11** : aucun composant à installer.
   - En cas de succès, l'AVI est supprimé. En cas d'échec, l'AVI est gardé et un message l'indique.
     Revit n'attend pas la conversion et ne peut pas être affecté par l'encodeur.
   - Le format des appels Windows a été contrôlé sur les en-têtes officiels (identifiants et ordre des
     méthodes). La lecture de l'AVI est testée, mais l'encodage lui-même n'a pas pu être exécuté ici
     (pas de Windows) : il reste à confirmer sur un poste.
2. **Guide utilisateur PDF** (`Guide_utilisateur_DanCI-BOQ_<version>.pdf`, 15 pages, en français) :
   installation, premiers pas, lecture du BOQ, réglages du métré, prix, sous-détail, descriptif et
   temps unitaires, planning et Gantt, Studio 4D, exports, hypothèses à valider, paramètres du projet,
   dépannage. Les illustrations (tableau de bord, Gantt) sont produites par l'extension sur un projet
   exemple ; ce ne sont pas des captures d'écran de Revit.
3. **Paquet.** Les fichiers de débogage (.pdb) ne sont plus livrés, pour garder chaque fichier sous
   4 Mo malgré le convertisseur. Les erreurs du journal gardent le nom des méthodes, sans les numéros de
   ligne.

## 4 tres et septuagies. Export MS Project / Primavera visible (0.61.1)

Le fichier pour MS Project et Primavera était bien créé par « Exporter Excel / PDF », mais rien ne le
montrait. Nouveau bouton **📤 Exporter vers MS Project / Primavera…** dans l'onglet **Planning**, à
côté de « Figer la référence ». Il enregistre le planning **affiché**, avec vos durées, décalages,
équipes, débuts imposés, référence et avancement, à l'endroit choisi, puis ouvre le dossier sur le
fichier. Le message de « Exporter Excel / PDF » cite aussi le fichier `_Planning_MSProject.xml`.

## 4 quattuor et septuagies. Studio 4D : export MS Project et environnement de chantier (0.61.2)

1. **Export MS Project / Primavera dans le Studio 4D.** Nouveau bouton **📤 MS Project /
   Primavera…** à côté de « Rapport ». C'est le même planning que dans l'onglet Planning.
2. **Environnement de chantier qui n'apparaissait pas.** Trois défauts sont corrigés.
   - À la fermeture du Studio, l'environnement n'était pas retiré et l'extension croyait qu'il était
     encore dessiné. À la réouverture, ou après un effacement du dessin 3D, elle ne le redessinait
     plus tant que le chantier n'avait pas changé. Il est maintenant redessiné dès qu'il manque, et
     retiré à la fermeture.
   - Si le fond « ciel » ne pouvait pas être appliqué à la vue, l'extension réessayait à chaque image
     (ralentissement). Elle n'essaie plus qu'une fois.
   - La ligne d'état du Studio indique maintenant **« environnement de chantier : N faces »**, ou
     **« Environnement de chantier NON dessiné : raison »**, ou **« Dessin 3D en échec (…) »**. Si
     l'environnement reste invisible, ce message donne la cause.

## 4 quinque et septuagies. Guide utilisateur détaillé et « Guide illustré » (0.62.0)

1. **Guide utilisateur refondu** : 25 pages, 18 chapitres.
   - Chaque écran a sa **maquette annotée**, dessinée d'après les vrais libellés de l'extension, avec
     des pastilles numérotées expliquées une à une juste dessous.
   - Écrans couverts : fenêtre de l'installateur, ruban DanCI, fenêtre Métré & BOQ, BOQ, Audit,
     Forfaits, Réglages du métré, BPU, Sous-détail, Planning, Studio 4D.
   - Avec des étapes pas à pas, des exemples chiffrés, les codes d'audit fréquents, la liste des
     feuilles Excel, les fichiers de configuration, une FAQ et un tableau de dépannage.
2. **Bouton « 📘 Guide illustré »** dans la barre de la fenêtre Métré & BOQ.
   - La fenêtre fait défiler ses onglets pendant quelques secondes et en prend de **vraies captures**
     (Tableau de bord, BOQ, Audit, Forfaits, BPU, BOQ descriptif, Temps unitaires, Sous-détail,
     Planning, Réglages du métré).
   - L'extension produit ensuite le guide avec ces captures sous chaque maquette, plus le tableau de
     bord et le Gantt du projet analysé.
   - Le guide est enregistré dans `Documents\DanCI\BOQ\` et s'ouvre aussitôt. Les composants PDF
     sont nécessaires.

## 4 sex et septuagies. Murs structurels / architecturaux, coffrage limité à l'ossature (0.63.0)

1. **Coffrage** : seulement **poteaux, poutres, dalles (et rives) et pieds-droits** (murs
   structurels). Fondations, escaliers et toitures ne sont plus coffrés par défaut. Pour les
   remettre, ajoutez leurs catégories dans `extraction.json`, clé `coffrage.categoriesOssature`.
2. **Murs.** Un mur est en **béton armé** (volume, coffrage, armatures) seulement s'il est
   **structurel**. C'est le cas si l'une de ces conditions est remplie :
   - la case « Structurel » est cochée dans Revit ;
   - son usage est porteur ou de contreventement ;
   - le nom de son type contient « pied-droit », « piedroit », « voile » ou « porteur »
     (`extraction.json`, `murs.typesStructurels`).
3. **Autres murs = murs architecturaux** : maçonnerie de **blocs de ciment creux de 15 cm**
   (épaisseur jusqu'à 17,5 cm, réglable avec `murs.epaisseurMaxBloc15Mm`) ou de **20 cm** au-delà,
   articles 05.02 et 05.01.
   - Cela s'applique même s'ils sont modélisés en béton : la quantité est alors marquée « Estimé »,
     avec l'explication.
   - Ils n'ont ni volume de béton, ni coffrage, ni armatures (pas de ratio).
   - Pour revenir à l'ancien comportement : `murs.murNonStructurelEnMaconnerie: false`.
4. Les murs dont le matériau ou le type évoque des blocs de ciment (bloc, parpaing, agglo, ciment)
   sont classés en blocs de 15 ou de 20 d'après leur **épaisseur réelle**, et non plus seulement
   d'après le nom du type.

## 4 septem et septuagies. Fondations, escaliers et éléments structurels : coffrés et armés (0.63.1)

Retour sur la 0.63.0. Sont **coffrés**, avec des **armatures** modélisées ou estimées par ratio :
- les poteaux, poutres, dalles et rives ;
- les **fondations**, les **escaliers** (volées et paliers) et les **toitures-terrasses** en béton ;
- **tout autre élément en béton déclaré structurel** dans Revit ;
- les murs structurels (pieds-droits, voiles porteurs).

Seuls les murs **non structurels** restent en maçonnerie de blocs creux de 15 ou de 20 cm, sans
coffrage ni armatures. Ratios estimés (`extraction.json`, à valider) :

| Élément | Ratio |
|---|---|
| Fondations | 60 kg/m³ |
| Poteaux | 150 kg/m³ |
| Poutres | 120 kg/m³ |
| Dalles | 90 kg/m³ |
| Escaliers | 90 kg/m³ |
| Voiles et pieds-droits | 70 kg/m³ |

## 4 duodeoctogies. Tout le béton dosé à 350 kg/m³ (0.64.0)

**Tout le béton armé** est désormais **dosé à 350 kg/m³** de ciment :
- fondations, poteaux, poutres, dalles, rives, voiles et pieds-droits, escaliers ;
- et aussi le béton des voiries et dallages extérieurs.

Ce dosage vaut quelle que soit la classe inscrite dans le nom du matériau (C20/25, C25/30, ou
aucune classe).

| Composant | Quantité par m³ (`materiaux.json`, à valider) |
|---|---|
| Ciment | 350 kg |
| Sable | 0,43 m³ |
| Gravier | 0,83 m³ |
| Eau | 175 l |

- **Articles.** Les articles de béton s'intitulent « Béton armé dosé à 350 kg/m³ pour … » et sont
  choisis par catégorie (fondations 02.03, poteaux 03.01, poutres 03.02, dalles 03.03, voiles 03.04,
  escaliers 03.05, rives 03.09). Un béton sans classe dans son matériau n'est donc plus « non
  classé ». Les anciens articles C20/25 (02.02, 03.06) ne sont plus utilisés.
- **Effets.** Les approvisionnements (ciment en kg et en sacs, sable, gravier, eau) et le sous-détail
  des prix utilisent ce dosage.
- **Inchangé.** Le béton de propreté reste dosé à 150 kg/m³ (article 02.01) ; les mortiers de pose et
  d'enduit sont inchangés.

## 4 undeoctogies. Bande d'onglets façon ruban (0.64.1)

La bande des onglets principaux de la fenêtre Métré & BOQ ressemble maintenant à un ruban, bien
distinct du reste de la fenêtre :
- fond en dégradé bleu nuit et indigo, avec une légère ombre ;
- filet lumineux en bas (cyan, violet, orange) ;
- chaque onglet porte une **pastille de sa couleur** ;
- l'onglet actif est une plaque reliée au contenu, avec un liseré et un texte de sa couleur.

Les sous-onglets (Paramètres du projet, Matériaux) gardent leur style. Le ruban s'affiche dans les
deux apparences (futuriste et classique).

## 4 octogies. Seul le modèle : désignations, descriptif, terrassements (0.65.0)

1. **Désignations du modèle.** Dans le BOQ, le BPU, le planning (sous-tâches), l'Excel et le PDF,
   chaque ligne porte le nom du **modèle Revit** : famille : type, matériau et dimensions.
   - Il y a une ligne par type Revit. Le code d'article et le lot restent ceux du catalogue, pour le
     classement et les prix.
   - Seuls les travaux qui ne sont pas des éléments du modèle sont préfixés : « Coffrage — »,
     « Armatures — », « Fouille — ».
   - Réglage : `parametres_devis.json`, `designationsDuModele`.
2. **BOQ descriptif = textes du modèle.** Il reprend la Description et les Commentaires du type, la
   note d'identification et les commentaires de l'élément, lus dans Revit.
   - Il n'y a plus de texte de catalogue ni de « texte type ».
   - Une ligne sans description est signalée en italique ; la page « Hypothèses à valider » la liste
     « À RENSEIGNER ».
3. **Rien qui ne soit dans le modèle.** Sont désactivés par défaut (réactivables dans
   `extraction.json` ou les Réglages du métré) :
   - les finitions estimées et les plinthes ;
   - le polyane et le hérisson ;
   - le décapage, le remblai et l'évacuation des terres ;
   - le béton de propreté et les assemblages métalliques estimés en % ;
   - l'installation de chantier du planning (`installationChantierJours` = 0).
4. **Coffrage et armatures estimées** seulement sur les éléments **structurels** en béton :
   fondations, poteaux, poutres, dalles, escaliers, pieds-droits, et tout élément déclaré structurel.
   Les poteaux architecturaux et les murs non structurels n'en ont pas.
5. **Terrassements = fouilles sous les murs du premier niveau.** Leur **profondeur** et leur
   **surlargeur** se règlent dans Paramètres du projet > Réglages du métré (par défaut 0,80 m et
   0,20 m par côté). Les fouilles des fondations modélisées et la pleine masse des sous-sols restent
   comptées.
6. **Sous-détail.** Seuls les matériaux réellement utilisés par le modèle sont proposés à la saisie
   des prix d'achat. Les prix déjà saisis pour d'autres matériaux restent enregistrés.

## 4 unus et octogies. Noms des lots et des tâches tirés du modèle (0.65.1)

- **Lots.** Leur nom est celui des **catégories Revit** de leurs éléments, dans la langue de Revit,
  les plus nombreuses d'abord, quatre au plus. Exemple : « Lot 03 — Poteaux porteurs, Ossature,
  Sols ». Le code de lot reste pour le classement. Si un lot n'a aucun élément du modèle (forfaits
  seuls), il garde son nom de catalogue.
- **Tâches du planning.** Elles portent le **nom du niveau Revit** puis les catégories des éléments
  de cette tâche. Exemple : « RDC · Poteaux porteurs, Ossature ».
- **Sous-tâches.** Elles reprennent les lignes du BOQ, donc famille : type du modèle.
- **Partout.** Ces noms sont repris dans le BOQ, le Gantt, le Studio 4D, l'Excel, le PDF et l'export
  MS Project / Primavera.
- **Réglage.** Même interrupteur que les désignations : `parametres_devis.json`,
  `designationsDuModele`.

## 4 duo et octogies. Jalons tirés du modèle (0.65.2)

Les jalons portent le nom de la **tâche du modèle qui les termine**. Par exemple :

| Avant | Maintenant |
|---|---|
| « Fin gros œuvre — RDC » | « Fin — RDC · Poteaux porteurs, Ossature » |
| « Hors d'eau » | « Fin — <niveau> · Toits » |
| « Hors d'air » | « Fin — <dernière tâche de portes / fenêtres> » |
| « Réception des travaux » | « Fin — <dernière tâche> (dernière tâche du modèle) » |

Ces noms sont repris dans le Gantt, le Studio 4D, le PDF, l'Excel et l'export MS Project /
Primavera. Réglage : `designationsDuModele`.

## 4 tres et octogies. Plus de « réception » : fin de la dernière tâche du modèle (0.65.3)

Le mot « réception » a été remplacé partout par la fin de la dernière tâche du modèle :

| Endroit | Nouveau libellé |
|---|---|
| Feuille Planning de l'Excel | « Fin de la dernière tâche du modèle : jj/mm/aaaa » |
| Gantt de la fenêtre | « Fin jj/mm/aaaa » |
| Studio 4D (ligne du jour, bouton ⏭, dernière capture du rapport) | « fin le … » |
| Messages du planning | « fin le … » |
| Registre des hypothèses | « fin le … » |
| Guide | fin de la dernière tâche du modèle |

Le dernier jalon reste mis en évidence dans le Gantt du PDF.

## 4 quattuor et octogies. Terrassement précisé, gros œuvre détaillé, plomberie complète (0.66.0)

Les lots gardent leur nom de métier (Terrassements, Gros œuvre, Plomberie…). Le **détail** vient du
modèle.

1. **Terrassements**
   - **Fouille sous mur** : rigole sous les murs du premier niveau (profondeur et surlargeur
     réglables), et fouille sous les semelles filantes.
   - **Fouille sous poteau** : semelles isolées, massifs (article 01.07).
   - **Excavation du volume enterré** (article 01.08) : volume occupé par chaque élément situé sous
     le terrain naturel (murs, dalles, poteaux, poutres, longrines, escaliers, génériques,
     canalisations…). Il est calculé sur sa géométrie réelle, coupée au plan du terrain naturel.
     Les fondations sont exclues, car leurs fouilles sont comptées à part.
   - Une case dans les Réglages du métré permet de désactiver l'excavation des volumes enterrés.
     Elle nécessite le niveau du terrain naturel.
2. **Gros œuvre détaillé** : dimensions lues dans Revit, ajoutées à la désignation de chaque type.

   | Élément | Détail affiché |
   |---|---|
   | Poteaux | section (b × h), hauteur, nombre |
   | Poutres | section, longueur totale (ml), nombre |
   | Murs | épaisseur, longueur totale (ml), hauteur, pour chaque type |
   | Dalles | épaisseur, surface |
   | Fondations | dimensions, nombre |

   Exemple : « Poteau béton : 30x30 — Béton C25/30 — section 30 × 30 cm, hauteur 3,00 m, 12 U ».
3. **Plomberie**
   - Tout ce qui est modélisé : canalisations **et tuyaux souples**, par type et par diamètre
     (« Tuyau : PVC — Ø 110 mm ») ;
   - **calorifuges** (nouvel article 09.06) ;
   - appareils sanitaires, raccords, accessoires et sprinklers.
4. **Planning.** Les tâches portent le niveau, le lot de métier et les catégories Revit. Exemple :
   « RDC · Gros œuvre / Superstructure béton armé (Poteaux porteurs, Ossature) ». Les jalons suivent.

## 4 quinque et octogies. Finitions, plinthes et dallage de nouveau estimés (0.66.1)

**Réactivés comme avant**, avec leurs règles de paramétrage (Réglages du métré, `extraction.json`)
et marqués « Estimé » :
- les finitions : enduits intérieurs et extérieurs, peinture, carrelage et revêtements de sol,
  faïence des pièces humides, enduits et peinture sous plafond ;
- les **plinthes** ;
- le **dallage sur terre-plein** : hérisson et polyane sous dallage.

Présentation :
- Les quantités tirées des **pièces** (sols, plafonds, faïence, plinthes) restent sur **une ligne par
  article**, comme avant, et non une ligne par pièce.
- Les finitions des murs et de l'ossature indiquent leur nature puis le type Revit. Exemple :
  « Enduit intérieur (estimé) — Mur de base : Mur 20 ».
- Le dallage est nommé « Hérisson sous dallage — … » et « Polyane sous dallage — … ».

Restent désactivés : décapage, remblai, évacuation des terres, béton de propreté et assemblages
métalliques en %.

## 4 sex et octogies. Béton de propreté et remblai réactivés (0.66.2)

- **Béton de propreté** sous les fondations : estimé comme avant (épaisseur et débord dans
  `extraction.json`, `betonProprete`). La profondeur des fouilles inclut de nouveau son épaisseur.
- **Remblai des fouilles** : fouille moins le béton de la fondation moins le béton de propreté,
  comme avant.
- **Volumes enterrés** : l'élément occupe tout le volume excavé, donc pas de remblai. Les terres
  peuvent être évacuées si l'évacuation est activée.
- **Restent désactivés** : décapage, évacuation des terres et assemblages métalliques en %.

## 4 septem et octogies. Évacuation des terres et contrôles de vraisemblance (0.67.0)

1. **Évacuation des terres réactivée** : (déblais − remblai) × foisonnement (1,25 par défaut, réglable).
   Seul le décapage reste désactivé.
2. **Contrôles de vraisemblance.** Nouvelle feuille Excel (après « Hypothèses à valider ») et
   nouvelle page PDF. Les ratios du projet sont comparés à des fourchettes de bâtiment courant :

   | Contrôle | Fourchette usuelle |
   |---|---|
   | Armatures / béton, ensemble | 70 à 140 kg/m³ |
   | Armatures / béton, fondations | 40 à 90 kg/m³ |
   | Armatures / béton, poteaux | 100 à 200 kg/m³ |
   | Armatures / béton, poutres | 90 à 160 kg/m³ |
   | Armatures / béton, dalles | 60 à 120 kg/m³ |
   | Armatures / béton, voiles | 40 à 100 kg/m³ |
   | Coffrage / béton de superstructure | 4 à 10 m²/m³ |
   | Fouilles / béton des fondations | 1,2 à 4,5 m³/m³ |
   | Béton de propreté / béton des fondations | 0,03 à 0,30 |

   La page donne aussi :
   - le **bilan des terres** (déblais, remblai, évacuation foisonnée) ;
   - la **part du montant mesurée** (au moins 70 % attendu) ;
   - les **lignes sans prix** et les **éléments non classés**.

   Chaque contrôle est « Conforme », « À vérifier » ou « Information », avec ce qu'il faut regarder.
   Un ratio hors fourchette n'est pas une erreur, mais le premier endroit à vérifier.

## 4 duodenonagies. Note de méthode et recoupement avec Revit (0.68.0)

1. **Note de méthode.** C'est la première page du PDF, après la page de garde, et une feuille Excel
   placée avant le BOQ. Elle explique comment le devis a été établi :
   - la maquette, la portée, la date et la version du logiciel, et l'empreinte du métré ;
   - ce qui est mesuré, et la part du montant concernée ;
   - ce qui est estimé et avec quelles **valeurs du projet** : ratios d'armatures, terrain naturel,
     surlargeur, profondeur des rigoles, propreté, foisonnement, hauteur de faïence, hérisson ;
   - les conventions : dosage 350 kg/m³, quantités nettes ou brutes, devise, TVA, origine des prix ;
   - comment lire le document.

   Tout est tiré des réglages et des résultats réels du projet.
2. **Recoupement avec Revit.** Nouvelle feuille Excel et section PDF, après les contrôles de
   vraisemblance. Les totaux du BOQ sont comparés aux valeurs **calculées par Revit lui-même** :

   | Total comparé | Source dans Revit |
   |---|---|
   | Volume de béton, par famille | paramètre Volume des mêmes éléments |
   | Surface de maçonnerie | paramètre Surface des murs |
   | Nombres de portes, fenêtres, poteaux, poutres, fondations, appareils sanitaires | comptés directement dans Revit, mêmes filtres de portée et de phase |
   | Longueur des canalisations | paramètre Longueur |

   Chaque écart est « Conforme », « Écart expliqué » ou « À vérifier », avec son explication :
   couches non béton, règle des ouvertures, éléments exclus ou non classés. Une formule d'écart est
   présente dans l'Excel.

## 4 duodenonagies-bis. BOQ organisé par corps d'état, lot, catégorie Revit et type (0.69.0)

**Rien n'est estimé pour la charpente, les assemblages, la plomberie et l'électricité.**
Ces ouvrages entrent au BOQ seulement s'ils sont présents dans la maquette :
- **Assemblages :** le pourcentage forfaitaire de la masse des profilés est supprimé. Seuls les assemblages modélisés comptent (assemblages acier, platines, boulons, tiges d'ancrage).
- **Profilés sans poids nominal :** la masse vient du volume Revit × masse volumique de l'acier. Elle est marquée « mesurée » puisqu'elle provient de la géométrie du modèle.
- **Plomberie, électricité, CVC :** seuls les éléments du modèle (appareils, canalisations, raccords, calorifuges, luminaires, appareillages, chemins de câbles) sont comptés.

**Le BOQ est organisé sur quatre niveaux, dans la fenêtre, l'Excel et le PDF :**
1. **Corps d'état :** Gros œuvre, Second œuvre, puis le nouveau groupe Lots techniques (plomberie, électricité, CVC), puis VRD.
2. **Lot :** les noms de métier sont conservés (Terrassements, Fondations, Maçonnerie, Menuiseries – Huisserie, Revêtements, Plomberie…).
3. **Catégorie Revit :** Poteaux, Ossature, Murs, Sols, Portes, Fenêtres, Appareils sanitaires, Canalisations… Pour les travaux dérivés, c'est la nature du travail : Coffrages, Armatures, Fouilles, Remblais et évacuation des terres, Béton de propreté, Enduits, Peintures, Revêtements de sol.
4. **Types Revit :** une ligne par famille et type, avec ses dimensions.

Les lots sont rangés dans l'ordre des corps d'état, y compris dans le récapitulatif. La note de méthode décrit cette organisation et rappelle ce qui n'est jamais estimé.

## 4 duodenonagies-ter. Guide : mot de l'auteur et organisation du BOQ (0.70.0)

- Le guide utilisateur ouvre sur une page « Le mot de l'auteur » : Daniel AMISI RIDVAN, concepteur de l'extension. Elle explique pourquoi le logiciel a été créé (un devis juste, vérifiable, qui ne trouble pas l'évaluateur) et pourquoi il travaille dans Revit.
- Le chapitre « Le BOQ » a une nouvelle section « Comment le BOQ est organisé » : un schéma des quatre niveaux (corps d'état, lot, catégorie Revit, type Revit), un tableau d'exemples et des explications sur les Lots techniques.
- Le chapitre 1 est mis à jour : charpente, assemblages, plomberie, électricité et CVC ne sont jamais estimés.

## 4 duodenonagies-quater. BOQ descriptif niveau par niveau et ruban stable (0.71.0)

**BOQ descriptif niveau par niveau.** Chaque niveau est présenté du plus bas au plus haut, puis ses corps d'état, ses lots, ses catégories Revit et ses articles.
- La composition, la quantité et le montant portent sur les seuls éléments du niveau, et la part de l'article sur le niveau est indiquée.
- Dans la fenêtre, une case « Niveau par niveau » bascule vers la présentation par lot.
- L'Excel et le PDF suivent la présentation choisie dans Paramètres du projet > Devis.

**Ruban d'onglets stable.** Les onglets sont maintenant rangés dans un panneau à retour à la ligne. Cliquer sur un onglet ne fait plus échanger les rangées : chaque onglet garde sa place.

## 4 duodenonagies-quinquies. BPU niveau par niveau (0.72.0)

- **Organisation :** le bordereau des prix unitaires se présente niveau par niveau. Chaque niveau donne ses corps d'état et ses lots, puis les articles présents sur ce niveau avec leur quantité et leurs variantes (famille, type, matériau).
- **Prix :** le prix unitaire reste le même sur tous les niveaux. Une saisie sur un niveau se reporte sur les autres et n'est enregistrée qu'une fois dans la bibliothèque.
- **Fenêtre :** la case « Niveau par niveau » bascule vers le BPU par lot. Les saisies en cours sont conservées.
- **Excel et PDF :** ils suivent la présentation choisie dans Paramètres du projet > Devis.

## 4 duodenonagies-sexies. Planning niveau par niveau (0.73.0)

- **Organisation :** le Gantt se présente niveau par niveau. L'installation de chantier vient en premier, puis chaque niveau, du plus bas au plus haut, avec toutes ses tâches dans l'ordre chronologique. Les terrassements, les fondations et la VRD sont rangés sur le niveau du sol.
- **En-tête de niveau :** il donne les dates de début et de fin, la durée en jours ouvrés, le nombre de tâches et le montant.
- **Fenêtre :** la case « Niveau par niveau » de l'onglet Planning bascule vers la présentation par phase de chantier.
- **Excel, PDF et rapport de simulation :** ils suivent la présentation choisie dans Paramètres du projet > Devis.

## 4 duodenonagies-septies. Simulation 4D niveau par niveau (0.74.0)

- **Panneau « NIVEAU PAR NIVEAU » du Studio 4D :** chaque niveau a sa barre d'avancement (vert = terminé, jaune = en cours) et son pourcentage à la date affichée. Le niveau en cours est rappelé au-dessus.
- **Lecture d'un seul niveau :** choisissez un niveau dans la liste, puis lancez la lecture. Elle part du début du niveau, alors que les niveaux inférieurs sont déjà construits, et s'arrête à sa fin, avec une capture pour le rapport.
- **Boutons « ◀ Niveau » et « Niveau ▶ » :** ils sautent d'un niveau à l'autre.
- **Gantt et rapport :** le Gantt du Studio suit la case « Niveau par niveau » du planning. Le rapport de simulation ajoute un tableau des niveaux (début, fin, durée, tâches, montant).

## 4 duodenonagies-octies. Onglet Planning réorganisé (0.75.0)

- **Bandeau d'indicateurs :** des cartes Début, Fin, Durée (jours ouvrés et calendaires), Tâches (avec le nombre d'ouvrages), Critiques et Niveaux remplacent le long paragraphe.
- **Barre d'outils en groupes :** AFFICHAGE, FILTRER (avec les libellés Niveau et Lot), ÉCHELLE ET DATE, SIMULATION ET EXPORT, RÉFÉRENCE.
- **Retards :** ils s'affichent dans un bandeau orange, seulement s'il y en a.
- **Sections repliées :** « Équipes par lot » et « Mode d'emploi du Gantt » (avec les notes du planning) ne s'ouvrent qu'au clic.
- **Gantt :**
  - les en-têtes de niveau sont des bandeaux marqués d'un filet cyan ;
  - un filet discret sépare les tâches ;
  - les cases Durée, Début, Fin et Réel % sont soulignées, et ne s'encadrent qu'au survol et à la saisie ;
  - les sous-tâches sont masquées par défaut.

## 4 duodenonagies-nonies. Planning : finition visuelle (0.76.0)

- **Bandeau du haut :** un panneau nuit en dégradé, aux coins arrondis. Le titre « Planning des travaux » est en caractères fins, souligné d'un filet cyan-violet.
- **Cartes d'indicateurs :** dégradé, ombre douce, chiffres en caractères fins et liseré de couleur propre à chaque carte.
- **Groupes de commandes :** dégradé discret, légendes en petites capitales, textes clairs fixés pour rester lisibles quel que soit le thème.
- **Échelle de temps :** dégradé ; colonnes en petites capitales (TÂCHE · LOT · NIVEAU, DURÉE, DÉBUT, FIN, MARGE, RÉEL %).
- **Lignes du Gantt :** une ligne sur deux légèrement teintée ; en-têtes de niveau en bandeau dégradé avec un filet cyan.
- **Barres :** barres « pilule » à reflet de verre, avec un liseré rouge fin sur le chemin critique ; sous-tâches en traits fins.
- **Date d'état :** trait vert avec un halo.

## 4 duodenonagies-decies. Style « chic » sur tous les onglets (0.77.0)

- **Bannière d'onglet :** chaque onglet (BOQ, Audit, Forfaits, Validation, Exclus, Matériaux, Par niveau, Paramètres, BPU, BOQ descriptif, Temps unitaires, Sous-détail) ouvre sur une bannière nuit en dégradé avec une ombre douce. Elle porte un titre en caractères fins, un filet dans la couleur de l'onglet qui s'efface vers la droite et une phrase d'explication en italique. Les anciens titres en majuscules sont remplacés.
- **Intertitres des tableaux :** les niveaux sont des bandeaux en dégradé à filet cyan, avec un titre fin. Les lots sont des bandeaux en dégradé à filet de la couleur du lot.
- **Thème :**
  - boutons arrondis avec un reflet de verre, bouton principal en dégradé cyan ;
  - en-têtes de colonnes en dégradé, soulignés d'un filet cyan-violet ;
  - lignes de tableau plus aérées ;
  - cadres en dégradé avec une ombre douce.
- **Studio 4D :** bandeau supérieur en dégradé ; titre et date en caractères fins.

## 4 duodenonagies-undecies. Tableau de bord au style « chic » (0.78.0)

- **Barre de commande :** en dégradé nuit.
- **Titre :** « Tableau de bord de pilotage » en grands caractères fins, avec un halo discret, un filet cyan qui s'efface et le projet en italique.
- **Note de santé :** en caractères fins, avec une jauge arrondie.
- **Tuiles :** cartes en dégradé aux coins arrondis, halo de la couleur de la tuile, chiffres en caractères fins et jauges arrondies.
- **Panneaux :** l'anneau des lots, l'origine des montants, les prix à saisir, la répartition par lot et les voyants deviennent des cartes en dégradé, arrondies, avec une ombre douce et des titres plus fins.

## 4 duodenonagies-duodecies. Studio 4D au style « chic » (0.79.0)

- **Indicateurs :** Terminées, En cours et Avancement deviennent des cartes en dégradé avec une ombre douce, des chiffres en caractères fins et un liseré de couleur.
- **Bandeaux :** le bandeau du bas (tâches en cours, état de Revit, cadence) est en dégradé nuit. Le panneau de droite (courbe en S, montant par semaine, niveau par niveau) est en dégradé, avec des graphiques aux coins arrondis.
- **Gantt :** même finition que l'onglet Planning :
  - échelle de temps en dégradé et colonnes en petites capitales ;
  - une ligne sur deux teintée ;
  - en-têtes de niveau en bandeau dégradé avec un filet cyan ;
  - barres « pilule » à reflet de verre ;
  - date d'état avec un halo.
- **Fond :** le fond nuit du Studio est fixe, identique quel que soit le thème.

## 4 duodenonagies-terdecies. Guide PDF au style « chic » (0.80.0)

- **Couverture pleine page :**
  - fond bleu nuit en dégradé, avec un halo cyan et une trame de plan discrète ;
  - silhouette d'immeuble dessinée en filets ;
  - titre « DanCI » en caractères fins et filet cyan-violet ;
  - auteur et version en pied de page.
- **En-tête et pied de page :** un filet dégradé en tête de chaque page ; le pied de page porte l'auteur et le numéro de page dans une pastille.
- **Chapitres :** grand numéro fin en cyan (01, 02…), « CHAPITRE n » en petites capitales, titre fin et filet dégradé.
- **Sommaire :** numéros fins en cyan et lignes séparées par des filets.
- **Contenu :**
  - intertitres avec un filet cyan ;
  - puces rondes et pastilles numérotées rondes ;
  - encadrés en cartes arrondies, titrés en petites capitales ;
  - tableaux aux en-têtes bleu nuit en capitales et aux lignes alternées ;
  - figures dans des cadres arrondis.

## 4 duodenonagies-quaterdecies. PDF du devis et Excel au style « chic » (0.81.0)

**PDF du devis :**
- **Palette :** bleu nuit, cyan et violet, comme dans la fenêtre.
- **En-tête :** titre en caractères fins, souligné d'un filet dégradé.
- **Titres de section :** caractères fins, avec un filet dégradé (Note de méthode, BPU, Récapitulatifs…).
- **Bandeaux :**
  - niveaux : bandeau nuit arrondi, avec la cote dans une pastille cyan ;
  - corps d'état : bandeau arrondi en petites capitales ;
  - lots : pastille ronde de la couleur du lot ;
  - catégories Revit : point cyan.
- **Tableaux :** en-têtes bleu nuit plus fins, lignes alternées douces, sous-totaux soulignés en cyan.
- **Pied de page :** numéro de page dans une pastille.

**Classeur Excel :**
- **Police :** Segoe UI.
- **Titres de feuilles :** Segoe UI Light 18.
- **Palette :** bleu nuit à la place du bleu standard.
- **Onglets colorés par famille :**
  - pilotage : nuit ;
  - devis : cyan ;
  - prix : violet ;
  - planning : corail ;
  - contrôles : ambre ;
  - détail : gris-bleu.

## 4 duodenonagies-quindecies. Guide utilisateur : édition soignée (0.82.0)

- **Sommaire :** numéros de page alignés à droite. Chaque ligne est un lien cliquable vers son chapitre.
- **Chapitres :** chacun ouvre sur un chapeau en italique fin, qui dit en une phrase ce que le lecteur va apprendre.
- **Typographie calibrée :** corps 9,8 pt, interligne 1,42, marges latérales de 46 pt, espacement régulier entre les blocs.
- **Auteur :**
  - carte de contact bleu nuit avec le lien LinkedIn cliquable de Daniel AMISI RIDVAN, aussi repris sur la couverture ;
  - nouvelle quatrième de couverture bleu nuit : promesse du logiciel, auteur, lien LinkedIn et version.
- **Schéma du parcours :** recoloré en nuit et cyan.

## 4 duodenonagies-sedecies. Guide : présentation de l'auteur d'après son CV (0.83.0)

« Le mot de l'auteur » présente Daniel AMISI RIDVAN :
- **Carte d'identité :** ingénieur civil BTP, coordination Architecture · Structure · MEP, BIM et supervision de projets ; Autodesk Certified Instructor ; Kinshasa ; lien LinkedIn.
- **Chiffres clés :** dans la construction depuis 2019 ; plus de 40 ingénieurs et architectes formés ; 6 pays africains ; 4 chantiers supervisés en parallèle ; 60 jours d'avance sur l'échéance contractuelle.
- **Sections :** Parcours, Ma vision des projets, Ma manière de gérer un projet, et Pourquoi un outil comme DanCI pour les utilisateurs de Revit.
- **Fin de page :** signature et outils pratiqués et enseignés.

La couverture et la quatrième de couverture reprennent son titre. Le téléphone ne figure pas dans le guide.

## 4 duodenonagies-septendecies. Guide : photo et démarche de l'auteur (0.84.0)

- **Photo :** la photo de l'auteur, reprise de son CV et recadrée en cercle, figure dans la carte d'identité. Elle est incorporée dans l'extension (ressource de DanCI.BOQ.Export).
- **Nouvelle section « Les questions qui ont fait naître DanCI » :**
  - les quatre questions de l'auteur, présentées en cartes ;
  - le constat du travail répété ;
  - une citation mise en avant : « L'ingénieur ne recherche pas simplement des raccourcis… » ;
  - le parcours Conception › Quantités › Planification › Budget › Suivi des coûts ;
  - les bénéfices, et la phrase de conclusion dans un bandeau nuit.

## 4 duodenonagies-duodevicies. Guide : présentation complète de l'auteur (0.85.0)

Le mot de l'auteur reprend désormais tous les éléments importants du CV :
- **Mastère en cours :** Mastère Spécialisé Avancé en énergies renouvelables et durabilité dans le bâtiment (Tech Global University, 2026-2028), sur la carte d'identité et dans les formations.
- **Expériences et références de projets :** frise chronologique de CPA, SCAN AFRICA, ELK'S CONSTRUCT, BLACKTHARI / PDLT, HIGH TEC, TRAMINCO (Banque mondiale / UNOPS) et de l'agence Selmani Stanis.
- **Domaines d'expertise :** six cartes, de la coordination multidisciplinaire à la conception et aux calculs.
- **Formation et certifications :** INBTP, IBTP, Autodesk Certified Instructor, PMBOK, modélisation financière, IA appliquée.
- **La famille d'outils DanCI :** DanCI — Métré & BOQ, DanCI Hangar BIM (structures métalliques simples et complexes), CivilPlan (gestion des projets), DanCI Structural Studio (plans de ferraillage automatiques dans Revit).
- **Langues.**

## 4 duodenonagies-undevicies. Guide : e-mail de l'auteur (0.86.0)

- Les adresses ridvadany@gmail.com et ridvadany@outlook.com, cliquables, apparaissent dans la carte d'identité de l'auteur et sur la quatrième de couverture.
- L'adresse principale figure aussi en pied de couverture.

## 4 duodenonagies-vicies. Guide : la question fondamentale APD / DAO (0.87.0)

Le guide ajoute une cinquième question : « comment produire, à partir d'une seule maquette, les livrables d'un Avant-Projet Détaillé (APD) et d'un Dossier d'Appel d'Offres (DAO) ? ».

Un tableau en deux colonnes reprend chaque livrable, avec une étiquette :
- **DanCI :** métré quantitatif détaillé et BPU, cadre du DQE, projet de calendrier d'exécution.
- **En partie :** CSTD, dont le BOQ descriptif fournit la base.
- **Hors DanCI :** plans d'exécution, plans des réseaux, PGES, clauses environnementales et sociales.

## 4 duodenonagies-unvicies. Guide : vision de l'auteur reformulée (0.88.0)

- Dans « Ma vision des projets », la phrase sur le positionnement de l'auteur devient : « Ingénieur concepteur, je conçois les ouvrages, puis je contrôle, je coordonne et je fais aboutir les livrables d'un portefeuille de projets. »

## 4 duodenonagies-duovicies. Page de garde du devis au style « chic » (0.89.0)

- **Fond (thème futuriste) :** le même que la couverture du guide : dégradé nuit, halo cyan, trame de plan et silhouette d'immeuble en filets, placée sous les cartes.
- **Titre :** « BORDEREAU DES QUANTITÉS & DEVIS ESTIMATIF » en petites capitales cyan ; titre du projet en grands caractères fins, souligné d'un filet dégradé ; sous-titre en italique fin.
- **Nom de l'entreprise et indice :** nom de l'entreprise en caractères fins, indice dans une étiquette arrondie.
- **Cartes :** les cartes du projet et la fiche client sont arrondies, avec des légendes en petites capitales.
- **Montant TTC :** en grands caractères fins, dans un encadré arrondi.
- **Thème classique :** il garde ses couleurs claires, avec les mêmes formes.

## 4 duodenonagies-trevicies. Tableau de bord du PDF au style « chic » (0.90.0)

- **Planche du tableau de bord :** celle du PDF, de l'Excel et de la vue « planche » de la fenêtre.
  - Panneaux en dégradé nuit, aux coins plus arrondis, avec un liseré cyan discret.
  - Titres en capitales fines espacées, soulignés d'un filet dégradé centré.
  - « Dynamique du devis » en grands caractères fins, avec son filet ; le nom du projet en cyan clair.

## 4 duodenonagies-quattuorvicies. Suivi de chantier : le réalisé face au planifié (0.91.0)

**Relevé sur la maquette.** Le nouvel onglet « Suivi de chantier » relève l'état du terrain élément par élément :
- **Saisie depuis Revit :** sélection dans Revit (éléments des liens compris, avec Tab), puis « Réalisé », « En cours » (avec un %, 50 % par défaut) ou « Non commencé ».
- **Saisie depuis le tableau :** une ligne (tâche, lot ou niveau) relève tous ses éléments d'un coup.
- **Enregistrement :** les relevés sont datés et enregistrés dans le fichier projet (« suivi »).

**Valeur acquise à la date d'état :**
- **Délais :** budget, valeur planifiée, valeur acquise, écart de délai, SPI et fin prévisionnelle.
- **Coûts :** les dépenses réelles se saisissent par lot ; elles donnent l'écart de coût, le CPI et l'estimation à l'achèvement. Le CPI du projet ne porte que sur les lots dont la dépense est saisie.
- **Détail :** par niveau, par lot et par tâche.
- **Gantt :** l'avancement réel relevé alimente le Gantt (Réel %, retards), sauf saisie manuelle.

**Vue 3D.** La vue « DanCI — Suivi de chantier » colore chaque élément (après confirmation, annulable par Ctrl+Z) :

| État | Couleur |
|---|---|
| Réalisé | vert |
| Réalisé en avance | bleu |
| En cours | jaune |
| En retard (prévu, non commencé) | rose |
| À venir | gris |

« Sélectionner les retards » sélectionne dans Revit les éléments en retard.

**Exports :**
- **PDF :** une page « Suivi de chantier » (indicateurs, avancement par niveau et par lot, tâches en retard).
- **Excel :** une feuille « Suivi de chantier », avec ses formules.
- **Guide :** un nouveau chapitre 14.

## 4 duodenonagies-quinvicies. Plans du dossier APD extraits de la maquette (0.92.0)

**Extraction des vues.** Le dossier de conception (PDF et Excel) ne se limite plus à la vue 3D et à un plan par niveau. Il extrait aussi les vues existantes de la maquette :
- les coupes ;
- les façades ;
- les détails : vues de détail et vues de dessin, par exemple les détails de paillasses ou les schémas unifilaires dessinés ;
- les plans des réseaux : vues en plan électricité, plomberie et ventilation / CVC.

Le nombre de vues est limité par famille pour que le dossier reste lisible. Rien n'est créé dans le modèle.

**Guide.** Le tableau APD / DAO l'indique :
- **DanCI :** plans d'exécution, plans des réseaux et CSTD (depuis le BOQ descriptif), en plus du métré, du BPU, du DQE et du calendrier.
- **À joindre :** le PGES et les clauses environnementales et sociales, propres au site et au CGES du projet.

## 4 duodenonagies-sexvicies. Diagramme du suivi dans Revit (0.93.0)

Le panneau « Diagramme » de Revit a un nouveau mode « Suivi », qui se met à jour à chaque relevé.

**État des éléments.** Cinq barres donnent l'état des éléments à la date d'état : réalisé, réalisé en avance, en cours, en retard, à venir.
- Chaque barre affiche le nombre d'éléments et une explication.
- Un clic isole ces éléments dans la vue active ; ⊙ les sélectionne.

**Avancement.** Une barre par niveau, puis une par lot, montre l'avancement réel.
- La longueur de la barre est l'avancement réel.
- Le texte compare au prévu et donne l'écart en valeur et le SPI.
- Rouge : en retard ; vert : dans les temps.

**Résumé et légende.** Le projet est résumé en tête (réel / prévu, écart, SPI). Une légende « Comment lire » explique le fonctionnement.

Le guide (chapitre 14) décrit ce mode.

## 4 duodenonagies-septemvicies. Suivi de chantier simplifié : une ligne par tâche du planning (0.94.0)

**Une ligne par tâche.** L'onglet « Suivi de chantier » reprend exactement les tâches du planning, niveau par niveau. Chaque ligne donne les dates prévues et l'avancement prévu à la date d'état.

**La saisie.** L'utilisateur dit le % réalisé de chaque tâche : il tape une valeur, ou clique 0, 25, 50, 75 ou « 100 ✓ ». C'est la même donnée que la colonne Réel % du Gantt, enregistrée dans le projet.

**L'analyse de DanCI.** Il déduit l'état de chaque tâche :

| État | Condition |
|---|---|
| Réalisé | 100 % |
| Réalisé en avance | 100 % alors que la tâche n'était pas encore prévue |
| En retard | réalisé inférieur au prévu de plus de 5 points |
| En cours | commencée |
| Pas encore fait | prévue plus tard |
| Non réalisé | à la fin du projet, moins de 100 % |

DanCI calcule aussi l'écart en points et en valeur, et la fin prévisionnelle. Chaque élément de la maquette prend l'état de sa tâche.

**Sur la maquette.** La vue 3D du suivi et le diagramme de Revit (mode Suivi) montrent ce qui est réalisé, en cours, en retard, pas encore fait ou non réalisé. Un double-clic sur une tâche sélectionne ses éléments dans Revit.

**Simplicité.** Les indicateurs principaux sont : prévu, réalisé, écart, tâches en retard, fin prévisionnelle. Le détail en valeur (valeur planifiée, valeur acquise, dépenses réelles) est replié sous le tableau.

## 4 duodenonagies-duodetricies. Suivi : diagramme « Fait / reste à faire » (0.95.0)

Au-dessus du tableau du suivi, une barre montre la part du montant du projet (à défaut, des durées) :
- **Fait :** vert.
- **Reste à faire :** en cours (jaune), en retard (rose), pas encore fait (gris) et non réalisé en fin de projet (bordeaux).
- **Trait blanc :** il marque le prévu à la date d'état.

Le pourcentage fait et reste à faire est affiché en titre, avec une légende chiffrée. Le guide (chapitre 14) décrit ce diagramme.

## 4 duodenonagies-quattuortricies. Tableau de bord manipulable : planche cliquable et Excel interactif (0.96.0)

La planche « Dynamique du devis » n'est plus une simple image.

**Dans la fenêtre**, des zones actives sont posées sur la planche ; elles s'éclairent au survol et une bulle donne le chiffre exact :
- **Barre ou ligne de lot :** le clic ouvre le BOQ filtré sur ce lot ; le clic droit sélectionne ses éléments dans Revit.
- **Article du Pareto :** le clic ouvre l'article dans le BOQ.
- **Quantité clé :** le clic sélectionne les éléments dans Revit.
- **Voyants, santé, statut, audit :** le clic ouvre l'endroit à corriger.

**Dans Excel**, une nouvelle feuille « Tableau interactif » suit la Synthèse visuelle. On choisit un niveau et un lot dans deux listes déroulantes ; ces calculs suivent alors le choix :
- le montant HT de la sélection et sa part du total ;
- le nombre d'articles et les articles sans prix ;
- deux graphiques natifs : montant par lot et montant par niveau.

À droite, un tableau de données filtrable donne, par niveau, lot et article : la quantité, le PU et le montant (formule). La feuille « Synthèse visuelle » porte des liens vers chaque partie.

## 4 duodenonagies-quinquetricies. Suivi : interface plus aérée, filtres rapides (0.97.0)

L'onglet Suivi de chantier laisse la place au tableau des tâches :
- **Bandeau compact :** date d'état, boutons « Vue 3D du suivi » et « Sélectionner les retards », indicateurs (prévu, réalisé, écart, retards, fin prévisionnelle) et diagramme « Fait / reste à faire » tiennent sur deux lignes.
- **Légende et explications repliées :** le bouton « ⓘ Légende et explications » les déplie (couleurs des états, détail du diagramme, notes de calcul).
- **Filtres « Afficher » :** Toutes, En retard, En cours, Pas encore fait, Réalisé, avec le nombre de tâches de chacun. Le tableau ne garde que les tâches choisies, toujours groupées par niveau.

## 4 duodenonagies-sexetricies. Suivi : grand diagramme « Fait / reste à faire » (0.98.0)

Dans l'onglet Suivi de chantier, le diagramme « Fait / reste à faire » est agrandi et occupe toute la largeur du bandeau :
- un titre en grand ;
- une barre épaisse, avec les pourcentages lisibles et le trait blanc du prévu à la date ;
- une légende chiffrée juste en dessous.

Si la fenêtre est étroite, il se réduit sans être coupé.

## 4 duodenonagies-septetricies. Thème clair respecté dans tous les onglets (0.99.0)

En style classique (interface claire), certains onglets gardaient un fond bleu nuit. C'était le cas du BOQ descriptif, du planning et du suivi.

Leurs couleurs étaient écrites « en dur ». Elles suivent maintenant le thème choisi :
- **Éléments concernés :** bandeaux de titre, cartes d'indicateurs, en-têtes de niveau et de lot, textes, barres et filtres.
- **En classique :** fond blanc ou bleu très pâle, texte foncé.
- **En futuriste :** inchangé.

Seuls le tableau de bord, le panneau Diagramme et le Studio 4D restent volontairement sombres.

## 4 duodenonagies-octotricies. Situations de travaux : décomptes mensuels (0.100.0)

Le nouvel onglet « Situations de travaux » transforme l'avancement du Suivi de chantier en facture de situation, à la date d'état.
- **Articles :** chaque article du BOQ prend l'avancement des tâches qui le portent (lot × niveau), pondéré par les montants. Le cumul % est corrigeable article par article ; un crayon signale la correction.
- **Clauses du marché :** retenue de garantie, avance de démarrage avec sa plage de remboursement, coefficient de révision K et pénalités de la période. Elles sont enregistrées dans le fichier projet.
- **Décompte :** travaux cumulés (majorations du devis comprises), part de la période, révision, retenue, remboursement de l'avance, pénalités, TVA, déjà payé et **montant à payer TTC**.
- **Enregistrer la situation :** la situation est figée dans le projet et déduite de la suivante. Elle reste corrigeable tant que la suivante n'existe pas.
- **Exports :**
  - PDF : page « Situation de travaux n° k », avec les articles par lot, le décompte et les visas.
  - Excel : feuille « Situation de travaux ». Les cumuls % et les clauses y sont modifiables (cellules jaunes) ; le décompte se recalcule par formules.
- **Correction :** depuis l'ajout de l'onglet Suivi, les liens du tableau de bord vers « Paramètres du projet » ouvraient le Suivi. Ils ouvrent de nouveau les Paramètres.

## 4 duodenonagies-novemtricies. Charte de modélisation et contrôle de la maquette (0.101.0)

**La charte.** Elle fixe 14 exigences pour que la maquette Revit donne un métré juste : niveaux, cotes des niveaux, matériaux, pas d'éléments génériques, classe de béton, armatures ou ratio, profilés, ossature en catégories structurelles, pièces placées et fermées, murs à hauteur liée, pas de doublons, quantités classées, liens chargés, part mesurée.

Chaque exigence dit ce qu'il faut, pourquoi, et comment corriger dans Revit. Elle a aussi un poids dans la note. Le document « Charte de modélisation DanCI » (PDF) est fourni avec l'extension ; la fenêtre peut aussi le générer avec le contrôle de la maquette.

**Le contrôle.** À chaque analyse, la maquette est notée sur 100 en haut de l'onglet Audit :
- **Lecture de la note :** conforme = tout le poids, à vérifier = la moitié, à corriger = rien.
- **Verdict :** prête (85 et plus), à vérifier (60 à 84), à reprendre (moins de 60).
- **Liste des exigences :** les points à corriger viennent en tête. Le bouton « Sélectionner » montre les éléments dans Revit.
- **Exports :** page « Contrôle de la maquette » dans le PDF du devis, feuille du même nom dans l'Excel.

Le contrôle s'appuie sur le métré et l'audit existants : il ne change ni les quantités ni le devis.

## 4 duodenonagies-quadraginta. Bibliothèque de prix partagée de l'entreprise (0.102.0)

Une seule bibliothèque de prix sert à tous les postes. C'est un fichier JSON placé sur un dossier commun (serveur, Autodesk Docs, OneDrive…).

**Fonctionnement :**
- **Ordre des prix :** bibliothèque du projet (si elle existe), puis bibliothèque de l'entreprise, puis bibliothèque de l'installation.
- **Copie locale :** chaque poste en garde une. Hors réseau, la dernière copie est utilisée, avec un avertissement et sa date.
- **Régions :** la bibliothèque porte des coefficients par région (ex. Lubumbashi × 1,12). Chaque projet choisit sa région, enregistrée dans le fichier projet.
- **Lecture seule pour tous :** une saisie de prix va dans la bibliothèque du projet, jamais dans celle de l'entreprise.
- **Écarts :** une liste montre les prix du projet qui s'écartent de ceux de l'entreprise, du plus grand écart au plus petit.
- **Gestionnaires :** seuls les comptes Windows listés dans le fichier publient.

**Publication :** elle ajoute les prix nouveaux ou modifiés du projet, ramenés hors coefficient de région. Chaque publication crée une sauvegarde datée, passe la version à +1 et inscrit la date, l'auteur et une note au journal. Si quelqu'un a publié entre-temps, elle est refusée.

**Mise en place :** dans Paramètres du projet > Prix unitaires > Bibliothèque de l'entreprise, avec les boutons « Créer… », « Choisir… » et « Retirer ». Un poste sans bibliothèque d'entreprise fonctionne comme avant.

## 4 duodenonagies-quadraginta-unum. Administration de la bibliothèque de l'entreprise (0.103.0)

Dans Paramètres du projet > Prix unitaires > Bibliothèque de l'entreprise, l'écran « Administration de la bibliothèque » n'est visible que des gestionnaires. Il permet de :
- **renommer** la bibliothèque ;
- **gérer les gestionnaires :** ajouter ou retirer des comptes Windows ;
- **gérer les régions :** ajouter, renommer ou retirer des régions et leurs coefficients.

**Contrôles à l'enregistrement :**
- au moins un gestionnaire ;
- un gestionnaire ne peut pas se retirer lui-même ;
- les régions sont nommées, sans doublon, avec un coefficient de 0,5 à 3 ;
- l'enregistrement est refusé si la bibliothèque a été modifiée entre-temps.

Chaque enregistrement crée une sauvegarde datée, passe la version à +1 et ajoute une ligne au journal. Le journal des 15 dernières modifications est visible de tous.

## 4 duodenonagies-quadraginta-duo. Licence, installation entreprise et signature de code (0.104.0)

**Licence.** Une licence est un fichier « .danci-licence » signé par l'éditeur (RSA 3072 bits, SHA-256). Seule la clé publique est intégrée à l'extension. La clé privée et l'outil « DanCI-Licences » (projet tools/DanCI.LicenseTool) restent chez l'éditeur, hors du dépôt.
- **Types :** entreprise (tous les postes), poste (liée au code du poste) et évaluation (avec date de fin).
- **Essai :** 30 jours au premier lancement.
- **Sans licence valide, rien n'est bloqué :** les exports portent la mention « version d'évaluation » (page de garde et pied de page du PDF, page de garde et pied d'impression de l'Excel) et un badge s'affiche dans la fenêtre.
- **Installation :** sous-onglet Paramètres du projet > Licence, avec l'état de la licence, le bouton « Installer une licence… » et le code du poste.
- **Refus :** une licence modifiée, expirée ou attribuée à un autre poste est refusée.

**Installation entreprise.** Options d'Installer.ps1 :
- -TousUtilisateurs (administrateur, dans %ProgramData%\Autodesk\Revit\Addins) ;
- -Silencieux ;
- -Licence ;
- -BibliothequeEntreprise (réglage du poste, lu à défaut du réglage de l'utilisateur).

L'installateur garantit une seule installation par poste et affiche l'état de la signature numérique. La désinstallation couvre les deux emplacements. La notice DEPLOIEMENT_ENTREPRISE.txt (Intune, SCCM, stratégie de groupe) est jointe au paquet.

**Signature de code.** tools/signature/Signer-DanCI.ps1 signe et vérifie toutes les DLL DanCI.* (signtool, SHA-256, horodatage), avec un certificat .pfx, un certificat du magasin Windows (jeton USB) ou un certificat interne auto-signé. Le certificat reconnu publiquement s'achète auprès d'une autorité de certification ; il n'est pas fourni.

## 4 duodenonagies-quadraginta-tres. Rôles et circuit de validation du devis (0.105.0)

En tête de l'onglet Validation, le devis passe par trois étapes : métré (métreur), prix (économiste) et validation (responsable).
- **Visa :** il enregistre le compte Windows, la date, l'indice, les totaux, l'empreinte du métré et celle des prix (prix unitaires, majorations et TVA, sans les quantités).
- **Péremption :** si les quantités ou les prix changent, les visas concernés deviennent « périmés » et le devis n'est plus « validé ».
- **Ordre imposé :** une étape ne se vise que si la précédente est visée sur le devis actuel. « Demander une correction » exige un commentaire.
- **Équipe du projet :** les comptes par rôle sont enregistrés dans le fichier projet. Un rôle vide est ouvert à tous. Seuls les responsables modifient l'équipe. La règle des quatre yeux est cochée par défaut.
- **Journal :** il est complet et n'est jamais effacé.
- **Exports :**
  - PDF : mention « Devis VALIDÉ par … » ou « PROJET DE DEVIS — non validé » sur la page de garde et la page des signatures, avec les visas datés.
  - Excel : feuille « Circuit de validation ».
  - Sans circuit utilisé, les exports sont inchangés.

## 4 duodenonagies-quadraginta-quattuor. Métré des maquettes IFC (0.106.0)

Le bouton « Analyser un IFC… » métre un fichier IFC2x3 ou IFC4 (ArchiCAD, Tekla, Allplan, Revit…) sans l'ouvrir dans Revit.

**Lecture du fichier :** le lecteur STEP (Core/Ifc) lit les entités, les échappements de texte (\X2\…), les unités (SI avec préfixes, ou impériales), les niveaux (IfcBuildingStorey) et les matériaux (couches, profils, constituants). Il lit aussi les quantités de base (IfcElementQuantity Qto_*) et les propriétés de quantité des logiciels (par exemple la masse dans un jeu de propriétés Tekla).

**Conversion en quantités DanCI :** les éléments reçoivent les mêmes catégories et natures que l'extraction Revit :
- **Béton :** volume, et coffrage déduit (marqué estimé).
- **Maçonnerie :** surface.
- **Acier :** masse.
- **Revêtements :** sols, couverture, plafonds.
- **Réseaux :** longueurs.
- **Portes, fenêtres et appareils :** comptage.

Le catalogue, les prix, le BOQ par niveau, le planning, l'audit, le contrôle de la maquette et les exports s'appliquent sans changement.

**Ce qui n'est jamais inventé :** un élément sans quantité exportée n'est pas métré ; il est signalé dans l'audit (IFC_SANS_QUANTITES), avec le réglage d'export à cocher. Aucune géométrie n'est calculée.

**Exports et aperçu :** ils fonctionnent comme pour Revit, et les fichiers sont créés à côté du fichier IFC.

## 4 duodenonagies-quadraginta-quinque. Devis au format Word (0.107.0)

Le bouton « Exporter Excel / PDF / Word » crée aussi **<projet>_Devis.docx**, un devis entièrement modifiable dans Word (ou LibreOffice).

**Contenu :** il reprend les mêmes données que le PDF :
- page de garde : logo, émetteur, projet, image du modèle, maître d'ouvrage, indice, date, montant TTC ;
- note de méthode ;
- BOQ par niveau ou par lot, avec sous-totaux ;
- bordereau des prix unitaires, avec les prix en toutes lettres ;
- hypothèses à valider ;
- récapitulatifs par niveau et par lot, totaux, montant en lettres ;
- conditions de l'offre, visas du circuit de validation et cases de signature.

En-tête et pied de page : projet, indice, version, empreinte du métré et numéros de page.

**Ce qui n'est jamais inventé :** un prix manquant reste « — » ou « À CHIFFRER », et l'avertissement « MINORANTS » apparaît comme dans le PDF.

**Sans Word installé :** le fichier est écrit avec Open XML (bibliothèque déjà fournie avec ClosedXML). Un test vérifie qu'il respecte le schéma Office, pour que Word l'ouvre sans proposer de « réparation ».

**Ce qui reste dans le PDF seulement :** le code QR, le tableau de bord, les pages de conception, le Gantt, le suivi, la situation et la charte. Le Word est fait pour être retouché, le PDF pour être signé.

**Correction du Studio 4D :** le message « The type initializer for ChartServer threw an exception » venait du format des arêtes, créé hors du rendu de Revit. Il est maintenant créé pendant le rendu.

## 4 duodenonagies-quadraginta-sex. Fenêtre réorganisée par étape du travail (0.108.0)

La bande de 16 onglets sur deux rangées est remplacée par une **navigation à gauche**, rangée dans l'ordre du travail :

| Étape | Pages |
|---|---|
| Pilotage | Tableau de bord |
| 1 Maquette | Audit et contrôle, Matériaux, Exclus |
| 2 Métré | BOQ, Par niveau, BOQ descriptif, Forfaits |
| 3 Prix & devis | Bordereau des prix (BPU), Sous-détail des prix, Temps unitaires, Validation et visas |
| 4 Planning | Planning des travaux et 4D |
| 5 Chantier | Suivi de chantier, Situations de travaux |
| Projet | Paramètres du projet |

**Autour des pages :**
- **En-tête :** bandeau de marque (DanCI, Métré & BOQ, Dan Consult Intelligence), projet, état et licence, avec les quatre actions principales (Analyser, Analyser un IFC…, Aperçu…, Exporter Excel / PDF / Word).
- **Barre « Périmètre » :** tout ce qui définit l'analyse (portée, niveaux, phase, démolitions, liens RVT) sur une seule ligne.
- **Colonne de gauche :** sous la navigation, deux cartes. « Bibliothèque de prix » regroupe Saisir, Choisir, Installation et le modèle Excel. « Dans Revit » regroupe la vue 3D colorée, le diagramme, les nomenclatures, l'écriture des codes et le guide illustré.
- **Fil d'Ariane au-dessus de chaque page :** étape, nom de la page, et une phrase qui dit à quoi elle sert.
- **Pied de devis :** totaux en tuiles (travaux HT, majorations, total HT, TVA) et TTC mis en avant.

**Rien ne change dans le fonctionnement :** les index des onglets sont conservés pour le code, l'autotest et les captures. Le style clair et le style sombre suivent les mêmes couleurs.

**Correction :** le « Guide illustré » capturait de mauvaises pages depuis l'ajout du suivi et des situations (index décalés). Il capture maintenant les bonnes.

**Guide utilisateur :** les illustrations de la fenêtre montrent la nouvelle disposition, et les repères numérotés sont mis à jour.

## 4 duodenonagies-quadraginta-septem. Bouton « Devis Word » (0.108.1)

Un bouton **« Devis Word »** apparaît dans l'en-tête, à gauche de « Exporter Excel / PDF / Word », et dans la fenêtre d'aperçu. Il crée seulement **<projet>_Devis.docx**, avec la vue 3D du modèle en page de garde, puis l'ouvre aussitôt dans Word (ou le traitement de texte par défaut).

Il fonctionne aussi après une analyse IFC : le fichier est alors créé à côté de l'IFC.

L'export complet (Excel, PDF, Word, planning, CSV) reste sur le bouton vert, et son message cite maintenant le devis Word.

## 4 duodenonagies-quadraginta-octo. Icônes de l'interface (0.109.0)

Chaque page de la navigation a son **icône vectorielle**, dans une tuile à la couleur de la page. La tuile est discrète au repos, s'éclaire au survol, puis devient pleine, avec une ombre et une icône sombre, sur la page affichée.

Voici les icônes :
- Tableau de bord : tuiles.
- Audit : bouclier coché.
- Matériaux : couches.
- Exclus : sens interdit.
- BOQ : liste.
- Par niveau : bâtiment à étages.
- BOQ descriptif : document.
- Forfaits : étiquette.
- BPU : billet.
- Sous-détail : camembert.
- Temps unitaires : horloge.
- Validation : sceau coché.
- Planning : barres de Gantt.
- Suivi : casque de chantier.
- Situations : reçu.
- Paramètres : réglages.

**Ailleurs dans la fenêtre :**
- **Fil d'Ariane :** l'icône de la page en tuile pleine.
- **Boutons principaux :** Analyser (lecture), Analyser un IFC (cube), Aperçu (œil), Devis Word (document), Exporter (téléchargement).
- **Cartes « Bibliothèque de prix » et « Dans Revit » :** une icône devant leur titre.

**Une seule source pour les tracés :** `Core/Model/UiIcons.cs` (grille 24 × 24, remplissage non nul). La fenêtre WPF les lit, ainsi que les illustrations du guide (SVG). Aucune image ni police d'icônes n'est ajoutée au paquet.

## 4 duodenonagies-quadraginta-novem. Nom corrigé, marque et progression (0.110.0)

**Nom corrigé :** l'éditeur est **Dan Consult Intelligence**, et non « Intelligente ». La correction porte sur :
- la fenêtre ;
- la fiche Entreprise par défaut ;
- les manifestes Revit ;
- les propriétés du paquet ;
- le guide.

Si une fiche « Notre entreprise » a déjà été enregistrée avec l'ancien libellé, corrigez-la dans Paramètres du projet > Notre entreprise.

**En-tête :** une tuile de marque, en dégradé cyan / violet avec un léger halo, montre un bâtiment à étages devant « DanCI ».

**Progression du travail :**
- **Fil d'Ariane :** il affiche « ÉTAPE n SUR 5 » et cinq pastilles à la couleur de la page. Les étapes atteintes sont pleines et l'étape en cours est allongée.
- **Navigation :** la pastille numérotée de l'étape en cours s'allume en dégradé.

**Barre « Périmètre » :** une icône de cible est ajoutée devant le libellé.

## 4 duodenonagies-quinquaginta. Bande défilante du tableau de bord (0.111.0)

En haut du tableau de bord, une **bande d'information défilante** fait passer en continu les informations essentielles du projet :
- le projet ;
- la note de santé ;
- les tuiles chiffrées : travaux HT, TTC, coût au m², prix renseignés, fiabilité, audit, ratio acier ;
- le nombre de lots chiffrés et les trois premiers lots avec leur part ;
- les quantités clés ;
- le planning (jours ouvrés, dates) ;
- les premiers voyants ;
- la date de l'analyse.

**Présentation :** un badge « DanCI LIVE », en dégradé avec un point qui pulse, se trouve à gauche. Chaque information est précédée d'un losange lumineux à sa couleur, et les deux bords de la bande sont en fondu.

**Défilement :** il est continu et sans couture (la liste est doublée), à vitesse constante. Le survol de la bande met le défilement en pause.

**Origine des valeurs :** tout vient de la dernière analyse. Une valeur absente (« — ») n'est pas affichée, et rien n'est inventé. La bande n'apparaît qu'après une analyse.

Les autres pages et le reste du tableau de bord ne changent pas.

## 4 duodenonagies-quinquaginta-unum. Licence nominative liée au PC, sans Internet (0.112.0)

**Fonctionnement pour le client :**
- **Essai :** 15 jours, toutes les fonctions, exports marqués « version d'évaluation ».
- **Fenêtre « Activer DanCI » :** elle s'affiche avant la fenêtre Métré & BOQ tant que DanCI n'est pas activé. Le client y saisit son nom et son e-mail, et le code du PC est lu automatiquement.
- **Demande :** « Envoyer ma demande par e-mail » (mailto vers l'éditeur) ou « Copier la demande » pour WhatsApp.
- **Clé :** l'éditeur crée une **clé** (`DANCI-CLE:` suivi de quelques lignes) avec DanCI-Licences. Le client la colle **en ressaisissant le même nom et le même e-mail**.
- **Après l'essai :** DanCI ne s'ouvre qu'avec une licence valide pour ce PC.

**Règles de la licence :**
- **Format 2 :** nom et e-mail sont dans la signature, et ils sont comparés à ceux saisis. Majuscules et espaces en trop sont ignorés.
- **Plusieurs PC :** une même clé peut lister plusieurs codes PC (licence entreprise).
- **Durée :** annuelle ou à vie. Rappel 30 jours avant la fin, puis **7 jours de grâce**, puis blocage.
- **Horloge :** un recul de plus de 2 jours sous la dernière date d'utilisation est détecté, et DanCI refuse de s'ouvrir.
- **Pied de page :** le nom du titulaire apparaît dans le PDF et le Word.
- **Anciennes licences :** les fichiers format 1 (par exemple la licence de l'éditeur) restent valides.

**DanCI-Licences :** un menu propose nouvelle licence, renouvellement, transfert et vérification.
- L'outil lit tout seul la demande collée.
- Il affiche la clé et la copie dans le presse-papiers.
- Il la range dans `Cles_emises\` et complète `Registre_licences_DanCI.csv`.
- Les dates sont écrites sans fuseau horaire. Une clé a été vérifiée avec des fuseaux de Kinshasa, Los Angeles et Tokyo.

**Guide de l'éditeur :** il est réécrit et contient toutes les procédures :
- vente sur 1 PC et sur plusieurs PC ;
- renouvellement et transfert ;
- correction d'un nom ou d'un e-mail, et démonstration ;
- les messages affichés chez le client et que faire ;
- le registre ;
- les limites de la protection ;
- les fiches à remplir.

**Déploiement :** l'installateur copie aussi un fichier `activation.json` placé à côté de la licence.

## 4 duodenonagies-quinquaginta-duo. Essai impossible à relancer en réinstallant (0.112.1)

La date de début d'essai et la dernière date d'utilisation sont écrites en **marques signées** (HMAC liée au code du PC) à quatre endroits que la désinstallation ne touche pas :
- `%AppData%\DanCI\BOQ\.danci-e` ;
- `%LocalAppData%\DanCI\.danci-e` ;
- `%ProgramData%\DanCI\BOQ\.danci-e`, commun à tous les comptes Windows du PC ;
- le registre `HKCU\Software\DanCI\BOQ`.

L'ancien `essai.json` en clair est lu aussi.

**Règles de lecture :**
- La date de début **la plus ancienne** l'emporte, et une marque supprimée est réécrite au lancement suivant.
- Une marque modifiée à la main ou copiée d'un autre PC est détectée, et l'essai est alors considéré comme terminé.

**Conséquences :** désinstaller puis réinstaller, supprimer un fichier ou changer de compte Windows ne redonnent pas d'essai.

**Limite :** un formatage complet du PC, ou l'effacement de toutes les marques par quelqu'un qui les connaît, permet de repartir de zéro.

## 4 duodenonagies-quinquaginta-tres. Envoi de la demande par Gmail ou WhatsApp (0.112.2)

Dans « Activer DanCI », l'étape 2 propose quatre moyens d'envoi :
- **Envoyer avec Gmail :** Gmail s'ouvre dans le navigateur, avec le destinataire, l'objet et la demande déjà remplis. C'est utile pour les clients sans logiciel de messagerie.
- **Envoyer par WhatsApp :** `wa.me` ouvre WhatsApp sur le numéro de l'éditeur (+243 971 850 675), avec le message déjà écrit.
- **Autre messagerie :** un lien mailto ouvre Outlook ou Courrier.
- **Copier la demande.**

Si un moyen ne s'ouvre pas, la demande est copiée automatiquement. Les liens sont vérifiés par un test.

## 4 duodenonagies-quinquaginta-quattuor. Licence de l'éditeur sans mention (0.112.3)

Avec la licence de l'éditeur (n° `DANCI-EDITEUR-…`), DanCI s'ouvre directement : pas d'essai, pas de fenêtre d'activation, pas de mention « version d'évaluation ». Le pied de page « licence : … » n'est plus imprimé sur ses propres documents.

Le kit personnel de l'éditeur (hors dépôt) contient :
- les paquets ETAPE1 à ETAPE3 ;
- sa licence ;
- `Activer_ma_licence_editeur.cmd`, qui la copie dans `%AppData%\DanCI\BOQ`.

## 4 duodenonagies-quinquaginta-quinque. Finitions visuelles (0.113.0)

- **Barres de défilement fines** dans toutes les fenêtres de DanCI : rail discret, curseur arrondi qui s'éclaire en cyan au survol et pendant le glissement. Elles sont définies dans le thème et valent pour le style clair comme pour le sombre.
- **Reflet lumineux** qui parcourt lentement le filet dégradé de l'en-tête, toutes les quelques secondes.
- **Icônes sur les tuiles de totaux :** travaux HT, majorations, total HT, TVA, et TTC en vert.
- **Signature** discrète en bas de la navigation : « DanCI version · Dan Consult Intelligence ».

## 4 duodenonagies-quinquaginta-sex. Maquette 3D interactive du BOQ (0.114.0)

- **Nouveau fichier d'export `<projet>_BOQ_3D.html`** : le bâtiment en 3D et le BOQ dans une seule page, qui s'ouvre d'un double-clic dans Chrome ou Edge, **sans Internet et sans Revit** (WebGL, aucune bibliothèque externe).
- **Ligne → 3D :** clic sur une ligne (ou un lot) du BOQ : ses éléments s'allument, les autres passent en transparence ou sont masqués ; recadrage automatique.
- **3D → ligne :** clic sur un élément : fiche (catégorie, famille : type, niveau, identifiant Revit, lien RVT) et ses lignes du BOQ, cliquables.
- **Excel :** feuille BOQ, colonne H « Maquette 3D » avec un lien « Voir en 3D » par ligne dessinée (`fichier.html#L=code`, et `&N=niveau` en BOQ par niveau). Aucun lien pour les forfaits et les lignes sans élément dessiné.
- **Lecture des formes (Revit) :** lecture seule, sans transaction ; éléments des liens RVT placés avec la transformation du lien ; pièces par leur volume (montrées seulement quand on les sélectionne) ; au-delà de 6 000 triangles par élément, de 1,5 million au total ou de 90 s de lecture : boîte englobante (« volume simplifié »), signalée dans les avertissements de l'export.
- **Taille :** sommets quantifiés sur 16 bits dans la boîte du modèle et dédoublonnés par élément (précision : étendue du modèle / 65 535, soit ~1,5 mm pour 100 m).
- **Limites honnêtes :** non testé dans Revit ici (testé avec un bâtiment d'essai) ; selon la version d'Excel, le lien peut ouvrir la page sans aller sur la ligne (recherche par n° d'article disponible) ; les quantités ne viennent jamais de la vue 3D. Pas de maquette pour l'analyse d'un fichier IFC (pas de lecture de formes IFC).

## 4 duodenonagies-quinquaginta-septem. Métré « seulement ce qui est modélisé » (0.115.0)

- **Couches des murs :** chaque matériau de chaque couche entre au BOQ. Enduits, peintures, carrelages → leurs articles (08.01, 08.02, 08.06) ; isolants → 08.07 ; toutes les autres couches → **nouvel article 08.16** « Autres couches des murs », une ligne par matériau et épaisseur (« Pierre de parement — 30 mm »), surface de la couche mesurée par Revit. L'âme porteuse (maçonnerie, béton) reste au gros œuvre. Réglage : `couches.couchesMursAuDevis`.
- **Enduits et peintures des murs :** comptés seulement s'ils sont dans une couche d'un mur. Les **finitions estimées sont désactivées** par défaut (`finitionsEstimees.actif: false`).
- **Plinthes :** seulement les plinthes **modélisées** (profils en relief, modèles génériques ou familles dont le nom contient « plinthe », longueur mesurée) → 08.04. Plus d'estimation par le périmètre des pièces (`secondOeuvre.plinthes: false`, `plinthesModelisees: true`, `motifsPlinthes`).
- **Dallage sur terre-plein :** hérisson (m³ = volume de la couche) et polyane (m²) comptés seulement s'ils sont des **couches du type de sol** (reconnus par `dallages.motifsHerisson` / `motifsPolyane`). Plus d'estimation par défaut. **Pas d'armatures par ratio** sur les dallages (`dallages.sansArmatures`), signalé dans les notes de l'analyse.
- **Coffrage des sols du premier niveau :** seules les **rives (abords)** sont coffrées, jamais la sous-face (posée sur le terrain). Sols concernés : types « terre-plein / dallage » et sols du niveau le plus bas portant des sols, sauf ceux détectés en élévation (`coffrage.solsPremierNiveauSurTerrePlein`).
- **Gros œuvre / Second œuvre :** le lot 06 Toiture – Couverture – Étanchéité (charpente, tôles) passe en **Gros œuvre**, avec terrassement, fondations, structure et maçonnerie. Tout le reste (enduits, peintures, finitions, menuiseries, réseaux) reste en Second œuvre.
- **Limites honnêtes :** non testé dans Revit ici (règles testées par des tests unitaires) ; une couche mal nommée (ex. « Matériau 1 ») va dans 08.16 sous son nom : renommez les matériaux de vos couches ; un sol du niveau le plus bas qui ne repose pas sur le terrain (vide sanitaire) doit être signalé par son type ou en désactivant le réglage.

## 4 duodenonagies-quinquaginta-octo. Classement gros œuvre / second œuvre, huisserie, charpente bois, carrelage par pièce (0.116.0)

- **Classement :** Gros œuvre = terrassement, fondations et semelles, murs (maçonnerie), poteaux, poutres, dalles et planchers, tout élément structurel, toiture (charpente bois + couverture en tôles). Second œuvre = enduits, peintures, carrelage de sol et mural, plinthes, plafonds, menuiseries, huisseries.
- **Huisserie séparée de la menuiserie :** nouveau **lot 13 « Huisserie »** (Second œuvre), rangé juste après le lot 07 Menuiseries. Chaque porte modélisée donne une porte (07.01) **et** une huisserie (13.01), mêmes dimensions de baie. Huisserie des fenêtres (13.02) désactivée par défaut (`menuiseries.huisseriesFenetres`). Planning : huisseries posées avec la maçonnerie du niveau, menuiseries après.
- **Charpente bois (06.05, m³) :** ossatures et poteaux en bois (type structurel Bois de la famille, classe du matériau Bois/Wood ou nom du matériau), modèles génériques nommés charpente/chevron/panne/ferme…, et couches en bois des toits. Volume mesuré sur la géométrie Revit. **Rien n'est estimé** : sans charpente modélisée, pas de ligne. Couverture 06.01 : tôles (ou matériau du modèle), surface réelle pente incluse.
- **Carrelage de sol par pièce (08.17) :** le revêtement modélisé dans un sol est réparti sur les pièces posées sur ce sol (surface de la pièce, une ligne « Salon 01 — Carrelage 40x40 » par pièce et par matériau). Pièce rattachée au sol de son niveau dont l'emprise contient le point de la pièce. Sols sans pièce : surface de la couche (08.03). Réglage `finitions.solsParPiece`.
- **Onglet Niveaux :** colonne « Corps d'état » dans la liste des éléments ; liste triée gros œuvre puis second œuvre (un mur et son enduit : « Gros œuvre + Second œuvre »).
- **Seules estimations restantes :** armatures (ratio) et coffrages des éléments en béton armé (plus béton de propreté, fouilles, remblai et évacuation des terres, déduits des fondations).
- **Limites honnêtes :** non testé dans Revit ici (règles testées par tests unitaires). Le rattachement pièce → sol utilise l'emprise (boîte) du sol : avec plusieurs sols superposés au même niveau, c'est le plus petit qui est choisi. La surface d'une pièce ne compte pas le carrelage sous les seuils de portes.

## 4 duodenonagies-quinquaginta-novem. Seuls le coffrage et les armatures sont estimés (0.117.0)

- **Plus rien d'estimé par défaut, sauf le coffrage et les armatures des éléments porteurs en béton armé** (armatures modélisées comptées telles quelles, sinon ratio kg/m³ marqué « Estimé »).
- **Désactivés par défaut** (réactivables dans `extraction.json`, marqués « Estimé » s'ils le sont) : fouilles des fondations (`terrassement.fouillesFondations`), volumes enterrés (`terrassement.volumesEnterres`), fouilles sous murs (`fouillesSousMurs.actif`), béton de propreté (`betonProprete.actif`), décapage, pleine masse, remblai et évacuation (`terrassementsGeneraux`).
- **Rappel (0.115.0)** : enduits, peintures, carrelages, faïence, plafonds, plinthes, hérisson et polyane ne sont comptés que s'ils sont modélisés (couches des murs et des sols, plinthes dessinées).
- Inchangé : un mur non structurel modélisé en béton reste métré en maçonnerie de blocs (élément du modèle, reclassé et signalé).

## 4 sexagies. Les anciens réglages du projet ne rallument plus les estimations (0.118.0)

- **Cause du problème :** en enregistrant les « Paramètres du projet », les versions précédentes recopiaient dans le projet TOUTES les cases du métré, y compris « estimer les finitions », « plinthes », « fouilles sous murs », « volumes enterrés », « pleine masse », « décapage », cochées par défaut à l'époque. Ces réglages du projet passant avant ceux de l'installation, les estimations revenaient malgré la 0.117.0.
- **Correction :** les réglages du projet portent maintenant une version. Ceux enregistrés avant 0.118.0 gardent tout (terrain naturel, ratios d'armatures, garde-corps…) SAUF ces cases « estimer », qui reprennent les valeurs de l'installation (désactivées). Une note « REGLAGES_PROJET_ANCIENS » l'indique dans l'audit. Une case cochée et enregistrée avec la nouvelle version est respectée.
- La fenêtre « Réglages du métré » affiche ces cases décochées par défaut.

## 4 sexagies-unum. Chaque mur avec le matériau du modèle (0.119.0)

- **Avant :** un mur NON structurel dont l'âme est en béton était compté en « blocs de ciment creux » (matériau réinterprété) et marqué « estimé ».
- **Maintenant :** il est compté avec **le matériau de son âme dans le modèle**, surface mesurée, **nouvel article 05.04** « Murs non porteurs en béton (matériau du modèle) », une ligne par type, sans coffrage ni armatures, statut « mesuré ». Une note de l'Audit (MUR_NON_STRUCTUREL_EN_BETON) liste ces types : si ce sont des blocs, mettez le matériau de l'âme à « Blocs de ciment creux 15 / 20 » dans Revit ; si ce sont des voiles porteurs, cochez « Structurel ».
- Les murs dont l'âme est en blocs (nom du matériau ou du type : bloc, parpaing, agglo…) restent en 05.01 / 05.02 selon l'épaisseur.

## 4 sexagies-bis. Nouvelle présentation : emblème, accueil, titre, menu, bande LIVE (0.120.0)

Étape 1 de la nouvelle présentation (aucun calcul ni aucune quantité n'est modifié) :

- **Emblème DanCI** en haut à gauche : hexagone, trois dalles (cyan, violet, orange), anneau qui tourne, étoile qui scintille.
- **Écran d'accueil** au premier lancement de la session (environ 3 s, un clic le ferme) : l'emblème se construit, les lettres D-a-n-C-I montent, barre de progression.
- **Grand titre de la page** : tuile d'icône à la couleur de l'onglet, fil d'Ariane (groupe › onglet), titre qui se « décode » à chaque changement d'onglet, trait lumineux.
- **Menu de gauche** : case « Rechercher… » (Ctrl+K ; Entrée ouvre le premier onglet trouvé, Échap efface) ; l'icône d'un onglet grossit au survol.
- **Bande DanCI LIVE** : barres qui dansent et ondes dans le badge ; à droite, pause / lecture, vitesse (1×, 2×, ½×) et horloge ; les alertes (⚠) clignotent en orange.
- Les animations sont coupées si Windows demande de les réduire. Non testé dans Revit dans cet environnement : la compilation seule est vérifiée.

## 4 sexagies-ter. Tableau de bord : bâtiment étage par étage et 4 graphiques animés (0.121.0)

Étape 2 de la nouvelle présentation. Aucun calcul n'est modifié : les visuels relisent l'analyse.

- **Le bâtiment, étage par étage** : un étage par niveau (classés par altitude), qui tombent l'un après l'autre à l'ouverture ; un rayon lumineux les balaye. Survol : l'étage s'allume et sa fiche s'affiche (montant HT, part du devis, éléments, articles, béton, 3 lots principaux, « * » si des prix manquent). Clic : onglet Niveaux sur ce niveau. Le bloc « sans niveau / forfaits » est indiqué en bas.
- **Béton par niveau** : m³ nets des articles en m³ des lots 02 et 03 (sans pertes).
- **Santé du devis et de la maquette** (radar) : prix renseignés, fiabilité, note de santé, score de la charte, lignes classées ; « — » si l'information manque.
- **Articles par corps d'état** (anneaux) : part du montant ; sans aucun prix, part du nombre d'articles (la légende l'indique).
- **Courbe en S des dépenses** : cumul du planning mois par mois, repère « aujourd'hui ». Sans planning chiffré : message, aucune courbe inventée.
- **Titres de section** : tuile d'icône à la couleur de la section, sous-titre, étiquette (« clic = … ») et ligne lumineuse.
- Calcul dans `DashboardVisuals` (Core), testé (`DashboardVisualsTests`). Non testé dans Revit : seule la compilation est vérifiée.

## 4 sexagies-quater. « Ce qui a changé » et devis illustré (0.122.0)

Étape 3 de la nouvelle présentation.

- **Ce qui a changé** (tableau de bord) : chaque analyse de la maquette Revit est mémorisée dans `<projet>_DanCI_analyses.json`, à côté du fichier projet (jamais dans la maquette ; 20 analyses différentes au plus). Le panneau compare l'analyse courante à la **précédente analyse différente du même périmètre** (modèle entier, vue, sélection… ne sont jamais mélangés) : écart TTC, lignes modifiées / ajoutées / supprimées, quantité avant → après, cause (quantité, prix, les deux). Une analyse identique n'est pas rememorisée : relancer l'analyse ne fait pas disparaître les changements. Clic sur une ligne : BOQ sur l'article. Comparaison réalisée par le moteur des révisions existant (`RevisionComparer`). Analyses IFC : non comparées (message).
- **Devis illustré** (bouton « Devis illustré » et panneau du tableau de bord) : PDF court pour le client — page de garde (logo de l'entreprise et du client, projet, date, total TTC, vue 3D ou dessin du bâtiment), « le projet en un coup d'œil » (bâtiment étage par étage avec le montant de chaque niveau, tableau par niveau, barres par corps d'état), puis le détail lot par lot (quantité, P.U., montant), les totaux et les cases de signature. Un article sans prix est « à chiffrer », jamais estimé ; le total est alors marqué provisoire. Écrit dans le dossier des exports et ouvert aussitôt.
- Tests : `AnalysisHistoryTests`, `IllustratedQuoteTests`. Exemple livré : `Exemple_Devis_illustre_DanCI_0.122.0.pdf`. Non testé dans Revit : seule la compilation est vérifiée (le PDF exemple, lui, a été généré et relu).

## 4 sexagies-quinquies. Correctif : Revit ne doit plus se fermer après l'analyse (0.122.1)

Signalement : sous Revit 2027.2, dès que l'analyse se termine sur le tableau de bord, Revit se ferme
(« Rapport d'erreur Revit »). Cause la plus probable : le clignotement des alertes ⚠ de la bande DanCI LIVE
animait une couleur figée, ce que WPF refuse ; l'erreur, non interceptée, fermait Revit.
**Ce correctif n'a pas été testé dans Revit** (WPF ne s'affiche pas dans l'environnement de construction).

- Bande LIVE : le clignotement des alertes passe par une surcouche dont seule l'opacité varie
  (plus d'animation de couleur).
- Garde-fou de la fenêtre : tant que la fenêtre DanCI est ouverte, une erreur d'affichage (animation,
  dessin, liaison) est écrite dans le journal `%AppData%\DanCI\BOQ\logs\boq-AAAA-MM-JJ.log` et absorbée :
  Revit reste ouvert, la barre d'état le signale.
- Visuels du tableau de bord : chaque visuel est dessiné à part ; s'il échoue (ou si une coordonnée est
  invalide), un message remplace le visuel, rien de partiel n'est envoyé à l'affichage.
- Calcul des visuels et historique « Ce qui a changé » : toute erreur est journalisée, l'analyse reste affichée.
- Titres de section : mise à jour et reflet protégés.

**0.122.2 (seconde vérification)** :
- Boîte noire : si .NET doit malgré tout fermer Revit, la cause est d'abord écrite dans le journal DanCI
  (« ERREUR FATALE signalée par .NET »). Rien n'est modifié, on ne fait que noter.
- Repères dans le journal à chaque étape de fin d'analyse (affichage, historique, fin) : la dernière étape
  atteinte avant un incident est visible.
- Survol et clic sur le bâtiment, info-bulle du radar : protégés.
- « Ce qui a changé » : clic sur une ligne sans cause renseignée ne provoque plus d'erreur.
- La cause exacte du plantage n'est pas confirmée tant que le journal de l'utilisateur n'a pas été lu.

## 4 sexagies-sexies. Tableau de bord fidèle à la maquette validée (0.123.0)

Retour de l'utilisateur (0.122.2 : l'analyse passe, Revit reste ouvert) : il manquait des éléments de la maquette validée.
**Non testé dans Revit** (WPF ne s'affiche pas dans l'environnement de construction).

- **Le bâtiment, niveau par niveau** : étages épais avec fenêtres ; à droite, 4 cartes chiffres (béton, armatures,
  coffrage — seulement s'ils sont dans le devis, avec leur origine « modèle » / « estimé » — et éléments lus) avec
  une barre par niveau, puis la **fiche du niveau survolé** (5 principaux ouvrages, quantité nette, origine).
- **Simulation 4D** dans le tableau de bord : curseur semaine par semaine et lecture ▶ ; avancement prévu de chaque
  niveau d'après le planning (tâches du niveau pondérées par leur montant). Niveau fantôme = pas commencé,
  contour orange = en chantier.
- **Graphiques en direct** (2 × 2) : corps d'état, **avancement du chantier** (prévu par semaine, « Aujourd'hui »,
  « Réel » seulement si saisi dans le suivi), santé avec la note au centre, **béton par niveau en barres verticales**.
- **Extrait du BOQ** : 6 premières lignes avec l'origine (bord coloré) et « Ouvrir le BOQ ».
- En-tête : note de santé en anneau, bouton **Mode présentation** (plein écran sans le menu).

**0.123.1 (vérification demandée : la cause du plantage ne doit pas revenir)** : les garde-fous de la 0.122.x sont
tous présents (fenêtre, dessin isolé de chaque graphique — y compris les nouveaux —, boîte noire, repères du journal,
clignotement sans animation de couleur). Ajouts : survol du graphique béton protégé, graduations limitées (aucune
boucle sans fin possible), calcul de la simulation 4D regroupé par niveau (rapide sur les grands projets). Toutes
les liaisons en écriture visent des propriétés modifiables ; aucune liaison « Run » en écriture.

## 4 sexagies-septies. Le vrai bâtiment dans le tableau de bord (0.124.0)

Le bloc « Votre bâtiment, niveau par niveau » montre désormais **la maquette Revit elle-même en 3D** (mêmes formes que
la maquette 3D exportée), colorée par niveau, au lieu d'un dessin schématique :

- glisser = tourner, molette = zoom, rotation lente automatique (seulement avec carte graphique et animations Windows) ;
- survol d'un niveau : il s'allume et la fiche du niveau suit ; clic : ouverture du niveau dans l'onglet Niveaux ;
- simulation 4D : niveau pas commencé = caché, en chantier = orange, terminé = sa couleur ;
- éléments sans niveau du devis : gris ; pièces non montrées (on montre la construction).

Limites, honnêtement : la lecture des formes ajoute quelques secondes à l'analyse (plafond 20 s, au-delà boîtes
simplifiées ; 400 000 triangles affichés au maximum, niveaux bas d'abord). Pour un IFC ou si la lecture échoue, le
dessin des niveaux est affiché comme avant ; la raison est écrite dans le journal. Tout incident du bâtiment 3D est
journalisé et n'arrête jamais Revit. **Non testé dans Revit à ce jour.**

**0.125.0 (aspect visuel du bâtiment 3D)** : fond « plan bleu », sol quadrillé (pas de 1, 2, 5, 10… m) avec ombre douce
et emprise du bâtiment en contour cyan lumineux, éclairage plus soigné (lumière chaude, contre-jour bleu) et léger reflet
des matériaux, légende des niveaux cliquable en haut à gauche, étiquette au survol (niveau + nombre d'éléments), boutons
de vue « 3D », « Face », « Dessus », « ⟲ Recentrer », entrée animée (seulement avec carte graphique et animations
Windows). Rien n'est ajouté à la maquette : seules la présentation et la lumière changent. **Non testé dans Revit.**

**0.126.0 (écran d'ouverture animé revenu)** : l'emblème DanCI qui se construit, les lettres qui montent et la barre de
chargement démarraient au « chargement » de la fenêtre ; depuis que le tableau de bord est plus riche, le premier dessin
prenait ce temps-là et l'animation se jouait sans être vue. Désormais l'écran est visible dès la première image et
l'animation démarre **après** le premier dessin. Il est montré **à chaque ouverture de la fenêtre** (avant : une fois par
session Revit) et même si Windows réduit les animations (il dure ~2,6 s ; un clic le passe). Filet de sécurité : il
s'efface au plus tard après 8 s. Le journal note « Écran d'ouverture DanCI : animation lancée ». **Non testé dans Revit.**

**0.127.0 (style clair : titres lisibles)** : le grand titre de la page était peint en blanc fixe, donc invisible sur
l'interface blanche. Il prend maintenant la couleur du style choisi (bleu nuit sur fond clair, blanc sur fond sombre),
reflet compris, et change en direct avec Paramètres > Interface. Même correction pour le titre de l'onglet
sélectionné (la couleur de l'onglet reste sur le liseré et la pastille) et pour le texte des pastilles de filtre
cochées. Le tableau de bord reste volontairement sombre dans les deux styles. **Non testé dans Revit.**

**0.128.0 (graphiques vivants, comme le prototype)** : les « Graphiques en direct » ne sont plus figés après leur
apparition. Anneaux des corps d'état dessinés l'un après l'autre avec lueur, comète qui fait le tour de chaque piste,
total qui compte ; courbe d'avancement avec lueur, point lumineux qui la parcourt et repère « aujourd'hui » qui pulse ;
radar de santé avec balayage tournant et sommets qui pulsent ; barres béton qui montent l'une après l'autre avec halo
et reflet qui monte dans chaque barre ; note de santé qui compte et étincelle qui tourne. Fond quadrillé discret.
Une seule horloge (25 images/s) redessine seulement les visuels affichés (rien quand la fenêtre est réduite) ; toute
erreur l'arrête sans toucher Revit. Les animations DanCI ne sont plus coupées par le réglage « réduire les animations »
de Windows (seulement par le mode contraste élevé). Les valeurs affichées restent celles de l'analyse. **Non testé dans Revit.**

**0.129.0 (tableau de bord sans vides)** : tuiles du haut étirées sur toute la largeur en rangées équilibrées (9 tuiles
= 5 + 4, plus de trou à droite), jauges à la largeur de la tuile ; le bâtiment 3D remplit toute la hauteur de sa
rangée et la fiche du niveau, à droite, descend jusqu'en bas (plus de vide sous l'une ou l'autre) ; « Anneau des lots »
retiré (il répétait le graphique des corps d'état et la répartition par lot) : « Origine des montants » et « Prix à
saisir » se partagent la rangée ; barres de la répartition par lot à la largeur de la carte. Aucune donnée retirée
du devis. **Non testé dans Revit.**

**0.130.0 — Simulation 4D fluide (mode calme).** Depuis la 0.124.0, le tableau de bord anime en permanence ses graphiques et son bâtiment 3D ; ces animations tournent dans le même fil que Revit et ralentissaient la lecture du Studio 4D. Désormais, pendant la lecture (ou l'enregistrement) du Studio 4D, la fenêtre DanCI se met en pause : plus aucune animation ni aucun dessin, un simple message « Simulation 4D en cours » (bouton « Afficher quand même »). Tout revient seul à l'arrêt de la lecture. Les effets vivants des graphiques passent aussi en priorité « arrière-plan » : Revit passe toujours avant eux. Aucun calcul, aucune quantité ni aucun prix ne change.

**0.131.0 — Le tableau de bord suit le style blanc.** Jusqu'ici le tableau de bord était volontairement forcé en sombre (fond bleu nuit), même quand on choisissait le style classique (blanc) dans Paramètres > Interface. Il suit maintenant le style choisi : fond clair, bandeau d'information clair, textes foncés, fond de la vue 3D du bâtiment clair et graphiques redessinés avec des textes foncés. Le changement s'applique en direct, sans fermer la fenêtre. En style futuriste, rien ne change. Le Studio 4D et la fenêtre d'activation restent sombres. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.132.0 — Avenants (étape 1).** Nouvel onglet « Avenants » (menu Chantier). On fige l'analyse du marché signé (« Figer comme marché signé » : métré, prix unitaires et éléments enregistrés dans « <projet>_DanCI_marche.json », à côté du fichier projet ; la maquette n'est jamais modifiée). Ensuite, chaque analyse est comparée à ce marché : articles changés (quantité du marché, quantité actuelle, écart), écart chiffré aux PU DU MARCHÉ, travaux en plus et en moins, résumé par lot et par niveau, et liste des éléments ajoutés, supprimés ou modifiés. Un article nouveau ou sans prix au marché n'est jamais chiffré : « PRIX À SAISIR ». Double-clic sur un article : ses éléments sont sélectionnés dans Revit. Rien n'a été changé dans les autres onglets ni dans les exports. Étape suivante (0.133.0) : avenants numérotés et validés, PDF/Excel, lien avec les situations et le tableau de bord. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.133.0 — Avenants (étape 2).** Dans l'onglet « Avenants » : saisie des prix nouveaux convenus pour les articles sans PU au marché ; création d'avenants numérotés (n° 1, n° 2…) qui reprennent seulement les écarts pas encore passés en avenant ; validation (nom, date ; impossible tant qu'un prix manque) ou refus (motif ; un avenant refusé ne couvre rien) ; suppression du dernier avenant encore proposé ; PDF à signer et Excel de l'avenant (« <projet>_Avenant_nXX »). Registre « <projet>_DanCI_avenants.json » à côté du fichier projet. Marché actualisé = marché initial + avenants validés, rappelé dans l'onglet Situations et dans la bande du tableau de bord. Aucun calcul existant (BOQ, situations, exports du devis) n'est modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.134.0 — Trésorerie prévisionnelle.** Nouvel onglet « Trésorerie » (menu Chantier). Mois par mois et en HT : travaux prévus (répartition du planning, ramenée au total HT du devis et augmentée des avenants validés), situation nette émise en fin de mois avec les clauses de l'onglet Situations (retenue de garantie, avance et son remboursement), encaissements (après le délai client), dépenses (coût de revient en % des travaux, après le délai fournisseurs), solde et trésorerie cumulée, besoin de trésorerie au pire moment. Les délais, le coût de revient, la trésorerie de départ et la restitution de la retenue sont des hypothèses SAISIES par l'utilisateur (« <projet>_DanCI_tresorerie.json ») : vides, rien n'est supposé (dépenses non calculées). Les situations déjà enregistrées sont rappelées pour comparaison. Export « <projet>_Tresorerie.xlsx » avec formules. Aucun calcul existant n'est modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.135.0 — Approvisionnements.** Nouvel onglet « Approvisionnements » (menu Chantier). Pour chaque article du devis et chaque tâche du planning : quantité du métré (plus les pertes SAISIES par article), date de début des travaux de l'article, livraison voulue (moins une marge de sécurité réglable) et date de commande au plus tard (moins le délai de livraison SAISI par article). Statuts : délai à saisir, à commander, à commander cette semaine, en retard de commande, commandé, livraison en retard, livré ; pointage « Commandé » / « Livré » à une date. Résumé par article. Carnet « <projet>_DanCI_approvisionnements.json » à côté du fichier projet. Export « <projet>_Approvisionnements.xlsx ». Sans délai saisi, aucune date de commande n'est calculée. Le planning garde ses calculs : il expose seulement en plus la liste des articles de chaque tâche. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.136.0 — Journal de chantier.** Nouvel onglet « Journal de chantier » (menu Chantier). Une page par jour, saisie par l'utilisateur : météo, température, heures perdues et cause, équipes présentes (entreprise, métier, nombre ; reprise possible de la veille), travaux réalisés, matériel, livraisons, événements, visites, instructions, rédacteur. Visa de la page (elle n'est alors plus modifiable ni supprimable). Rappel, sans rien recopier, des tâches prévues au planning ce jour-là et des livraisons pointées dans « Approvisionnements ». Récapitulatif : heures et journées perdues, jours avec arrêt, effectif moyen et maximum, jours ouvrés sans page. Fichier « <projet>_DanCI_journal.json ». Export PDF (récapitulatif + une page par jour avec signatures) et Excel. Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.137.0 — Réserves.** Nouvel onglet « Réserves » (menu Chantier). Réserves numérotées (R001…) saisies par l'utilisateur : origine (visite, OPR, réception, GPA), niveau, localisation, lot, entreprise responsable, description, gravité (mineure, majeure, bloquante), date limite. Photos copiées dans « <projet>_DanCI_reserves_photos » (aperçu dans l'onglet), éléments Revit liés depuis la sélection (lecture seule) et retrouvés par « Voir dans Revit ». Cycle : à lever → levée par l'entreprise → acceptée (nom, date) ou refusée (motif, historique). Filtres par statut et entreprise ; compteurs (en retard, bloquantes non levées, par entreprise). Export PDF (fiches avec photos, visas) et Excel, pour toutes les entreprises ou une seule. Fichier « <projet>_DanCI_reserves.json ». Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.138.0 — Sous-traitants.** Nouvel onglet « Sous-traitants » (menu Chantier). Un contrat par sous-traitant (ST01…) : entreprise, métier, contact, lots du devis confiés, objet, montant HT, avenants, retenue de garantie %, avance, délai de paiement, dates (signature, début, fin), assurance valable jusqu'au, agrément du maître d'ouvrage, statut. Décomptes mensuels à partir du montant HT cumulé exécuté saisi : retenue cumulée, remboursement de l'avance au prorata, net à payer ; refus si montant absent, date antérieure, cumul en baisse ou au-delà du contrat. Paiements pointés (date, montant). Alertes : assurance absente/expirée/expirant sous 30 jours, contrat en cours sans agrément, décompte échu non payé. Rappel en lecture seule du planning et de l'avancement des lots confiés et des réserves non closes de l'entreprise. Export PDF et Excel (Contrats, Décomptes). Fichier « <projet>_DanCI_soustraitants.json ». Aucun montant déduit du devis ; aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.139.0 — Risques et réunions.** Nouvel onglet « Risques et réunions » (menu Chantier), en trois parties. Réunions (R01…) : date, type, lieu, participants (repris de la réunion précédente, présents/absents), points abordés, prochaine réunion, actions décidées ; compte rendu PDF qui reprend aussi les actions encore à faire des réunions précédentes et les risques élevés/critiques ; diffusion qui fige le compte rendu. Actions (A001…) : responsable, entreprise, échéance, note, faite/annulée/rouverte, retards, filtres. Registre des risques (K01…) : catégorie, lot, probabilité et gravité de 1 à 4 (note 1-16 : faible, moyen, élevé, critique), mesures, responsable, échéance, coût et retard possibles saisis (sinon « non estimé »), statut ; actions liées. Export du registre en PDF (matrice probabilité × gravité) et Excel (Risques, Actions, Réunions). Fichier « <projet>_DanCI_risques_reunions.json ». Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.140.0 — Bâtiment 3D du tableau de bord fidèle à la maquette.** Le bâtiment du tableau de bord montre ce qui est visible dans la vue 3D par défaut « {3D} » (sinon une autre vue 3D sans zone de coupe) : éléments masqués, catégories cachées, filtres, phase et variantes de la vue respectés ; visibilité et niveau de détail de la vue appliqués aux familles. Ajout des éléments de construction visibles hors métré (escaliers, garde-corps, murs-rideaux, menuiseries…), rangés par niveau ; formes maillées (imports, DirectShape) lues ; plus de bloc inventé pour une forme illisible (boîte seulement pour un mur, une dalle, un poteau, une poutre ou une fondation du métré si le temps est épuisé) ; familles détaillées relues en détail « gros » au lieu d'une boîte ; objets égarés très loin du bâtiment écartés (ils rapetissaient le bâtiment). Terrain, végétation, pièces, masses et groupes non montrés. Infobulle « ⓘ » : ce qui a été montré ou non. Sans vue 3D utilisable : éléments du métré seulement. La maquette 3D HTML, le métré et les exports ne changent pas. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.141.0 — Rapport de chantier.** Nouvel onglet « Rapport de chantier » (menu Chantier) : choix d'une période (dates, « 7 derniers jours », « Ce mois »), auteur et commentaire facultatifs, aperçu, puis un PDF « <projet>_Rapport_chantier_AAAA-MM-JJ.pdf ». Le rapport relit, sans rien modifier, le planning affiché (avancement prévu et réel saisi, tâches en retard, tâches de la période et des 2 semaines suivantes), le journal (pages, heures perdues, effectif, faits marquants), les approvisionnements (retards de commande et de livraison), les réserves, les sous-traitants (décomptes, paiements, alertes) et les réunions, actions et risques. Points d'attention regroupés en tête. Une partie sans données le dit ; un fichier illisible est signalé et jamais réécrit. Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.142.0 — Studio 4D plus rapide, chantier et météo du site dans le tableau de bord.** Studio 4D : l'environnement de chantier était entièrement recalculé et renvoyé à la carte graphique à chaque image dès que la grue pivotait, de plus en plus lourd à mesure que les échafaudages montaient (la lecture ralentissait au fil du chantier). Il est désormais en deux calques : partie fixe (terrain, fouilles, palissade, bungalows, mât, échafaudages par levées de 2 m) redessinée seulement quand elle change, partie animée légère (flèche de la grue, pelle, camion) à chaque image. Tableau de bord : pendant la simulation, le bâtiment est posé sur un chantier (terrain, palissade, bungalows, grue qui tourne, échafaudages qui montent). Météo du site : celle notée dans le journal de chantier pour la semaine simulée (temps le plus fréquent, détail des jours et heures perdues), dessinée dans la vue (ciel, pluie, orage, poussière, soleil) ; semaine sans météo notée = « Météo non saisie », semaine future = « Semaine à venir », aucun effet inventé. Bouton « Météo en direct » : temps actuel via Open-Meteo (gratuit, internet) pour l'emplacement Revit du projet (Gérer > Emplacement), seules ces coordonnées sont envoyées, sur demande uniquement. Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.143.0 — Plans et documents.** Nouvel onglet « Plans et documents » (menu Chantier) : registre des plans, notes de calcul, fiches techniques et autres documents envoyés pour visa. Chaque document a un code, un titre, un type, un lot, un niveau, un auteur et un viseur ; ses indices successifs (A, B, C…) gardent la date d'envoi, l'objet, le visa (VSO, VAO, refusé, pour information), qui a visé, quand et les observations. Délai de visa saisi par vous : les visas en attente au-delà sont signalés « EN RETARD » (délai vide = aucun retard calculé). Filtres, tuiles de résumé, export « <projet>_Registre_documents.pdf » + Excel (Documents, Indices). Fichier « <projet>_DanCI_documents.json » à côté du projet ; un fichier illisible est signalé et jamais réécrit. Le rapport de chantier gagne une partie « Plans et documents ». Aucun calcul existant modifié. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.144.0 — Finition visuelle.** Retouches d'apparence seulement, sans changer aucun calcul ni export. Les chiffres en haut des onglets (environ cinquante tuiles) deviennent de petites cartes arrondies, avec un liseré de couleur et une ombre douce. Les cases à cocher et les boutons radio sont redessinés : case arrondie avec une coche sur fond cyan, et anneau avec un point lumineux. Les champs de saisie ont des coins plus doux et un léger halo pendant la saisie. Les listes déroulantes s'ouvrent dans un cadre arrondi avec une ombre. Les infobulles deviennent des cartes arrondies, et leur texte long passe à la ligne. Une ligne choisie dans un tableau est surlignée en entier. Les boutons s'enfoncent un peu au clic. Une page qui s'ouvre apparaît en fondu en glissant légèrement (0,28 s), sauf si les animations sont coupées. Le style classique (clair) garde ses contrôles Windows, seules les tuiles y prennent la forme de cartes claires. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.145.0 — Vue 3D du tableau de bord et page Paramètres embellies.** Seule l'apparence change : aucun calcul ni export n'est modifié. Vue 3D du tableau de bord : le bâtiment est posé sur un socle lumineux (halo au sol, anneau cyan gradué comme une platine, second anneau fin), dont la taille vient seulement de l'emprise du bâtiment. Les bords de la vue sont légèrement assombris. Les boutons 3D, Face, Dessus et Recentrer sont réunis dans une barre en pilule où la vue active est allumée, et la caméra y glisse en 0,6 s au lieu de sauter. Un nouveau bouton ⏸ / ▶ arrête ou relance la rotation automatique. L'étiquette de survol devient une carte avec un liseré à la couleur du niveau, et la légende des niveaux est vitrée. Page « Paramètres du projet » : les rubriques sont rangées dans une colonne de cartes (pastille orange, rubrique ouverte pleine avec un liseré et une flèche), le contenu est dans une carte arrondie, et la barre « Enregistrer » aussi. Le bouton « Paramètres du projet » du menu devient une carte teintée orange. Non vérifié dans Revit ici : à contrôler à l'écran.

**0.146.0 — Studio 4D plus rapide sur les modèles lourds.** La rotation du bâtiment obligeait Revit, à CHAQUE image, à modifier la vue (transaction) puis à la recadrer : deux dessins complets par image. Désormais, si Revit met plus de 0,28 s par image pendant la lecture, la rotation est coupée automatiquement (la vue reste en 3/4) et la plupart des images redeviennent « légères » (seuls les éléments en construction sont redessinés). Un message le dit ; recocher « Rotation du bâtiment » la remet, et elle n'est alors plus coupée. La pause laissée à Revit entre deux images est aussi plafonnée à 70 ms (avant : un quart du temps d'une image, souvent plus de 100 ms). Aucun calcul du planning ni aucune donnée modifiés. Non vérifié dans Revit ici : à contrôler sur votre modèle.

Onglets BOQ et BOQ descriptif plus clairs (0.147.0, visuel seulement : aucun calcul, aucun prix ni aucun export modifié). En haut de l'onglet BOQ, des tuiles donnent le total des travaux, le HT, le TTC, le nombre d'articles, de lots et de lignes sans prix. Le choix « Par niveau / Par lot » devient un sélecteur en pilule dans une barre propre ; chaque en-tête de niveau ou de lot indique son nombre de lignes ; le détail du métré de l'article choisi est dans une carte titrée, avec une poignée pour agrandir l'une ou l'autre zone. Dans le BOQ descriptif, des tuiles (articles décrits, articles sans description dans Revit, total), le même sélecteur « Niveau par niveau / Par lot », et chaque article présenté en carte : code en pastille, désignation, description, composition et métré, chiffres (quantité, PU, montant) dans un encadré à droite. Non vérifié dans Revit.

Planning et Suivi de chantier plus clairs (0.148.0, visuel seulement : aucun calcul de planning, de durée ou d'avancement modifié). Planning : le choix « Par niveau / Par phase » devient un sélecteur en pilule ; « Sous-tâches », « Liens » et « Critique seulement » deviennent des pastilles qu'on allume ou éteint ; le Gantt est posé dans une carte arrondie avec une légende des barres (couleur du lot, bord rouge = critique, partie assombrie = % réel, trait gris = référence, trait vert = date choisie, losange = réception). Suivi de chantier : titre souligné, filtres dans une carte, tableau « Avancement par tâche » dans une carte titrée, boutons 0 / 25 / 50 / 75 / 100 en petites pilules. Non vérifié dans Revit.

Situations de travaux et tableau de bord plus beaux (0.149.0, visuel seulement : aucun montant, aucune retenue ni aucun calcul de situation modifié). Situations : titre souligné et numéro de la situation en pastille ; clauses du marché (retenue, avance, révision, pénalités) rangées dans une carte, chaque réglage dans sa pastille ; décompte avec les lignes importantes surlignées ; chaque situation enregistrée en petite carte (numéro rond, date, cumul HT, payé TTC) ; tableau des articles dans une carte titrée. Tableau de bord : chaque tuile a un voile de sa couleur, une pastille devant son titre et monte légèrement au survol ; les panneaux s'allument doucement au survol (dans tous les onglets). Non vérifié dans Revit.

Avenants et Trésorerie plus beaux (0.150.0, visuel seulement : aucun écart, aucun montant ni aucun calcul de trésorerie modifié). Avenants : toutes les tuiles ont le même aspect ; les quatre zones (articles changés, par lot et par niveau, éléments, avenants numérotés) sont dans des cartes titrées ; le statut de chaque avenant et le changement de chaque élément sont des pastilles colorées ; boutons « ✓ Valider » (vert) et « ✕ Refuser ». Trésorerie : les hypothèses sont rangées dans une carte, chaque réglage dans sa pastille ; le tableau mois par mois est dans une carte titrée avec la légende des barres (vert = encaissements, orange = dépenses) ; montants alignés à droite. Non vérifié dans Revit.

Tableau de bord : cartouche des chiffres clés (0.151.0, visuel seulement : aucun chiffre modifié). Les sept cartes lumineuses du haut sont remplacées par un seul cadre partagé en cases par des filets fins, comme le cartouche d'un plan. Chiffres en Bahnschrift (police de type DIN des plans et de la signalétique, fournie avec Windows 10 et 11 ; repli Segoe UI) : le nombre en grand, l'unité en petit ; libellés en minuscules ; une petite pastille carrée donne l'état ; les jauges sont graduées comme un mètre de chantier. Un clic sur une case ouvre toujours le détail. Non vérifié dans Revit.

Style « cartouche » partout et planning remis en ordre (0.152.0, visuel seulement : aucun chiffre ni calcul modifié). Les 64 tuiles de chiffres des onglets (BOQ, BOQ descriptif, Suivi, Situations, Avenants, Trésorerie, Approvisionnements, Journal, Réserves, Sous-traitants, Risques, Documents) sont réunies dans des cartouches comme sur un plan : cases séparées par des filets fins, libellés en minuscules, pastille d'état carrée, chiffres en Bahnschrift. Tableau de bord : titres de section sobres (pictogramme au trait, titre en minuscules, filet fin, plus de reflet animé), chiffres des cartes en police technique. Planning : le grand titre en double est retiré ; les dates et chiffres sont dans un cartouche ; les commandes sont rangées dans une seule barre en deux lignes (ce qu'on regarde : présentation, options, filtres ; ce qu'on fait : échelle, date, Studio 4D, export, référence) ; le bandeau des retards est vert quand tout va bien et orange en cas de retard. Non vérifié dans Revit.

Studio 4D plus rapide, Approvisionnements et Journal de chantier mis en forme (0.153.0 ; aucun calcul ni export modifié). Studio 4D : nouveaux réglages de départ, choisis pour la vitesse : cadence « au rythme de Revit » (plus d'attente fixe de 250 ms entre deux images), 3 jours par image, montée rapide (60 cm par image), et rotation du bâtiment coupée au départ (une image qui tourne oblige Revit à modifier la vue puis à la recadrer, soit deux dessins complets). La case « Rotation du bâtiment » la remet à tout moment ; sur un modèle lourd, elle se coupe d'elle-même dès 180 ms par image (avant : 280 ms). Nouveau bouton « ⚡ Lecture express » : en un clic, au rythme de Revit, 1 semaine par image, montée rapide, sans rotation. Le planning lui-même ne change pas, seulement l'affichage. Approvisionnements : deux cartes (articles du devis à renseigner, commandes à suivre) séparées par une poignée glissante ; réglages en pastilles ; statut des commandes avec pastille carrée de couleur. Journal de chantier : carte des pages à gauche, page du jour à droite comme une feuille de cahier (titre du jour en grand, libellés discrets) ; rappels du planning et des livraisons dans de petits encadrés ; visa avec pastille de couleur. Non vérifié dans Revit.

Réserves et Sous-traitants mis en forme (0.154.0, visuel seulement : aucun calcul ni export modifié). Réserves : la liste à gauche et la fiche de la réserve à droite sont chacune dans une carte ; filtres rangés dans une barre ; statut et gravité avec pastille carrée de couleur ; fiche avec titre en grand, libellés discrets, sections (suite de la réserve, éléments Revit, photos) annoncées par un trait de couleur ; date, note et nom en pastilles ; « Accepter la levée » mis en avant ; aperçu de la photo dans un cadre fin. Sous-traitants : alertes regroupées dans un encadré ambre ; carte des contrats et carte des décomptes du sous-traitant choisi ; saisies (date, cumul exécuté, paiement) en pastilles ; statut et paiement avec pastille de couleur ; fiche du contrat avec titre en grand et libellés discrets. Non vérifié dans Revit.

Écran d'ouverture plus futuriste (0.155.0, visuel seulement). Même durée (environ 3 s) et un clic le passe toujours. Nouveaux effets : grille de plan lumineuse qui défile en fond, balayage de scanner du haut vers le bas, particules lumineuses qui montent, anneau gradué et arcs de visée qui tournent en sens contraire autour de l'emblème, lettres « DanCI » qui se décodent avant de se fixer, tête lumineuse au bout de la barre de chargement, onde de choc à la fin du chargement, repères d'angle comme un viseur, numéro de version en bas. Tous les effets s'arrêtent dès que l'écran se ferme. Non vérifié dans Revit.

Nouvel aspect des onglets Risques et réunions et Rapport de chantier (0.156.0, visuel seulement, aucun calcul ni export changé). Risques et réunions : choix de la partie (réunions, actions, risques) dans un sélecteur en pilule ; listes et fiches dans des cartes avec un titre ; date, « Diffusé par » et « Prochaine réunion » en pastilles ; « Reprendre les participants » en puce à cocher ; un petit carré de couleur devant l'état d'une réunion, le statut d'une action et la note d'un risque ; étiquettes de champs plus discrètes. Rapport de chantier : période, boutons et rédacteur dans une carte ; points d'attention dans un encadré rouge doux ; chaque partie du rapport dans une carte, ses chiffres en tuiles (rouges quand c'est une alerte). Non vérifié dans Revit.

Nouvel aspect de l'onglet BOQ et retouches du tableau de bord (0.157.0, visuel seulement, aucun calcul ni export changé). BOQ : le bordereau et le détail du métré sont dans des cartes avec un titre ; la barre « Présentation » est une carte, son libellé en minuscules ; le filtre de lot actif s'affiche dans un encadré cyan doux, avec « Fouilles en 3D » en puce à cocher ; un petit carré de couleur devant chaque statut (le tri par statut fonctionne toujours). Tableau de bord : même police (Bahnschrift) pour l'écart de « Ce qui a changé », le titre « Simulation 4D » et les en-têtes de l'extrait du BOQ ; tout le reste est inchangé. Non vérifié dans Revit.

Planning et Suivi de chantier harmonisés (0.158.0, visuel seulement, aucun calcul ni export changé). Planning : légende et en-têtes de colonnes du Gantt en minuscules (Bahnschrift) ; « Jalons » avec une barre violette ; la trésorerie des travaux dans une carte avec un titre ; date de réception et mois en Bahnschrift ; encadré des retards arrondi. Suivi de chantier : titre et grand pourcentage en Bahnschrift ; « Date d'état » dans une pastille, suivie d'un séparateur ; « Afficher » et « Avancement par tâche » en minuscules ; le tableau des tâches dans une carte. Non vérifié dans Revit.

Situations de travaux et Paramètres du projet harmonisés (0.159.0, visuel seulement, aucun calcul, export ni réglage changé). Situations : titre en Bahnschrift ; « Clauses du marché », « Décompte de la situation », « Situations enregistrées » et « Articles du marché » en minuscules avec une barre de couleur ; tableau des articles dans une carte ; montants importants et numéros de situation en Bahnschrift. Paramètres du projet : chaque bloc de réglages (terrassements, majorations, devise, page de garde…) est une carte qui suit le thème choisi, titre en Bahnschrift précédé d'une barre orange ; titres des pages (Modèles de devis, Réglages du métré, Échéancier, Style de l'interface, Couleur de fond, Licence) en grand et fin ; étiquettes plus discrètes. Non vérifié dans Revit.

Nouvel aspect des onglets Plans et documents et Audit (0.160.0, visuel seulement, aucun calcul ni export changé). Plans et documents : le registre à gauche et la fiche du document à droite, chacun dans une carte ; délai de visa, dates et objet en pastilles ; petit carré de couleur devant le visa ; sous-parties (visa de l'indice en cours, nouvel indice, historique) séparées par un filet avec un titre ; étiquettes plus discrètes. Audit : « Contrôle de la maquette » et « Erreurs et avertissements » dans des cartes titrées ; note en Bahnschrift ; petit carré de couleur devant la gravité (le tri par gravité fonctionne toujours). Non vérifié dans Revit.

**0.161.0 — Bordereau des prix et Sous-détail des prix.** Changement d'aspect seulement, aucun calcul ni export modifié. Bordereau des prix : le résumé et les commandes sont dans une carte, « Niveau par niveau » et « Seulement les lignes à chiffrer » deviennent des puces à cocher, le tableau est dans une carte « Prix unitaires » et les titres de groupe ont une marque de couleur. Sous-détail des prix : les hypothèses et les prix d'achat sont dans une carte à gauche, le coefficient de vente K est mis en valeur dans un cadre, et le tableau est dans une carte « Sous-détail par article ».

**0.162.0 — Forfaits et Validation.** Changement d'aspect seulement, aucun calcul ni export modifié. Forfaits : les boutons sont dans une barre en carte (« Enregistrer et recalculer » en bouton principal) et le tableau est dans une carte « Lignes forfaitaires ». Validation : le titre du circuit de validation suit le nouveau style, l'empreinte du métré est mise en valeur dans un cadre, et les trois étapes (métré manuel, reproductibilité entre versions de Revit, historique des révisions) sont chacune dans une carte.

**0.163.0 — Exclus et Matériaux.** Changement d'aspect seulement, aucun calcul ni export modifié. Exclus : le tableau est dans une carte « Quantités écartées du métré ». Matériaux : dans les sous-onglets Inventaire et Couches, l'en-tête est dans une carte (titre sans majuscules, total mis en valeur) et chacun des deux tableaux est dans sa propre carte, séparées par une poignée à glisser ; dans Éléments génériques, le résumé est dans un cadre ambre et le tableau dans une carte.

**0.164.0 — Niveaux, BOQ descriptif et Temps unitaires.** Changement d'aspect seulement, aucun calcul ni export modifié. Niveaux : la liste des niveaux, le résumé du niveau choisi et ses articles sont dans des cartes ; les options « Sélectionner dans Revit à chaque clic » et « Isoler l'élément » deviennent des puces à cocher. BOQ descriptif : la barre « Présentation » suit le nouveau style. Temps unitaires : le résumé et le tableau sont dans des cartes, les titres de groupe ont une marque de couleur. Tous les onglets ont maintenant le même style.

**0.165.0 — Ouverture sans quadrillage, interface claire plus vive.** L'écran d'ouverture garde son animation mais la grille qui défilait derrière est retirée. En style clair (classique), le fond devient gris-bleu, les cartes sont blanches avec un contour plus visible, les textes secondaires sont plus foncés et les couleurs (bleu, vert, violet, orange) un peu plus vives : les vues paraissent moins fades. Le style sombre ne change pas. Aucun calcul ni export modifié.

**0.166.0 — L'ouverture montre ce que fait DanCI.** Pendant l'écran d'ouverture (environ 4 s, un clic le passe toujours) : à gauche un bâtiment se construit niveau par niveau puis un trait de métré le parcourt ; à droite un bordereau dont les lots (Terrassement, Gros œuvre, Maçonnerie, Menuiseries, Plomberie, Finitions) se remplissent jusqu'à « Devis prêt » ; sous le titre, les étapes Maquette, Métré, Prix, Devis, Planning 4D et Suivi s'allument une à une, et le texte d'état suit. Ce sont des dessins, sans aucun chiffre. Aucun calcul ni export modifié.

**0.167.0 — Météo du chantier au tableau de bord.** Un nouveau cadre « Météo du chantier » montre le temps actuel (température, vent, humidité, pluie), les prévisions des 7 prochains jours (minimum / maximum, risque de pluie, vent) et un conseil travaux pour chaque jour (ex. « pluie : coulage du béton déconseillé », « vent fort : levage à éviter »), avec le nombre de jours favorables. Les conseils viennent de repères indicatifs affichés (pluie 60 % ou 5 mm, vent 50 km/h, chaleur 35 °C, froid 5 °C) et sont à confirmer par le conducteur de travaux. La météo vient d'Open-Meteo, seulement quand vous cliquez « Météo en direct » ; seules les coordonnées du projet sont envoyées. Sans clic, le cadre montre ce que dit le journal de chantier. Rien n'est inventé.

**0.168.0 — Onglet « Appel d'offres » (projet public ou réglementé).** Nouvel onglet dans « Prix & devis », sur le modèle des marchés publics d'Afrique francophone, pour les deux cas. **Je prépare le dossier (maître d'ouvrage)** : le bouton « Créer le dossier (DAO) » écrit un Word modifiable avec page de garde, sommaire, avis d'appel d'offres, instructions aux soumissionnaires, données particulières (DPAO), CCAP, CCTP tiré des articles du BOQ, BPU et DQE à prix **vides**, formulaires types (lettre de soumission, garantie de soumission, attestation de visite, déclaration sur l'honneur) et liste des pièces à fournir, plus un Excel BPU / DQE / Pièces avec les formules quantité × prix. **Je réponds (entreprise)** : le bouton « Créer l'offre chiffrée » écrit le bordereau des pièces, la lettre de soumission remplie (montant en chiffres et en lettres), le BPU et le DQE aux prix du BOQ (sous-totaux, majorations, TVA, TTC) et la trame du mémoire technique. L'onglet affiche le compte à rebours jusqu'à la date limite, l'état des pièces (fournie, à fournir, périmée à la date limite) et les contrôles bloquants (champ manquant, article sans prix, délai proposé trop long, date dépassée...). Les quantités et les prix viennent du BOQ : rien n'est recalculé. Le cadre juridique, les garanties, les pénalités et les critères ne sont jamais devinés : ils restent « à compléter » tant que vous ne les saisissez pas. Les textes types sont des modèles à faire relire par la personne responsable des marchés. Données gardées dans « projet_DanCI_appel_offres.json » à côté du projet ; la maquette n'est jamais modifiée. Non vérifié dans Revit.

**0.169.0 — Écran d'ouverture affiné.** L'animation d'ouverture est plus douce et plus soignée, toujours en 4 secondes environ (un clic la passe) : une aurore lumineuse cyan et violette dérive lentement au fond, les bords sont assombris pour garder le regard au centre, le centre entre avec un léger zoom, les lettres de « DanCI » arrivent écartées et se rassemblent avec un petit rebond, puis un reflet de lumière passe sur le mot (et repasse à la fin du chargement). Côté bâtiment, le tracé du plan en pointillés se dessine d'abord, puis les étages se posent avec un léger rebond. À la sortie, le centre avance vers vous et les côtés s'écartent pendant le fondu : on « entre » dans l'application. Aucun calcul ni export n'est modifié. Non vérifié dans Revit.

**0.170.0 — Encore des effets à l'ouverture.** Des rayons de lumière tournent lentement derrière l'emblème ; trois points lumineux (cyan, violet, orange) tournent en orbite autour ; le sous-titre « Métré & BOQ depuis votre maquette Revit » s'écrit lettre par lettre avec un curseur qui clignote ; à côté du bâtiment, une grue à tour se dresse, sa flèche apparaît, puis le chariot et le crochet vont et viennent pendant la construction ; à la fin du chargement, un éclat de lumière part du centre avec l'onde de choc. Même durée (environ 4 s), un clic passe toujours l'écran, toutes les animations s'arrêtent à sa fermeture. Affichage seulement. Non vérifié dans Revit.

**0.171.0 — Les principaux onglets sur le ruban Revit.** L'onglet « DanCI » du ruban garde le panneau « Métré & BOQ » (fenêtre, tableau de bord, diagramme 3D, paramètres, diagnostic, autotest, à propos) et reçoit quatre nouveaux panneaux, rangés par étape du travail : **Maquette** (Audit de la maquette ; Éléments exclus, Matériaux, Métré par niveau), **Prix & devis** (Bordereau des prix, Validation et visas, Appel d'offres ; Sous-détail des prix, Temps unitaires, Forfaits), **Planning 4D** (Planning et 4D) et **Chantier** (Suivi de chantier, Situations de travaux ; Avenants, Trésorerie, Approvisionnements ; Journal de chantier, Réserves, Sous-traitants ; Risques et réunions, Rapport de chantier, Plans et documents). Chaque bouton ouvre la fenêtre directement sur son onglet et porte la même icône et la même couleur que dans le menu de la fenêtre (pictogramme blanc sur pastille de couleur, lisible avec le ruban clair ou sombre). Lecture seule : le modèle n'est pas modifié. Si un panneau ne peut pas être créé, l'erreur est notée dans le journal et Revit démarre quand même. Non vérifié dans Revit.

**0.172.0 — BOQ descriptif sur le ruban.** Le premier panneau des onglets s'appelle maintenant « Maquette & métré » et reçoit un grand bouton « BOQ descriptif » (même icône et même couleur que dans le menu de la fenêtre), qui ouvre la fenêtre directement sur cet onglet. Lecture seule. Non vérifié dans Revit.

**0.173.0 — Tableau de bord en premier sur le ruban.** Dans le panneau « Métré & BOQ » du ruban, le grand bouton « Tableau de bord » passe en premier et prend la même icône que dans le menu de la fenêtre (quatre tuiles blanches sur pastille cyan). Les autres boutons du panneau ne changent pas. Lecture seule. Non vérifié dans Revit.

**0.174.0 — Nouvelle icône du BOQ sur le ruban.** Le grand bouton « Métré & BOQ » du ruban, juste après le tableau de bord, prend l'icône du BOQ du menu de la fenêtre (lignes blanches sur pastille verte). Le bouton fait toujours la même chose. Non vérifié dans Revit.

**0.175.0 — Nouvelle icône du Diagramme 3D sur le ruban.** Le grand bouton « Diagramme 3D » (après le tableau de bord et le BOQ) prend une icône dans le même style que les autres : trois barres en relief blanches sur pastille violette. Le bouton fait toujours la même chose (panneau du diagramme à côté de la vue). Non vérifié dans Revit.

**0.176.0 — Tout le ruban au même style.** Les quatre derniers boutons du panneau « Métré & BOQ » prennent eux aussi une icône blanche sur pastille de couleur : Paramètres projet (curseurs de réglage, orange, comme dans le menu de la fenêtre), Diagnostic métré (loupe sur des lignes, bleu), Autotest (porte-documents coché, indigo) et À propos (« i » dans un cercle, gris bleuté). Tous les boutons DanCI du ruban ont maintenant le même style. Les boutons font toujours la même chose. Non vérifié dans Revit.

**0.177.0 — Exports et Studio 4D sur le ruban.** Nouveau panneau « Exports » : Exporter Excel / PDF (en grand, comme le bouton vert de la fenêtre), Devis Word, Devis illustré et Aperçu. Le panneau « Planning 4D » gagne Studio 4D et MS Project / P6. Chaque bouton ouvre la fenêtre sur le bon onglet et lance l'action ; si le BOQ n'est pas encore calculé, l'analyse du modèle entier est faite d'abord, puis l'action suit toute seule. Si l'analyse échoue, ou si le planning est vide, un message l'explique et rien n'est exporté. Le modèle Revit n'est pas modifié (le Studio 4D crée seulement sa vue 3D dédiée, comme avant). Les exports eux-mêmes ne changent pas. Non vérifié dans Revit.

**0.178.0 — Nomenclatures Revit sur le ruban.** Le panneau « Exports » gagne un grand bouton « Nomenclatures BOQ » (tableau, violet). Il fait la même chose que le bouton de la fenêtre : il crée ou met à jour les nomenclatures « DanCI — BOQ » et « DanCI — BOQ par niveau » (Navigateur de projet > Nomenclatures/Quantités). Attention : cela MODIFIE le modèle (deux vues de nomenclature, aucun élément touché). Revit demande d'abord confirmation, et une seule annulation (Ctrl+Z) défait l'ensemble. Si le BOQ n'est pas encore calculé, l'analyse est faite d'abord. Non vérifié dans Revit.

**0.179.0 — Écrire les codes dans le modèle, depuis le ruban.** Le panneau « Exports » gagne un grand bouton « Écrire les codes » (crayon, orange foncé). Il fait la même chose que le bouton de la fenêtre : il écrit DanCI_BOQ_Code et DanCI_BOQ_Lot sur les éléments métrés du modèle hôte. Attention : cela MODIFIE le modèle. Revit demande d'abord confirmation (« Non » par défaut), et une seule annulation (Ctrl+Z) défait l'ensemble. Si le BOQ n'est pas encore calculé, l'analyse est faite d'abord. Non vérifié dans Revit.

**0.180.0 — Guide illustré sur le ruban.** Le panneau « Métré & BOQ » gagne un grand bouton « Guide illustré » (livre ouvert, bleu-vert), après « À propos ». Il ouvre la fenêtre, passe l'écran d'ouverture pour qu'il n'apparaisse pas sur les photos, fait défiler les onglets pour les photographier, puis crée le guide PDF et l'ouvre, comme le bouton de la fenêtre. Le modèle Revit n'est pas modifié : seul un PDF est écrit. Non vérifié dans Revit.

**0.181.0 — Météo du tableau de bord redessinée.** Le cadre « Météo du chantier » est plus lisible : de vraies icônes dessinées (soleil, nuages, pluie, orage, vent, brouillard, chaleur, poussière) remplacent les emojis de Windows ; la température du moment s'affiche en grand, avec le vent, l'humidité et la pluie en trois petites tuiles ; chacun des 7 jours est une carte avec la température maximale et minimale, une barre de température placée sur l'écart de la semaine, le risque de pluie en jauge, le vent, et une étiquette courte du conseil travaux (« Favorable », « Pluie », « Vent fort »…). Le conseil complet reste dans l'info-bulle. Les calculs, les repères et l'appel à Open-Meteo (seulement sur clic) ne changent pas. Non vérifié dans Revit.

**0.182.0 — Tableau de bord : tous les cadres harmonisés.** Dans la suite de la météo, les autres cadres prennent le même style : badge météo sur la 3D avec l'icône dessinée ; cartes chiffres avec pastille de couleur, origine en étiquette et barres par niveau posées sur une ligne ; « Ce qui a changé » avec la flèche dans une pastille ronde ; « Devis illustré » avec des coches dessinées ; « Extrait du BOQ » avec un en-tête souligné et les quantités en police technique ; « Origine des montants » en barre arrondie et légende en pastilles ; « Prix à saisir », « Voyants » en cartes ; codes de lot en pastilles ; rang du Pareto dans une pastille et cumul sur une piste ; « Quantités clés » séparées par des filets. Les fonds suivent le thème (clair ou sombre). Seul l'affichage change : aucun calcul, aucun export. Non vérifié dans Revit.

**0.183.0 — Graphiques en direct et page Interface plus clairs.** Les graphiques du tableau de bord (répartition par corps d'état, courbe d'avancement, santé du modèle, béton par niveau) passent à un style épuré : plus d'effets lumineux ni de balayage, des pastilles de valeurs lisibles, une légende Prévu / Réel. La page Réglages › Interface montre chaque style en petite fenêtre d'aperçu, chaque teinte de fond en miniature, et coche le choix actif. Les calculs et les exports ne changent pas. Non vérifié dans Revit.

**0.184.0 — Tous les onglets plus soignés.** Les éléments communs à tous les onglets sont harmonisés avec le tableau de bord : titres de page en Bahnschrift avec un petit filet à la couleur de l'onglet, sous-titres droits, cartes et cadres de chiffres plus arrondis, en-têtes de tableaux plats et lignes plus aérées, cadres de groupe sobres (Paramètres du projet), boutons sans halo lumineux. Les titres de section en capitales passent en minuscules. Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.185.0 — Studio 4D plus clair.** Le bandeau du Studio est rangé en deux lignes : en haut la date, le lecteur (boutons ronds et grand bouton Lecture dans une barre arrondie), la frise de dates et les trois indicateurs ; en bas les réglages avec un libellé court devant chaque liste (Vitesse, Pas, Montée, Rotation, Couleurs), les options en pastilles à cocher et les actions à droite. Courbe en S, histogramme et Gantt au style épuré (barres plates, en-têtes en minuscules, curseur de date ambre). Mêmes commandes, planning et vidéo inchangés. Non vérifié dans Revit.

**0.186.0 — Panneau Diagramme plus clair.** Dans Revit, le panneau Diagramme passe au style épuré : en-tête sans halo (titre Bahnschrift, total en dessous), modes « Afficher » et « Hauteur » en pastilles arrondies, chaque ligne du diagramme dans une petite carte (pastille numérotée de couleur, nom, part en %, barre fine sans halo, quantités), boutons d'action arrondis à la couleur de leur rôle. Mêmes commandes : isoler, sélectionner, colorer, barres 3D inchangés. Non vérifié dans Revit.

**0.187.0 — Fenêtre d'activation plus claire.** En-tête sobre (pictogramme cyan, titre Bahnschrift, sans halo), état de la licence dans un encadré coloré (jaune pendant l'essai, rouge si bloqué), chacune des trois étapes dans sa propre carte avec une pastille numérotée et un titre en minuscules, code du PC en cyan, bouton « Activer DanCI » mis en avant. Même fonctionnement : demande, clé, activation hors ligne inchangés. Non vérifié dans Revit.

**0.188.0 — Tableau de bord : zones de prix redessinées et graphiques liés au niveau.** Les quatre graphiques en direct suivent maintenant le niveau choisi (dans le bâtiment 3D, la fiche du niveau ou d'un clic sur une barre de béton) : lots du niveau dans les anneaux, courbe d'avancement propre au niveau avec un curseur qui suit la simulation 4D, vignette du niveau sur le radar, barre du niveau mise en avant avec sa part du béton. Un bouton « Tout le bâtiment » revient à la vue d'ensemble. Chiffres clés du haut, cartes chiffres, fiche du niveau, extrait du BOQ et origine des montants ont un style plus net (cartes arrondies, jauges arrondies avec pourcentage, pastilles teintées, montant de chaque origine). Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.189.0 — Touche magique du tableau de bord.** À l'ouverture et à chaque changement de niveau, les chiffres « roulent » en douceur jusqu'à leur valeur (chiffres clés du haut, cartes chiffres, part et montant du niveau choisi) et les jauges se remplissent de gauche à droite. Le chiffre final affiché est exactement celui du calcul. Si Windows demande de réduire les animations, tout s'affiche directement. Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.190.0 — Visite guidée du tableau de bord.** Un bandeau au-dessus du bâtiment résume le niveau choisi en une phrase (part du devis, montant, poste principal, béton, nombre d'ouvrages : seulement les chiffres de l'analyse). Le bouton « Visite guidée » présente ensuite chaque niveau à tour de rôle, du bas vers le haut, toutes les 4,5 s, comme un diaporama de réunion : le bâtiment 3D, la fiche du niveau et les 4 graphiques suivent, une barre d'étapes montre l'avancement. « Arrêter la visite » à tout moment ; un clic sur un niveau pendant la visite est respecté. Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.191.0 — Tableau de bord au style futuriste « cockpit ».** Chiffres clés, visite guidée, cartes chiffres, fiche du niveau, les 4 graphiques en direct et l'extrait du BOQ sont dans des cadres de type écran de pilotage : coins coupés, filet en dégradé de couleur, équerres lumineuses aux angles, grille fine en fond, petits repères, et une lueur qui parcourt le bord des grands cadres. Les graphiques ont un halo néon (anneaux, courbes, radar, chapeau lumineux des barres de béton) ; le bouton de la visite a deux anneaux qui tournent. Style classique : version claire et discrète. Si Windows réduit les animations, rien ne bouge. Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.192.0 — Tableau de bord encore plus futuriste.** Tous les panneaux du tableau de bord (bâtiment, météo, graphiques, extrait du BOQ, origine des montants, prix à saisir, répartition par lot, voyants, Pareto, quantités clés…) passent dans les cadres « cockpit ». Fond « salle de contrôle » : grille de points, sol en perspective qui fuit vers l'horizon, halos cyan et violet, bande de balayage qui descend lentement. Les grands chiffres sont « holographiques » (dégradé blanc vers cyan) et un faisceau lumineux balaie chaque graphique en direct. Style classique : fond et chiffres restent simples. Si Windows réduit les animations, rien ne bouge. Affichage seulement : calculs et exports inchangés. Non vérifié dans Revit.

**0.193.0 — Tableau de bord encore plus futuriste, sans quadrillage.** Les quadrillages derrière (grille de points du fond, sol en perspective, grille fine dans les cadres) sont retirés. À la place : deux aurores lumineuses floues (cyan et violette) qui ondulent lentement, une quarantaine de particules de lumière qui montent en scintillant, et l'« allumage » des cadres : à l'ouverture de l'onglet, le contour de chaque cadre se dessine de gauche à droite derrière un trait de lumière, en cascade. Style classique : rien de cela. Si Windows réduit les animations, rien ne bouge. Affichage seulement : aucun calcul ni export ne change. Non vérifié dans Revit.

**0.194.0 — Écran d'ouverture réorganisé, futuriste et élégant.** Une seule séquence, dans l'ordre, sur un seul axe : une ligne d'horizon lumineuse s'étire depuis le centre, le cadre « cockpit » (le même que le tableau de bord) s'ouvre à partir d'elle et son contour s'allume, l'emblème se construit, les lettres DanCI se décodent de gauche à droite, la phrase apparaît, puis les six étapes (Maquette, Métré, Prix, Devis, Planning 4D, Suivi) s'allument l'une après l'autre avec chacune son segment de barre et le pourcentage qui avance ; un reflet passe sur le nom et tout s'efface (environ 4,6 s, un clic passe toujours). Retirés car ils se superposaient : rayons, points en orbite, onde de choc, éclat, arcs, balayage, bâtiment avec grue et bordereau sur les côtés. Affichage seulement. Non vérifié dans Revit.

**0.195.0 — Documents exportés au style futuriste.** PDF : page de garde « cockpit » sans quadrillage (aurores cyan et violette, particules de lumière, ligne d'horizon, cadre à coins coupés et équerres lumineuses, cartes à trait lumineux) ; pages du devis avec un bandeau sombre pleine largeur (aurores, filet lumineux, coin coupé), en-têtes de tableau soulignés de cyan, titres de section avec une puce lumineuse, bandeaux de niveau soulignés de violet, rail lumineux et équerres discrets sur les pages claires, compteur de pages en pastille. Word : bloc titre sombre à trait cyan, fiche projet en style cockpit, titres avec trait lumineux, en-tête en bandeau sombre, pied à filet cyan. Excel : bandeau lumineux en haut de la page de garde (même motif que le PDF). Les pages intérieures restent claires pour l'impression. Habillage seulement : aucun montant, aucune quantité, aucune formule ne change. Non vérifié dans Revit.

**0.196.0 — tableau de bord et ouverture encore plus futuristes (affichage seulement).** Dans le tableau de bord, une lumière douce suit la souris derrière les cadres ; le bord d'un cadre s'éclaire quand la souris s'en approche ; une petite comète de lumière fait le tour de chaque cadre toutes les 8 secondes. À l'ouverture, quatre équerres de visée viennent se verrouiller autour du cadre central, un faisceau balaie le cadre, et les lettres « DanCI » clignotent cyan, violet et magenta pendant qu'elles se décodent. Le style clair et l'option « animations » sont respectés. Les calculs et les exports ne changent pas.

**0.197.0 — export HTML (maquette 3D) futuriste avec tableau de bord (affichage seulement).** La page HTML de la maquette 3D prend le style du tableau de bord : fond en aurores qui bougent doucement, sol en anneaux lumineux (plus de quadrillage), équerres lumineuses aux coins, faisceau qui balaie la vue, boutons et cartes aux coins coupés. Un nouvel onglet « Tableau de bord » à droite montre, d'après le BOQ exporté : totaux HT et TTC, nombre d'articles et d'éléments 3D, part des prix saisis, part mesurée sur la maquette, anneau de répartition du montant par lot, éléments dessinés par niveau et articles les plus importants. Un clic sur un lot, un niveau ou un article le montre dans la 3D. L'onglet « Articles du BOQ » garde la liste et la recherche. Les quantités et les montants ne changent pas.

**0.198.0 — onglet BOQ hyper futuriste (affichage seulement).** L'onglet BOQ prend le style du tableau de bord : fond « salle de contrôle » animé (aurores, particules, balayage), titre lumineux dans un cadre à coins coupés avec balayage, chiffres en lettres hologramme dans un cadre lumineux, barre de présentation et cartes « Bordereau » et « Détail » en cadres lumineux (bords qui s'éclairent près de la souris, comète qui fait le tour). Dans le tableau : en-têtes avec filet cyan-violet qui brille au survol, ligne survolée en dégradé néon, bandeau de niveau avec barre lumineuse et pastille du nombre de lignes, bandeau de lot avec barre à la couleur du lot. Les quantités, les prix et les exports ne changent pas.

**0.199.0 — cartes de matériaux dynamiques dans le tableau de bord.** Les cartes chiffres ne sont plus fixées sur béton, armatures et coffrage : elles suivent la maquette analysée. Une carte apparaît pour chaque famille de matériau réellement trouvée : béton, armatures, coffrage, acier de charpente, assemblages acier, bois, maçonnerie, couverture, étanchéité, isolation. Une famille absente n'a pas de carte (une maquette en acier et bois n'affiche ni béton, ni armatures, ni coffrage). Chaque carte a sa couleur, son total (en tonnes au-delà de 1 000 kg), sa barre par niveau, son origine (modèle ou estimé) et les noms des matériaux Revit de la maquette (les deux plus gros, puis « +N »). La carte « Éléments lus dans la maquette » reste à la fin. Les quantités du devis ne changent pas.

**0.200.0 — Cartes matériaux pour toutes les disciplines.** Les cartes du tableau de bord suivent maintenant toute la maquette : structure, architecture (maçonnerie, couverture, isolation, enduits, peinture, sols, faux-plafonds, portes, fenêtres), plomberie (canalisations, calorifuge, appareils sanitaires, raccords et vannes, sprinklers), électricité (conduits et chemins de câbles, luminaires, appareillage et tableaux, courants faibles) et CVC (gaines, bouches et grilles, accessoires, équipements). Des boutons « Tout / Structure / Architecture / Plomberie / Électricité / CVC » n'affichent que les disciplines présentes. S'il y a plus de 6 cartes, le tableau s'ouvre sur une seule discipline. Chaque carte montre les noms des matériaux ou des types Revit. Les quantités et le BOQ ne changent pas.

**0.201.0 — Onglet BOQ : tableaux plus grands et plus lisibles.** Le grand titre de l'onglet est retiré, car il est déjà dans le bandeau de la fenêtre. Les chiffres du bordereau et le choix « Par niveau / Par lot » sont sur une seule ligne. Les deux tableaux gagnent ainsi de la hauteur ; ils ont aussi une hauteur minimale, et le séparateur entre les deux se glisse toujours. La colonne « Désignation » n'est plus écrasée quand on passe de « Par niveau » à « Par lot ». Les colonnes Statut, Type, Matériau et Règle sont élargies. Le style futuriste est gardé. Les quantités et les exports ne changent pas.

**0.202.0 — Tableau de bord encore plus futuriste.** L'en-tête devient une passerelle de commande : cadre lumineux, titre holographique traversé par un reflet, et anneau d'orbite gradué qui tourne autour de la note de santé. Chaque titre de section a des équerres de visée autour de son icône, un filet à sa couleur avec des graduations au bout et une impulsion lumineuse qui le parcourt. En style classique, rien ne change. En mode calme (lecture du Studio 4D) ou si Windows réduit les animations, rien ne bouge. Affichage seulement : quantités et exports inchangés.

**0.203.0 — Le style futuriste dans tous les onglets et sous-onglets.** Chaque onglet (Audit, Forfaits, Validation, Matériaux, Niveaux, Planning, Suivi, Situations, Paramètres, BPU, BOQ descriptif, Temps unitaires, Sous-détail, Avenants, Trésorerie, Approvisionnements, Journal, Réserves, Sous-traitants, Risques, Rapport, Plans, Appel d'offres) reçoit le même habillage que le tableau de bord. L'en-tête devient un cadre lumineux à la couleur de l'onglet, avec un titre holographique. Les cartes deviennent des cadres aux coins coupés. Le fond animé « salle de contrôle » est visible derrière chaque onglet, toujours sans quadrillage. Tous les tableaux ont l'en-tête néon et le survol en dégradé de l'onglet BOQ. En style classique, l'affichage reste sobre. Affichage seulement : quantités et exports inchangés.

**0.204.0 — Ouverture de la fenêtre plus sûre.** Si la fenêtre DanCI ne peut pas s'ouvrir, Revit n'affiche plus l'erreur brute « Exception has been thrown by the target of an invocation ». DanCI montre la vraie cause en clair et écrit le détail complet dans le journal (%APPDATA%\DanCI\BOQ\logs). Les cartes matériaux ignorent une valeur illisible de la maquette (non numérique ou démesurée) au lieu de bloquer le tableau de bord. Quantités et exports inchangés.

**0.205.0 — Message d'erreur en clair sur tous les boutons du ruban.** Si un bouton du ruban échoue (Tableau de bord, BOQ, Paramètres, exports), Revit affiche maintenant la vraie cause, par exemple « DanCI : XamlParseException — … », avec le chemin du journal, au lieu de « Exception has been thrown by the target of an invocation ». La vérification de licence et le changement d'onglet à l'ouverture sont aussi protégés.

**0.206.0 — Correction : la fenêtre DanCI s'ouvre de nouveau.** Depuis 0.202.0, l'anneau d'orbite autour de la note de santé faisait échouer l'ouverture de la fenêtre (autotest : « Fenêtre Métré & BOQ — NullReferenceException »). L'anneau préparait ses calques trop tard. C'est corrigé ; le reste est inchangé.

**Version 0.207.0 — toutes les devises, thèmes de couleurs, choix de la police.**
- **Devises** : le devis, la devise secondaire, les prix de la bibliothèque et les forfaits acceptent maintenant toutes les devises du monde (156 codes ISO : USD, CDF, EUR, XAF, XOF, ZAR, GBP…). Les listes affichent « EUR — euro » ; tapez les premières lettres du code pour aller vite. Le montant en lettres suit la devise (« un million d'euros », « mille francs CFA (BCEAO) »).
- **Taux de change** : « 1 [devise] = [taux] [devise] », daté, saisi à la main, pour n'importe quelle paire. Les projets existants gardent « 1 USD = … CDF » et leur fichier ne change pas.
- **Thèmes complets** (Paramètres › Interface) : 12 thèmes en un clic (Cyberpunk, Matrice, Océan, Ébène et or, Braise, Glacier…), 8 nouveaux fonds et 12 couleurs d'accent, ou un accent personnalisé (#RRGGBB, les teintes trop sombres sont refusées).
- **Police de l'interface** : choisie parmi les polices recommandées ou toutes celles installées sur le PC, avec aperçu ; s'applique tout de suite à la fenêtre, au tableau de bord et au Studio 4D. Le PDF, Word et Excel gardent leurs polices.
- Par défaut (cyan néon, Bahnschrift, USD/CDF), l'affichage et les calculs sont identiques à la version précédente. **Non vérifié dans Revit.**

**Version 0.208.0 — écran d'ouverture encore plus futuriste.**
- Gyroscope holographique derrière le cadre : trois orbites inclinées qui tournent à des vitesses différentes, chacune avec son point lumineux, et un grand cadran pointillé.
- Éclat de lumière horizontal quand l'horizon s'allume, onde de choc à l'ouverture du cadre puis quand tout est prêt, bref éclair final.
- Flux de lumière qui descendent le long des bords (sans quadrillage), léger tremblement « signal » du nom DanCI pendant son décodage.
- Les étapes suivent la police choisie. Toujours un clic pour passer ; aucun chiffre du projet ; tous les effets s'arrêtent à la fermeture. **Non vérifié dans Revit.**

**Version 0.209.0 — écran d'ouverture : la tour hologramme mesurée.**
- Avant que le cadre s'ouvre, une tour en fil de lumière sort de la ligne d'horizon, étage par étage (RDC à R+5), puis un plan laser la parcourt de bas en haut : chaque étage mesuré passe du violet au cyan et sa cote s'allume. C'est l'image du métré DanCI.
- Le cadre s'ouvre ensuite devant la tour, qui reste en fond, au-dessus du cadre. Une seule chose se passe à la fois, dans l'ordre : horizon, tour, mesure, cadre, nom, étapes.
- Décor seulement : les libellés RDC, R+1… sont génériques, aucun chiffre du projet. Un clic passe toujours l'écran. **Non vérifié dans Revit.**

**Version 0.210.0 — style classique (blanc) plus net.**
- Texte calé sur les pixels de l'écran (rendu Windows « ClearType », lettres alignées sur la grille de l'écran) et mise en page arrondie au pixel : les caractères et les filets ne bavent plus.
- Les ombres portées sont retirées en style blanc : elles rendaient flou le texte des cartes. Elles reviennent si vous repassez en style futuriste ; l'écran d'ouverture garde ses lumières.
- Textes un peu plus foncés (titres, sous-titres, notes) et filets un peu plus marqués pour un meilleur contraste ; la graisse « Light » est remplacée par la graisse normale, plus lisible sur fond blanc.
- Le style futuriste, les calculs et les exports ne changent pas. **Non vérifié dans Revit.**

**0.211.0 — Export pour Power BI.** L'export crée aussi « <projet>_PowerBI.xlsx » : une feuille « Lisez-moi », puis un tableau Excel nommé par feuille (T_Projet, T_Lots, T_Articles, T_Niveaux, T_Montants_niveau, T_Elements, T_Pied_devis, T_Anomalies), sans mise en forme ni formule. Power BI Desktop le lit par Accueil > Obtenir les données > Classeur Excel et relie les tableaux par leurs colonnes communes (Code lot, Clé ligne, Niveau). Aucun chiffre nouveau : les montants par niveau reprennent la répartition de la feuille « BOQ par niveau », leur somme redonne le total des travaux HT ; un prix absent reste une case vide.

**0.212.0 — Sommaire du tableau de bord.** Une barre fixe en haut du tableau de bord liste ses sections, numérotées (Synthèse, Bâtiment, Météo, Évolution, Graphiques, Extrait du BOQ, Origine des montants, Lots, Pareto). La section à l'écran est allumée et un curseur lumineux glisse sous elle pendant le défilement ; à droite, la position (2 / 9) et une jauge de lecture. Un clic fait défiler en douceur jusqu'à la section, que quatre équerres viennent repérer. Les sections sans données disparaissent du sommaire. Affichage seulement : calculs et exports inchangés. Mode calme ou animations réduites de Windows : saut direct, sans glissement.

**0.213.0 — Écran d'ouverture : le plan, puis la tour.** Avant que la tour hologramme ne s'élève, son plan se trace au sol : le contour avec une tête lumineuse, puis les cloisons, puis les lignes de cote (sans chiffres) ; la tour se construit ensuite dessus et le plan s'estompe. L'écran est encadré par quatre équerres aux coins, prolongées par des filets le long des bords, avec le nom « DanCI · Métré & BOQ » et la date et l'heure du poste tapés lettre à lettre. La séquence garde son ordre (plan, tour, laser, cadre, lettres, étapes) et dure 0,4 s de plus ; un clic la passe toujours. Affichage seulement.

**0.214.0 — Tableau de bord en trois chapitres, ouverture en sas.** Le tableau de bord est rangé en trois chapitres annoncés par un grand numéro et un filet lumineux : 01 Vue d'ensemble (chiffres clés, bâtiment), 02 Chantier (météo, évolution, graphiques), 03 Coûts (extrait du BOQ, origine des montants, lots, Pareto). Le sommaire suit ces chapitres (1.1, 1.2, 2.1…) avec un filet entre chaque chapitre. Chaque section apparaît une seule fois, quand elle entre à l'écran : une ligne de lumière descend et la dévoile ; les chapitres tracent leur filet. L'écran d'ouverture sort en deux volets qui s'écartent depuis l'horizon, une ligne de lumière marque la jointure, et le tableau de bord apparaît derrière. Style classique, mode calme ou animations réduites : tout est affiché sans effet. Affichage seulement : calculs et exports inchangés.

**0.215.0 — Écran d'ouverture : 100 % et entrée automatique.** Correction : le pourcentage restait figé (0 % ou 70 %) et il fallait cliquer pour voir le tableau de bord. Cause : les minuteurs de l'écran d'ouverture étaient en priorité basse et Revit occupé les retardait sans fin. Le pourcentage est maintenant porté par l'horloge des animations (comme les barres des étapes) et monte toujours de 0 à 100 % ; la fermeture a deux déclencheurs (minuteur en priorité normale et horloge des animations) plus un filet de sécurité qui marche vraiment. À 100 %, le nombre s'allume et palpite une fois, un reflet balaie les six barres, puis l'écran s'ouvre en deux volets sur le tableau de bord. Les apparitions des chapitres du tableau de bord passent aussi en priorité normale. Affichage seulement.

**Nouveautés 0.216.0 (affichage seulement)** : les icônes de l'onglet DanCI du ruban Revit prennent le style futuriste de la fenêtre — tuile bleu nuit aux coins coupés, bord lumineux dans la couleur du bouton, pictogramme qui brille, petites équerres de visée. Noms et place des boutons inchangés ; le fond du ruban reste celui de Revit. Aucun calcul ni export modifié.

**Nouveautés 0.217.0 (affichage seulement)** : le menu de gauche de la fenêtre devient futuriste et reste rangé par étape. Tuiles d'icône aux coins coupés (comme le ruban), page ouverte mise en avant par une tuile nuit au pictogramme lumineux, un voile de sa couleur, des équerres de visée, une barre qui respire et un reflet qui passe une fois au clic ; chaque titre d'étape est prolongé par un trait de lumière. Pages, ordre, recherche (Ctrl+K) inchangés. Aucun calcul ni export modifié.

**Nouveautés 0.218.0** : à la demande, les icônes de l'onglet DanCI du ruban Revit reviennent au style d'avant la 0.216.0. Le menu de gauche futuriste de la fenêtre (0.217.0) est conservé. Aucun calcul ni export modifié.

**Correctif 0.219.0 (stabilité)** : fermer puis rouvrir la fenêtre DanCI pouvait bloquer puis fermer Revit. À la fermeture, des minuteries et animations (écran d'ouverture, horloge, titre, bande défilante, lecture 4D, visite guidée) continuaient de tourner, et la fenêtre fermée restait branchée au panneau « Diagramme ». Désormais tout est arrêté et débranché à la fermeture, et un garde-fou permanent absorbe et note dans le journal toute erreur d'affichage venant de DanCI, même fenêtre fermée. Aucun calcul ni export modifié.

**Nouveauté 0.220.0 (Revit 2027 lent)** : un « mode léger » coupe les effets animés en continu (graphiques vivants, bâtiment 3D qui tourne, balayages, halos, emblème). Couleurs, cadres, icônes et calculs ne changent pas. Il est actif par défaut sous Revit 2027 (signalé lent avec tous les effets) et inactif sous 2025 et 2026. Case à cocher dans Paramètres > Interface ; le choix est gardé dans `%AppData%\DanCI\BOQ\effets.txt` et s'applique à la prochaine ouverture de la fenêtre. Cause exacte de la lenteur sous 2027 non vérifiée.

**Correctif 0.221.0 (poids des assemblages acier)** : les assemblages acier Revit étaient comptés (U) mais leur poids (kg) restait « manquant ». Un assemblage détaillé range ses platines, boulons et soudures dans des sous-éléments : sa propre géométrie est vide. DanCI mesure maintenant la géométrie de ces sous-éléments (volume × 7 850 kg/m³, la même règle qu'avant). Un assemblage générique (simple symbole, sans platines ni boulons dessinés dans Revit) reste « manquant », avec la raison et les remèdes : rien n'est inventé.

**Correctif 0.222.0 (bâtiment 3D)** : éléments manquants ou déformés dans la vue 3D. (1) Un élément très détaillé pouvait être dessiné à moitié (lecture arrêtée en cours de route) : il est maintenant relu au niveau de détail « gros » de Revit, sinon il n'est plus dessiné en morceaux. (2) Les boîtes de remplacement ne servent plus que pour un élément droit et aligné sur les axes (un mur en biais ou courbe, une poutre inclinée devenait un gros bloc). (3) Les objets hors métré très détaillés (mobilier, garde-corps) ont un plafond plus bas pour ne plus prendre la place du bâtiment. (4) Maquette 3D interactive : une forme trop détaillée est d'abord relue en détail « gros » avant d'être remplacée par une boîte. Le texte sous le bâtiment indique ce qui n'est pas dessiné et pourquoi. Aucune quantité modifiée.

### Correctif 0.255.0 — Revit 2027 qui se fermait en rouvrant DanCI

- **Le constat (journal d'un utilisateur, Revit 2027.4, .NET 10)** : la fenêtre DanCI s'ouvre bien la première fois. Si on la ferme puis la rouvre dans la même session de Revit, Revit se ferme parfois tout seul, au « premier affichage » de la nouvelle fenêtre. Aucune erreur .NET n'est notée : l'arrêt vient du dessin de la fenêtre (carte graphique / moteur d'affichage), pas d'un calcul.
- **La correction** : dans Revit, fermer la fenêtre DanCI la **cache** au lieu de la détruire. Le bouton du ruban la fait revenir telle quelle (même page, mêmes résultats), sans recréer la fenêtre ni la 3D. Pendant qu'elle est cachée, l'horloge, la bande défilante et la simulation du tableau de bord sont en pause.
- Elle n'est vraiment fermée que si on l'ouvre pour **un autre projet** (pour relire ses prix et réglages), ou à l'arrêt de Revit.
- **Fausse alerte corrigée** : DanCI autonome et l'extension Revit partageaient le même fichier « boîte noire ». DanCI autonome ouvert à côté de Revit pouvait faire croire à une fermeture brutale de Revit, et activer le mode sans échec à tort. DanCI autonome a maintenant sa propre boîte noire (`%APPDATA%\DanCI\BOQ\autonome`).
- La version affichée par l'extension suit maintenant la version du produit (0.255.0).
- Rien ne change dans les calculs, les exports ni la maquette.

### Nouveauté 0.254.0 — DanCI autonome, étape 4 : installateur Setup.exe

- **Un vrai installateur Windows** : `DanCI_Autonome_<version>_Setup.exe` (environ 59 Mo, plus léger que le zip). Un double-clic ouvre un assistant en français aux couleurs de DanCI : accueil, installation, puis « Lancer DanCI maintenant » et « Lire le mode d'emploi ».
- **Sans droit administrateur**, pour le compte Windows courant, dans le même dossier que `Installer.cmd` (`%LOCALAPPDATA%\Programs\DanCI`) : raccourcis Bureau et menu Démarrer, « Ouvrir avec DanCI » pour les `.ifc` (le programme par défaut n'est pas changé).
- **Désinstallation dans Paramètres > Applications** (« DanCI — Métré & BOQ (autonome) »), avec version, éditeur, taille et icône. Licence, projets et exports sont conservés.
- **Mise à jour** : relancer le Setup.exe de la nouvelle version. DanCI ouvert ? L'installateur demande de le fermer. Le dossier `config` est d'abord copié à côté (`DanCI_config_<date>`), comme avec `Installer.cmd`.
- **Sûr** : dossier d'installation fixe (pas de page de choix), et le dossier n'est supprimé que s'il contient bien DanCI (`DanCI.exe` et `DanCI.dll`). Un test automatique vérifie ces règles dans le script.
- **Contrôles** : Windows 10 ou 11, 64 bits. Installation sans fenêtre pour les services informatiques : `Setup.exe /S` (désinstallation : `/S` aussi).
- **Icône DanCI** : l'emblème (hexagone et trois dalles) devient l'icône du programme, des raccourcis et de l'installateur.
- **Signature** : l'installateur n'est pas signé ; Windows peut afficher « Windows a protégé votre ordinateur » (Informations complémentaires > Exécuter quand même). L'éditeur peut le signer avec son certificat : `signtool sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /sha1 <empreinte> DanCI_Autonome_<version>_Setup.exe`.
- **Construction** : `tools/package-standalone.sh` produit le zip et le Setup.exe (NSIS 3, `makensis`, sous Linux ou Windows). Script : `install/autonome/DanCI-Setup.nsi`. Le zip avec `Installer.cmd` reste fourni.
- Rien d'autre ne change : calculs, exports et extension Revit sont identiques.

### Nouveauté 0.253.0 — DanCI autonome, étape 3 : métré sur plans DXF

- **Un plan DXF, sans Revit.** Dans l'onglet **Forfaits**, le bouton « Dessin DWG de la vue… » devient **« Plan DXF… »** dans DanCI autonome : choisissez un fichier `.dxf`, DanCI le lit et ouvre la même page de métré que pour un DWG dans Revit (lignes et blocs par calque, en mètres réels, sans échelle à caler). Ensuite tout est identique : ouvrages, mode de mesure, envoi dans le BOQ.
- **Unité du dessin** : lue dans le fichier ($INSUNITS : mm, cm, m, pouces, pieds…). Si le fichier ne la donne pas, DanCI **demande** l'unité en montrant la taille du dessin dans chaque unité ; elle n'est jamais supposée.
- **Ce qui est lu** (nouveau `Core/Takeoff/DxfReader.cs`) : lignes, polylignes (avec arcs), anciennes polylignes, cercles, arcs, ellipses, splines (par nœuds ou par points de passage), blocs insérés avec rotation, échelle, miroir et blocs imbriqués ; le calque 0 d'un bloc prend celui de l'insertion (règle DXF). DXF texte de toutes versions, accents UTF-8 ou anciens.
- **Ce qui est laissé de côté, et dit** : calques gelés ou éteints, espace papier (cartouches, mises en page), textes, cotes, hachures. Le message après la lecture indique ce qui a été ignoré.
- **DWG** : le format DWG est fermé ; DanCI le reconnaît et explique comment l'enregistrer en DXF (AutoCAD « Enregistrer sous », ou ODA File Converter gratuit). Le DXF binaire est aussi signalé.
- **Vérifié** sur un plan DXF réalisé avec un autre logiciel (ezdxf) : surfaces et longueurs identiques à moins de 0,1 % (les courbes sont découpées en petits segments).
- **L'extension Revit ne change pas** : le bouton y garde son nom et lit toujours le DWG de la vue. Aucun calcul ni export existant n'est modifié.
- 10 tests automatiques ajoutés (unités, unité absente, arcs, blocs tournés, calques cachés et espace papier, anciennes polylignes, splines, DWG et DXF binaire, accents).

### Nouveauté 0.252.0 — DanCI autonome, étape 2 : vue 3D intégrée

- **La maquette IFC en 3D, sans Revit.** Après l'analyse d'un IFC, la fenêtre **« DanCI — Vue 3D »** s'ouvre à côté de la fenêtre DanCI : glisser pour tourner, clic droit pour déplacer, molette pour zoomer, double-clic pour recentrer, boutons 3D / Dessus / Face / Côté / Tout afficher. Un clic sur un élément affiche sa fiche (type, niveau, matériau, quantités lues dans l'IFC, nombre de lignes du BOQ).
- **Les boutons qui agissaient sur la vue Revit marchent maintenant dans la vue 3D** : sélectionner les éléments d'une ligne, d'un constat ou d'un niveau (orange, le reste en verre), isoler, vue colorée par lot / statut / coût / prix avec légende, vue 3D du suivi, simulation 4D du Studio (construit = normal, en cours = couleur du lot, à venir = caché). L'enregistrement vidéo de la simulation reste dans DanCI pour Revit.
- **Tableau de bord** : le vrai bâtiment 3D (par niveau) est affiché à partir de l'IFC, comme dans Revit.
- **Exports** : la maquette 3D HTML interactive est maintenant produite aussi pour un IFC (fichier à part, comme dans Revit).
- **Lecture des formes IFC** (nouveau `Core/Ifc/IfcGeometryReader.cs`) : unités (mm, cm, m, pieds), placements en chaîne, extrusions (rectangle, cercle, ellipse, profils I, L, U, T, creux, profils quelconques avec trous, courbes indexées ou composites, arcs), B-rep à facettes, ensembles de triangles et de polygones (IFC4), types répétés (éléments mappés), blocs, tubes (armatures), révolutions, boîtes englobantes. Couleurs de l'IFC quand il en donne, sinon une teinte par type.
- **Limites dites clairement** : les ouvertures et découpes ne sont pas creusées (murs montrés pleins), les surfaces NURBS (B-rep avancés) ne sont pas dessinées ; un élément très détaillé est montré par sa boîte. La vue l'indique en haut à gauche.
- **Affichage seulement** : aucune quantité n'est tirée des formes 3D ; le métré, le BOQ et les exports existants ne changent pas. Un échec de lecture 3D laisse l'analyse intacte (noté dans le journal). L'extension Revit n'est pas modifiée.
- 10 tests automatiques ajoutés (unités, rotations, extrusions, trous de fenêtre, triangles, types répétés, volée rattachée à l'escalier métré, formes inconnues signalées, lien avec le BOQ et la maquette HTML).

### Nouveauté 0.251.0 — DanCI autonome, étape 1 : un programme Windows qui ouvre les fichiers IFC, sans Revit

- **Nouveau programme `DanCI.exe`** (projet `src/DanCI.BOQ.Standalone`), livré à part dans `DanCI_Autonome_<version>_win-x64.zip`. Il réutilise tels quels le moteur, les exports et la fenêtre DanCI ; seule la source du modèle change : un **fichier IFC** au lieu de la maquette Revit.
- **Mêmes règles que l'extension** : même catalogue, mêmes règles, mêmes prix (installation, entreprise ou projet), même analyse IFC. Un IFC donne le même BOQ dans Revit et dans DanCI autonome. Aucune quantité n'est inventée : seules celles de l'IFC sont lues.
- **Projet** : prix, paramètres, planning et forfaits sont enregistrés à côté de l'IFC (`<nom>.danciboq.json`, `<nom>_prix.json`). Les exports (Excel, PDF, Word, devis illustré, BOQ en anglais, planning MS Project, CSV, audit) sont écrits à côté de l'IFC, ou dans `Documents\DanCI\BOQ` si ce dossier est protégé.
- **Licence** : la même que l'extension (même clé, même essai, mêmes marques) ; le fichier `AddinLicense.cs` est partagé, pas copié.
- **Installation** : `Installer.cmd` (sans droit administrateur) copie le programme dans `%LOCALAPPDATA%\Programs\DanCI`, crée les raccourcis (Bureau, menu Démarrer) et ajoute « Ouvrir avec DanCI » pour les `.ifc` (le programme par défaut n'est pas changé). Le programme contient son propre .NET et les composants PDF : rien d'autre à installer. `Desinstaller.cmd` garde licence, projets et exports.
- **Pas encore** : vue 3D intégrée (étape 2), métré sur DXF (étape 3), Setup.exe (étape 4). Les fonctions qui agissent sur une maquette Revit (sélection, vues colorées, feuilles, paramètres, simulation 4D dans Revit) affichent « disponible dans DanCI pour Revit », sans erreur.
- **L'extension Revit n'est pas modifiée.** Un test automatique vérifie que DanCI autonome ne dépend pas de Revit.
- Construire le paquet : `tools/package-standalone.sh` (ou `dotnet publish src/DanCI.BOQ.Standalone -c R2026 --self-contained true`).

### Correctif 0.250.6 — Autotest : dernière erreur de couleur vide

- L'autotest écoute toutes les erreurs d'affichage pendant qu'il parcourt la fenêtre, y compris celles du **panneau « Diagramme »** ouvert dans Revit (il se met à jour en même temps). Ce panneau et le **Studio 4D** avaient encore des couleurs liées sans protection : une couleur vide y gardait l'affichage par défaut mais produisait une erreur. Elles passent maintenant par le même convertisseur sûr que la fenêtre principale (rien ne change à l'écran).
- Le rapport de l'autotest garde désormais la partie utile du message de WPF (quelle liaison, quel élément, quelle propriété), qui était coupée.
- Le test automatique contrôle aussi ces deux fichiers.
- Rien ne change dans les calculs ni les exports.

### Correctif 0.250.5 — Revit qui se ferme brusquement : boîte noire et mode sans échec

- **Boîte noire.** Tant que la fenêtre DanCI est ouverte, l'étape en cours (ouverture, lecture des prix, page affichée, action dans Revit…) est notée dans `%AppData%\DanCI\BOQ\en_cours.txt` et dans le journal. À une fermeture normale, ce fichier est effacé. S'il reste au démarrage suivant, Revit s'est fermé brusquement pendant cette étape : DanCI l'écrit dans le journal (« FERMETURE BRUTALE DE REVIT détectée… ») et vous la montre à la prochaine ouverture.
- **Mode sans échec, activé tout seul après une fermeture brutale.** La fenêtre DanCI est alors dessinée par le processeur au lieu de la carte graphique (un pilote graphique qui plante fait fermer Revit sans aucun message .NET), et tous les effets animés sont coupés. Seule la fenêtre DanCI est concernée, pas Revit. Case « Mode sans échec » dans Paramètres > Interface pour le retirer ou le remettre (s'applique à la prochaine ouverture de la fenêtre).
- Rien ne change dans les calculs, les exports ni la maquette.

### Correctif 0.250.4 — Mise en feuille : « Object reference not set to an instance of an object » ; autotest 9/9

- **Mise en feuille annulée par « Object reference not set to an instance of an object » : corrigé.** Depuis la 0.250.3, DanCI posait certaines vues (habillage de couleur du cartouche, vignette 3D, vues à mesurer) sans laisser Revit les calculer d'abord ; Revit peut alors ne rien rendre, et la suite s'arrêtait. Maintenant, si Revit ne rend rien, DanCI lui fait calculer le modèle une fois et réessaie : aussi rapide quand tout va bien, sans arrêt sinon.
- En cas d'échec, le détail complet de l'erreur est écrit dans le journal DanCI (pour trouver la cause du premier coup).
- **Autotest « Fenêtre » : dernière erreur de liaison supprimée.** Les couleurs prises sur l'élément parent (pastilles des onglets, listes de couleurs) pouvaient être vides ; elles gardent maintenant l'affichage par défaut, sans erreur. Un test automatique refuse désormais toute nouvelle couleur ou police liée sans cette protection.
- Rien ne change dans le rangement, les échelles, les calculs ni les exports.

### Correctif 0.250.3 — Mise en feuille : mesures des vues regroupées (gros projets)

- **Cause principale de la lenteur trouvée.** Pour connaître la taille de chaque vue, DanCI la posait sur une feuille provisoire et faisait recalculer **tout le modèle** par Revit, une fois par vue, puis encore jusqu'à 3 fois par vue pour vérifier les échelles. Avec « Toutes les vues du modèle » sur un gros projet, cela faisait des centaines de recalculs complets, de plus en plus lents (plusieurs heures).
- Maintenant toutes les vues sont posées **ensemble** sur la feuille provisoire et mesurées après **un seul** recalcul ; idem pour chaque vérification des échelles (4 recalculs au plus en tout, au lieu de 4 par vue).
- Les habillages de couleur des feuilles sont recentrés tous ensemble à la fin (au lieu d'un recalcul par feuille).
- Vues 3D colorées DanCI : les échelles certainement trop petites sont sautées sans recalcul.
- Le journal DanCI indique : le temps de préparation et de mesure des vues, chaque passe d'échelles, chaque feuille (« 12/40 »…) et la durée totale.
- Rien ne change dans le rangement, les échelles, les calculs ni les exports.

### Correctif 0.250.2 — Mise en feuille plus rapide, autotest sans erreur

- **Mise en feuille beaucoup moins lente sur les gros projets.** Revit recalculait tout le modèle plusieurs fois pour chaque feuille (contrôle des chevauchements, vignette 3D, calage de l'habillage), et ce temps grandissait à chaque feuille ajoutée. Maintenant :
  - le contrôle des chevauchements est fait une seule fois, à la fin, pour toutes les feuilles ;
  - l'étendue du bâtiment pour la vignette 3D est calculée une seule fois ;
  - l'échelle de la vignette 3D est calculée d'après son cadrage, sans recalcul du modèle ;
  - le « calage de l'habillage », qui échouait toujours (« The view does not return transforms ») et remplissait le journal, est retiré : l'habillage reste centré comme avant.
  - Le journal indique le temps de chaque feuille (« Mise en feuille : … faite en … ms »).
- **Autotest : « Fenêtre » et « Aperçu avant export » repassent au vert.**
  - Une couleur ou une police vide ne produit plus d'erreur de liaison : l'affichage par défaut est gardé, comme avant.
  - La lueur colorée de la tuile et du trait du titre de page est posée par le programme (même couleur qu'avant).
  - Le contrôle de l'aperçu ne trouvait pas les onglets des feuilles Excel (l'aperçu lui-même fonctionnait) : il les trouve.
- Rien ne change dans les calculs ni dans les exports.

### Correctif 0.250.1 — Feuilles : « Name cannot include prohibited characters »

- La vue 3D par défaut de Revit s'appelle « {3D} » ; sa copie « DanCI — {3D} » était refusée par Revit (accolades interdites) et toute la mise en feuille était annulée. Les noms de vues et de feuilles DanCI sont maintenant nettoyés : sans { } [ ] : ; | < > ? ` ~ \ (« {3D} » devient « DanCI — 3D »).
- Une vue que Revit refuse de copier ne fait plus annuler toute la mise en feuille : elle est signalée dans le compte rendu et les autres sont posées.

### Nouveautés 0.250.0 — Toutes les vues du modèle en feuille, types mélangés

- **« Toutes les vues du modèle (rien n'est laissé) »** (cochée par défaut) : plans d'étage, plans de plafond, de structure et de surfaces, coupes, élévations, vues de détail, vues de dessin et **toutes les vues 3D** de l'utilisateur. Chacune est copiée « DanCI — … » et posée sur une feuille ; les vues d'origine ne sont pas modifiées.
  - Une vue (autre que plan d'étage, coupe ou élévation) déjà posée sur une feuille de l'utilisateur y reste : elle est déjà en feuille. Le compte rendu dit combien.
  - Les détails et vues de dessin gardent leur échelle (leur contenu est dessiné pour elle), sauf s'ils ne tiennent pas sur le format. Une perspective garde la sienne.
  - Quadrillages et niveaux masqués dans les copies 3D.
- **Vues 3D et détails à deux (ou plus) par feuille** : chaque vue prend l'échelle qui permet d'en mettre au moins deux par feuille (moitié de la zone de dessin). 50 vues 3D donnent au plus 25 feuilles. Une seule vue 3D reste seule sur sa feuille.
- **« Mélanger les types (3D, coupes, détails…) sur une même feuille »** : toutes les vues sont rangées à la suite (plans, coupes, élévations, détails, 3D), chacune à son échelle, sur des feuilles « V01, V02… ». Une feuille dont les vues n'ont pas la même échelle porte « Diverses » dans le cartouche ; chaque vue garde son échelle dans son titre.
- Nouvelles familles de feuilles : « D » (détails) et « V » (types mélangés).

### Correctif 0.249.4 — Feuilles des vues 3D colorées : légende qui ne se tasse plus

- **Légende dessinée dans la vue 3D** (déperditions, carbone, énergie grise) : ses lignes sont posées pour l'échelle de la vue. Quand la mise en feuille changeait l'échelle, les textes gardaient leur taille mais leurs places rapetissaient, d'où les textes empilés. DanCI redispose maintenant la légende à la nouvelle échelle : mêmes écarts sur le papier, et toujours 25 mm à droite du bâtiment.
- **Échelle des vues 3D colorées** : elle est trouvée en mesurant la vue à chaque échelle, légende comprise. La vue est ensuite recentrée sur sa vraie boîte dans la zone libre, et ne sort plus de la feuille.
- **Quadrillages et niveaux** masqués dans les vues 3D DanCI (vues colorées, vue 3D DanCI, petite vue 3D du cartouche). Ils s'étalaient loin du bâtiment. Les vues de l'utilisateur ne sont pas touchées.
- **Cadres autour des textes** : aussi retirés des légendes (dans la 3D et en vue de dessin). Les types de texte DanCI ont toujours une largeur de 1.

### Correctif 0.249.3 — Feuilles : échelles qui se tiennent et textes sans cadre

- **Textes du cartouche** : les types de texte DanCI n'ont plus de cadre (« Afficher la bordure » désactivé) ni de marge interne. Le texte se pose exactement où le cartouche le prévoit, sans glisser ni chevaucher la ligne suivante.
- **Vues qui débordaient ou se chevauchaient** : les niveaux, repères et cotes gardent la même taille sur le papier quelle que soit l'échelle. DanCI mesure maintenant chaque vue **à l'échelle choisie**, puis refait le rangement tant que les tailles changent (3 passes au plus).
- **Coupes et élévations** : les copies DanCI sont cadrées sur le bâtiment (comme les plans), et les annotations sont rognées juste autour (25 mm à gauche et à droite, 15 mm en haut et en bas, sur papier). La place qu'elles prennent est donc connue d'avance, et l'échelle peut être plus grande. Les vues d'origine ne sont pas touchées.
- Si deux vues se touchent encore après la pose, un message le signale et propose « Une vue par feuille ».

### Correctif 0.249.2 — Feuilles : « Curve length is too small for Revit's tolerance »

- Revit refuse les traits de moins de ~0,8 mm.
  - Les dégradés découpaient les coins biseautés en bandes, avec parfois des bords minuscules.
  - Le soulignement du titre du tableau d'aciers et les petits crochets des croquis étaient trop fins ou trop courts.
  - Un seul trait refusé annulait toute la mise en feuille.
- Maintenant :
  - les sommets trop proches sont fusionnés ;
  - aucun trait ni bord de moins de 1 mm n'est envoyé à Revit ;
  - un trait, un aplat ou un texte refusé est omis (noté dans le journal) au lieu d'annuler les feuilles.
- Nouveau test : tous les modèles, formats et dégradés, et le tableau d'aciers, sans aucun trait de moins de 1 mm.

### Correctif 0.249.1 — Feuilles : « Filled regions can't be created in this document or view »

- Revit refuse les régions remplies directement sur une feuille : la mise en feuille était annulée en entier (0.248.0 et 0.249.0).
- Les aplats de couleur (blocs foncés, dégradés, bandeaux du tableau d'aciers) sont maintenant dessinés dans une **vue de dessin au 1:1 propre à chaque feuille** :
  - « DanCI — Habillage P01 » pour le cartouche ;
  - « DanCI — Tableau aciers F01 » pour le tableau d'aciers.
- Cette vue est posée sans titre et calée au millimètre sous le cartouche. Traits, textes et logo restent sur la feuille.
- Si les aplats échouent malgré tout, les feuilles sont quand même créées avec traits et textes, et DanCI le signale.
- « Mettre à jour les cartouches » refait l'habillage ; ces vues ne sont jamais déplacées comme des vues du projet.

### Nouveautés 0.249.0 — Couleurs, dégradés, vue 3D dans le cartouche, vues DanCI, nomenclatures et aciers sur les feuilles

- **Vos couleurs** :
  - une **couleur d'accent** et une **couleur foncée**, au choix dans une liste (cyan, violet, vert néon, or…) ou en code `#RRGGBB` ;
  - « Couleur du modèle » garde celle de Holo, Signal ou Épure ;
  - l'aperçu de la feuille suit tout de suite.
- **Dégradés futuristes** sur la bande du cartouche : en-tête et numéro en dégradé, voile coloré qui s'efface vers le bas, liseré dégradé.
  - Dans Revit, ce sont de fines bandes de couleur unie, car Revit ne connaît pas les vrais dégradés.
  - Case à cocher pour revenir aux aplats.
- **Seul le logo du bureau d'études / de l'entreprise** figure sur le cartouche. Le maître d'ouvrage garde son nom et son adresse, sans logo.
- **Case « Vue 3D du bâtiment »** dans le cartouche :
  - DanCI crée pour chaque feuille une petite vue 3D isométrique (« DanCI — Vignette 3D <n°> »), cadrée sur le bâtiment, ajustée dans la case, sans titre ;
  - « Mettre à jour les cartouches » la refait.
- **Aussi sur des feuilles** (cases à cocher) :
  - **vues 3D colorées DanCI** (suivi de chantier, bilan carbone, énergie grise, déperditions) : une feuille chacune, à l'échelle qui remplit la feuille, avec leur légende en haut à droite ;
  - **nomenclatures DanCI** (« DanCI — BOQ », par lot, par niveau…) : posées en haut à gauche ; trop longues, elles sont découpées en colonnes et sur plusieurs feuilles (numéros N01, N02…) ;
  - **nomenclature d'aciers façonnés** dessinée comme dans le classeur Ferraillage, à partir des armatures de la dernière analyse :
    - colonnes : élément, repère, forme, **croquis de façonnage**, Ø, nombre, longueurs, masse, cotes ;
    - puis le total et le récapitulatif par diamètre ;
    - autant de feuilles que nécessaire (F01, F02…), en-tête répété.
  - « Mettre à jour les cartouches » ne touche pas à ce tableau.

### Nouveautés 0.248.0 — Modèles de feuilles futuristes, cartouche en bande à droite

- **Cartouche en bande verticale à droite**, du haut au bas du cadre, collée au bord droit (56 mm en A4 à 96 mm en A0). Les vues se rangent à sa gauche.
- **Trois modèles** au choix dans la page « Mise en feuille » :
  - **Holo** : bleu nuit et cyan, blocs foncés aux coins coupés.
  - **Signal** : anthracite et orange.
  - **Épure** : clair, filets fins et accents turquoise, économe en encre.
- Contenu de la bande, de haut en bas :
  - **en-tête du bureau d'études** avec son logo et ses coordonnées ;
  - **projet** (nom, objet, lieu, n°) ;
  - **maître d'ouvrage** avec son logo ;
  - **intervenants** (maître d'œuvre, bureau d'études, entreprise) ;
  - zone **Notes** et **tableau des indices** ;
  - échelle, format, date, phase, dessiné, vérifié ;
  - **titre de la feuille** et **grand numéro**.
- **Cadre** avec marge de reliure, **coins de visée** et **repères de milieu** dans la couleur du modèle.
- **Aperçu dessiné de la feuille** dans la fenêtre, avec vos informations et vos logos, mis à jour quand vous changez de modèle ou de format.
- **Disposition des vues** (nouveau choix) :
  - **Auto** : un plan d'étage par feuille et la 3D seule ; coupes et élévations regroupées.
  - **Plusieurs vues par feuille** : plans, coupes, élévations regroupés par famille ; DanCI prend la plus grande échelle normalisée qui donne le moins de feuilles (par exemple 4 plans sur un A1 au 1:75 au lieu de 4 feuilles).
  - **Une vue seule par feuille** : chaque coupe ou élévation à sa propre plus grande échelle ; les plans d'étage gardent une même échelle.
  - **Remplissage** : l'espace libre est réparti entre les vues et autour d'elles ; le bloc des vues est centré à gauche du cartouche, au lieu d'être collé en haut.
  - Le titre de la feuille suit : « Plans — RDC, R+1, R+2 », « Coupe AA », « Coupes (1/2) ».
- **« Mettre à jour les cartouches »** applique le modèle choisi aux feuilles DanCI existantes et recentre leurs vues à gauche de la bande (même échelle).
- Textes trop longs : passage à la ligne, puis raccourcis par « … ». En A4, un bloc peut être omis faute de place ; DanCI le signale.

### Nouveautés 0.247.0 — Mise en feuille avec le cartouche DanCI

- Nouvelle page **« Mise en feuille »** (étape Maquette) : DanCI place vos **plans d'étage** (un par feuille, cadrés sur le bâtiment), vos **coupes** et **élévations** (plusieurs par feuille) et une **vue 3D** isométrique ombrée sur des feuilles Revit.
- **Échelle automatique** : la plus grande échelle normalisée (1:20, 1:50, 1:75, 1:100, 1:200…) où la vue tient ; même échelle pour tous les plans, et pour toutes les coupes. Vous pouvez aussi l'imposer. Format A0 à A4, paysage.
- **Bien positionnées** : vues centrées, rangées en lignes, jamais sur le cartouche, avec la place de leur titre.
- **Coupes** : si le projet n'en a aucune, DanCI crée une coupe longitudinale et une transversale par le milieu du bâtiment (option).
- **Cartouche DanCI** dessiné sur chaque feuille (180 × 78 mm, en bas à droite, cadre avec marge de reliure) : bureau d'études / entreprise avec son **logo** et ses coordonnées, **maître d'ouvrage** avec son **logo**, projet, lieu, n° de projet, maître d'œuvre, entreprise, titre et n° de la feuille, échelle, format, date, indice, phase, dessiné, vérifié. Les informations viennent de Paramètres (identité du projet, fiche entreprise, fiche client) ; un champ vide reste « — » et la page dit lesquels compléter. Aperçu du cartouche dans la page.
- **« Mettre à jour les cartouches »** : redessine cartouche et logos de toutes les feuilles DanCI après un changement de fiche ou de logo.
- Vos vues ne sont pas modifiées : DanCI travaille sur des **copies « DanCI — … »**. Confirmation demandée, une seule annulation (Ctrl+Z).

### Nouveautés 0.246.0 — Apports internes et inertie

- **Apports internes** (occupants, appareils, éclairage) : W/m² saisi × m² de pièces placées × durée de la période saisie (jours) × 24 / 1000. Deux nouvelles lignes dans la feuille « Climat ». Vide = non comptés, et c'est dit.
- **Inertie du bâtiment** : vous choisissez la classe (Très légère, Légère, Moyenne, Lourde, Très lourde) dans une liste de la feuille « Climat ». DanCI prend la capacité thermique normalisée de la classe (EN ISO 13790, tableau 12), calcule la constante de temps τ = Cm × m² / 3600 / H, puis le **taux d'utilisation des apports η** (part des apports vraiment utile au chauffage).
- **Besoin de chauffage** = pertes − η × (apports solaires + internes). Sans classe d'inertie, η n'est pas appliqué (= 1) : le résultat est identique à la 0.245.0. En climatisation : échanges + apports solaires + internes.
- Page « Déperditions » : nouvelle case « Apports internes » ; l'info-bulle du besoin montre η. Rapport Excel : lignes « Apports internes » et « Taux d'utilisation des apports η » avec leur calcul.
- Limite : η est appliqué à la période entière (pas mois par mois). Méthode simplifiée pour comparer des variantes, pas un justificatif réglementaire.

### Nouveautés 0.245.0 — Déperditions complètes : couches, ponts thermiques, air, soleil

- **U calculé par DanCI à partir des couches** du type Revit quand le type n'a pas de U : 1 / (Rsi + Σ épaisseur/λ + Rse), EN ISO 6946 (Rsi/Rse selon mur, toiture ou plancher ; lame d'air 0,18 m².K/W). Ordre de priorité du U : votre valeur saisie, puis le U du type Revit, puis le calcul par couches.
- **λ des matériaux** : celui que vous saisissez, sinon celui de l'actif thermique du matériau Revit, sinon une **valeur normalisée de départ** reconnue par le nom du matériau (béton, béton armé, parpaing, brique, BTC, enduit, plâtre, isolants, bois, acier, verre… — EN ISO 10456 ou valeur courante), **toujours marquée « à vérifier »**. Un matériau non reconnu reste sans λ : la paroi est « Sans U », jamais comptée à zéro. Nouvelle feuille **« Matériaux λ »**.
- **Ponts thermiques** : DanCI **mesure les longueurs** dans la maquette (tour des fenêtres et portes, plancher bas / murs, planchers intermédiaires / murs, toiture / murs) ; vous saisissez ψ (feuille **« Ponts thermiques »**, aucune valeur de départ).
- **Renouvellement d'air** : 0,34 × taux saisi × volume des pièces placées.
- **Apports solaires** : surface × g × facteur d'ombrage × ensoleillement saisi pour l'**orientation de chaque fenêtre** (nord géographique du projet) ; g de la famille Revit ou saisi.
- **Besoin estimé** : chauffage = pertes − apports solaires ; climatisation = échanges + apports (choix « Mode » dans la feuille « Climat »).
- Page : H total avec sa composition (parois, ponts thermiques, air), besoin, apports solaires. Rapport : nouvelles feuilles « Ponts et air », « Apports solaires », et le détail du calcul du U de chaque paroi.
- Toujours une méthode simplifiée (sans apports internes ni inertie) : utile pour comparer des variantes, pas un justificatif réglementaire.

### Nouveautés 0.244.0 — Déperditions de l'enveloppe

- **Nouvelle page « Déperditions »** (après « Bilan carbone »). DanCI lit dans la maquette, sans la modifier :
  - les murs dont le type a la fonction « Extérieur » (aire Revit, ouvertures déduites) et les murs-rideaux extérieurs ;
  - les toitures (aire en pente) et les sols du niveau le plus bas ;
  - les fenêtres et portes posées dans un mur extérieur (largeur × hauteur).
- **Calcul : H = Σ U × surface (W/K).** U = la valeur que vous saisissez pour le type, sinon le coefficient de transfert thermique du type Revit. **Une paroi sans U n'est jamais comptée à zéro** : elle est listée « Sans U ».
- **Climat saisi par vous, jamais inventé** : degrés-jours annuels (chauffage ou climatisation selon le site) → **kWh/an** = H × DJ × 24 / 1000 ; températures intérieure et extérieure de base → **puissance de pointe**.
- **Modèle « projet_DanCI_Coefficients_U.xlsx »** (un par projet, bouton « Coefficients U (Excel)… ») : un type de paroi par ligne, U de Revit pour mémoire, colonne « U saisi » vide à remplir, feuille « Climat ». Vos valeurs sont gardées quand le modèle est réécrit.
- **Export séparé « projet_Deperditions.xlsx »** : Lisez-moi, Bilan (par type de paroi, par niveau), Par type, Détail, Sans U.
- **Vue 3D « DanCI — Déperditions »** du vert au rouge (W/K par paroi), violet = sans U, avec la légende et le diagramme dessinés dans la vue.
- Non compris : ponts thermiques, renouvellement d'air, apports solaires. C'est un ordre de grandeur pour comparer des variantes, pas une étude thermique réglementaire.
- Le métré, les prix, le bilan carbone et l'énergie grise ne changent pas.

### Nouveautés 0.243.0 — Énergie grise des matériaux

- **Page « Bilan carbone » : deux choix en haut, « CO2e » et « Énergie grise ».** L'énergie grise suit exactement la même logique que le carbone : quantité de chaque ligne du BOQ × valeur par unité de son ouvrage (mêmes ouvrages, mêmes codes d'articles, mêmes « hors bilan »).
- **DanCI ne donne aucune valeur d'énergie de départ.** Le modèle des facteurs (« Facteurs (Excel)… ») a trois nouvelles colonnes : **L « MJ / unité (énergie grise) »**, **M « Source énergie »**, **N « Énergie vérifiée (Oui/Non) »**. Tant qu'elles sont vides, les lignes sont « sans valeur » et rien n'est compté à zéro. Un ancien modèle reçoit seulement ces trois en-têtes, vides ; le reste n'est pas touché.
- Résultats : total en **MWh** (1 kWh = 3,6 MJ), **kWh/m²** de pièces placées, par lot, par niveau, par ouvrage.
- **Export séparé « projet_Energie_grise.xlsx »** (Lisez-moi, Bilan, Détail, Sans valeur). Le classeur carbone ne change pas.
- **Vue 3D « DanCI — Énergie grise »** colorée du vert au rouge (violet = sans valeur), avec la légende et le diagramme dessinés dans la vue, comme pour le carbone.
- Les calculs et exports carbone ne changent pas.

### Nouveautés 0.242.0 — La légende du bilan carbone DANS la vue 3D

- **3D colorée + légende** dessine maintenant l'échelle des couleurs et le diagramme par lot et par niveau **dans la vue 3D « DanCI — Bilan carbone » elle-même, à droite du bâtiment** (plus de feuille séparée).
- Revit n'accepte pas de cases de couleur dans une vue 3D : les pastilles et les barres sont écrites en caractères pleins « █ » de la couleur de chaque classe. Mêmes couleurs, mêmes classes, mêmes chiffres qu'avant.
- Revit n'accepte des textes en 3D que dans une vue **verrouillée** : DanCI verrouille la vue dans son orientation. Pour la tourner, déverrouillez-la (cadenas en bas de la vue), puis relancez pour redessiner la légende au bon endroit.
- L'échelle de la vue (1:20 à 1:500) est choisie pour que la légende ait à peu près la hauteur du bâtiment.
- Relancer efface et redessine seulement les textes posés par DanCI (types « DanCI légende 3D » / « DanCI CO2 3D »).
- Si Revit refuse (vue en perspective, verrouillage impossible), la légende est mise dans une vue de dessin affichée à côté, comme en 0.240.0.
- La feuille « DanCI-CO2 — Bilan carbone » créée par la 0.241.0 n'est plus créée ; si elle existe dans votre projet, vous pouvez la supprimer.

### Nouveautés 0.241.0 — La 3D carbone et sa légende sur la même feuille

- **3D colorée + légende** place maintenant la vue 3D « DanCI — Bilan carbone » **et** la légende « DanCI — Légende bilan carbone » sur **une seule feuille « DanCI-CO2 — Bilan carbone »**, qui s'ouvre directement : légende en haut à droite, 3D à gauche, à une échelle courante choisie pour tenir dans la place restante.
- Cartouche : le premier du projet (un A3 de préférence) ; sans cartouche, la feuille est prévue en A3 paysage. Les fenêtres peuvent être déplacées à la main ensuite.
- Relancer met à jour la même feuille. Si l'une des deux vues est déjà posée sur une autre feuille, elle y reste (Revit n'autorise qu'une feuille par vue) et le message le dit. Si Revit refuse la feuille, les deux vues s'affichent côte à côte comme en 0.240.0.
- Retouches vues sur la capture Revit : textes de la légende en noir (blancs sur le fond sombre), noms de lots plus longs avant d'être coupés, « Nom du projet » (valeur par défaut de Revit) remplacé par le nom du fichier.
- Cela modifie le modèle (deux vues, une feuille) : confirmation demandée, une seule annulation (Ctrl+Z). Les éléments ne sont pas touchés.

### Nouveautés 0.240.0 — Légende et diagramme du bilan carbone dans Revit

- Page **Bilan carbone** > **3D colorée + légende** : en plus de la vue 3D « DanCI — Bilan carbone », DanCI dessine la vue **« DanCI — Légende bilan carbone »**, dans le style de la légende de couleurs des pièces :
  - le titre, le total (t CO2e) et, si la surface est connue, les kg CO2e/m² ;
  - l'**échelle** : une pastille de couleur et son libellé par classe (kg CO2e par élément), avec le nombre d'éléments. Ce sont exactement les couleurs et les classes de la vue 3D ; violet = sans facteur ;
  - le **diagramme** en barres **par lot** et **par niveau** (t CO2e et part du total ; au-delà de 8, le reste est regroupé en « Autres »).
- Les deux vues s'affichent **côte à côte** (mosaïque). La légende est une vue de dessin : elle peut être glissée sur une feuille.
- Pourquoi une vue à part : Revit n'accepte pas de pastilles de couleur (régions remplies) dans une vue 3D.
- Cela **modifie le modèle** (deux vues, leurs textes et pastilles, et quelques types « DanCI légende » / « DanCI CO2 ») : confirmation demandée, une seule annulation (Ctrl+Z). Les éléments du modèle ne sont pas touchés. Relancer redessine la légende avec les valeurs du dernier bilan.
- Toutes les valeurs viennent du bilan carbone calculé : rien n'est ajouté. Les textes de la légende restent en français, comme les noms des vues écrits dans Revit.

### Nouveautés 0.239.0 — Interface en anglais

- **Choisir la langue** : Paramètres du projet > Interface > « Langue de l'interface » : **Français** ou **English**. Le choix est gardé sur ce poste (fichier `interface.json`, comme les couleurs).
- **Ce qui passe en anglais** : menus, boutons, titres, onglets, bulles d'aide et messages des fenêtres DanCI (fenêtre principale, Studio 4D, panneau Diagramme, aperçu avant export, activation, fenêtre de progression), boîtes de dialogue DanCI dans Revit et boutons du ruban DanCI.
- **Ce qui ne change pas** : les données du projet, les quantités, les prix, les calculs et tous les exports français (Excel, PDF, Word). Le BOQ anglais reste l'export séparé de la version 0.238.0.
- **Restent en français** : les noms des vues et des nomenclatures écrits dans Revit, les graphiques dessinés dans les exports, le guide utilisateur et les textes de votre maquette (noms de types, de niveaux, de matériaux).
- **Ruban de Revit** : il change au prochain démarrage de Revit. Retour au français dans la fenêtre : fermez puis rouvrez la fenêtre DanCI.
- La traduction se fait à l'affichage : un texte saisi n'est jamais remplacé, et l'interface de Revit elle-même n'est pas touchée.

### Nouveautés 0.238.0 — Mercuriales de prix et BOQ en anglais

**Mercuriales officielles de prix.** Plutôt que de saisir les prix à la main, vous pouvez importer la mercuriale publiée par le ministère, la province ou la ville (fichier Excel ou CSV).

- Dans l'onglet **Paramètres**, carte « Bibliothèque de prix », cliquez **Mercuriale…** et choisissez le fichier. Toutes les feuilles du classeur sont lues. Les lignes de titre (sections) sont reconnues.
- DanCI cherche, pour chaque article de vos prix unitaires et chaque matériau du sous-détail, la ligne de la mercuriale qui lui ressemble le plus (code identique, ou mots de la désignation : « parpaing » et « agglo » = bloc, « fer » = acier…).
- Les unités sont converties : un « sac de 50 kg » donne un prix au kg, une tonne donne un prix au kg, etc. La conversion est écrite à côté du prix.
- Une carte **« Mercuriale importée : prix proposés »** apparaît en haut de l'onglet « Prix unitaires ». Vous y choisissez la colonne de prix (souvent une par ville) et la devise de la mercuriale.
- Les rapprochements **sûrs** sont déjà cochés. Les autres sont **à vérifier** : choisissez la bonne ligne dans la liste puis cochez. Rien n'est modifié tant que vous n'avez pas cliqué **Appliquer les prix cochés**.
- Les prix appliqués gardent leur source (« Mercuriale … , colonne …, ligne … ») et la date du jour. Cliquez ensuite **Enregistrer les paramètres du projet** comme d'habitude (et enregistrez le sous-détail pour les prix des matériaux).
- Les prix des matériaux du sous-détail ne sont proposés que si la mercuriale est dans la devise du devis.

**BOQ en anglais.** Pour l'Afrique anglophone et les bailleurs (Banque mondiale, BAD…), le bouton **BOQ en anglais** de la barre d'export crée deux fichiers séparés, à côté des autres exports :

- `…_BOQ_English.xlsx` : « Grand Summary », « Bill of Quantities » (un bill par niveau, ou par lot), « Schedule of Rates », avec des formules vivantes ;
- `…_BOQ_English.pdf` : le même contenu, prêt à joindre à une offre.

Les quantités, les prix et les totaux sont **exactement ceux du devis français** : seuls les textes changent. Les unités suivent l'usage anglais (U → No., ml → m, Ff → LS) et le montant est écrit en lettres en anglais.

Les lots et les articles du catalogue sont traduits. Les désignations venant de votre maquette (noms de types Revit) ne peuvent pas l'être d'avance : elles restent en français et sont listées dans la feuille « To translate ». Le bouton **Glossaire anglais…** ouvre votre fichier `Documents\DanCI\BOQ\glossaire_anglais.json`, déjà rempli avec ces textes : écrivez la traduction une fois, elle sert pour tous les projets suivants.

L'interface de DanCI reste en français dans cette version ; sa traduction complète en anglais est une étape suivante.

### Nouveautés 0.237.0 — Métré sur plans PDF ou DWG

DanCI permet maintenant de mesurer directement sur un plan, comme avec CostX ou Bluebeam, puis d'envoyer les quantités dans le même BOQ.

Trois boutons ont été ajoutés dans l'onglet **Forfaits** de la fenêtre DanCI, sous « Métré sur plan » :

- **Plan PDF…** ouvre la page de métré dans le navigateur. Vous y glissez un plan PDF (toutes les pages sont lisibles).
- **Dessin DWG de la vue…** lit le DWG importé ou lié dans la vue active de Revit. Si un DWG est sélectionné, c'est celui-là qui est lu. Les lignes et les blocs sont repris avec leurs calques, en mètres réels. Aucune échelle n'est donc à caler.
- **Importer un métré sur plan…** relit le fichier rendu par la page de métré.

Sur la page de métré, vous travaillez en quatre temps :

1. Créez un **ouvrage** en le choisissant dans le catalogue (le PU est repris) ou en le saisissant librement.
2. Choisissez son mode de mesure : longueur, surface ou nombre. Vous pouvez ajouter un multiplicateur, par exemple une hauteur de 2,80 m pour passer d'une longueur de mur à une surface.
3. Sur un PDF, calez d'abord **l'échelle** : cliquez les deux bouts d'une cote connue, ou saisissez l'échelle imprimée (1:100…).
4. Cliquez les points. Un double-clic ou « Terminer » finit la mesure. L'outil **Déduire** retire une surface, par exemple une trémie. Maj garde les traits droits.

Sur un DWG, les points s'accrochent aux sommets du dessin. Le bouton **Mesurer ce calque** reprend d'un coup toutes les lignes, contours ou blocs d'un calque.

Le bouton **Envoyer à DanCI** produit un petit fichier JSON. Une fois importé, chaque ouvrage devient une ligne de l'onglet Forfaits, avec la mention « (sur plan) » et une justification qui dit ce qui a été mesuré et à quelle échelle. Un nouvel import du même plan remplace les lignes précédentes au lieu de les doubler. Les ouvrages inconnus du catalogue sont gardés, avec un avertissement.

Le métré sur plan ne modifie pas les quantités venant de la maquette : il ajoute des lignes séparées.

Le travail en cours est gardé dans le navigateur. Les fichiers sont rangés dans le dossier `<projet>_metres_sur_plans`, à côté du fichier projet.

La lecture des PDF utilise **pdf.js** (Mozilla, licence Apache 2.0). Il est inclus dans DanCI, rien n'est téléchargé ni envoyé sur internet.

### Nouveautés 0.236.0 — Auto-contrôle du métré

Nouveau bouton **Auto-contrôle** (onglet DanCI, panneau « Maquette & métré »). DanCI construit lui-même trois bâtiments d'essai aux dimensions connues dans des projets Revit vierges, jamais enregistrés :

- une **maison** : murs en béton sur semelles filantes, une fenêtre, une cloison en maçonnerie avec une porte et un petit jour, et une dalle de toiture ;
- un **petit immeuble R+2**, contrôlé niveau par niveau ;
- un **parking métallique** : 6 poteaux et 7 poutres pris dans la bibliothèque de Revit, et un dallage.

Ces bâtiments sont métrés avec la vraie chaîne de calcul de DanCI. Chaque quantité est ensuite comparée au calcul fait à la main ; la formule est écrite dans le rapport.

Les tolérances sont :

- 0,5 % sur les volumes de béton ;
- 1 % sur les surfaces de maçonnerie ;
- 5 % sur la masse d'acier ;
- aucune sur les nombres d'éléments.

En option, le projet ouvert est aussi contrôlé, en lecture seule :

- il est analysé deux fois, et les deux métrés doivent être identiques ;
- ses totaux sont recoupés avec ceux de Revit ;
- ses ratios sont comparés aux fourchettes usuelles ;
- la note de la charte de modélisation et les erreurs de l'audit sont reprises.

Le résultat est un rapport HTML dans `Documents\DanCI\BOQ`, imprimable en PDF. Votre projet n'est jamais modifié.

### Nouveautés 0.235.0 — vos couleurs et votre police dans le ruban de Revit lui-même

- **Réglages › Interface › Thème de Revit** (désactivé par défaut) : une case « Appliquer mes couleurs et ma police au ruban de Revit », puis, au choix et dans n'importe quelle couleur :
  - **Fond du ruban** (onglets et panneaux) ;
  - **Écritures du ruban** (noms des boutons, des onglets, titres des panneaux) ;
  - **Onglet actif** (onglet ouvert, titres des panneaux) ;
  - **Icônes de Revit** : toutes les icônes de Revit redessinées dans une seule teinte (même dessin) ; l'onglet DanCI garde ses propres couleurs ;
  - **Police du ruban de Revit** (toutes les polices installées).
- « **Style DanCI pour Revit** » applique d'un clic : fond nuit, écritures claires, onglet actif à la couleur d'accent, icônes bleu glacier. « **Revit d'origine** » retire tout (vos choix restent gardés).
- Appliqué tout de suite et à chaque démarrage de Revit ; les onglets qui apparaissent plus tard (sélection, édition) sont recolorés à leur arrivée.
- **Rien n'est écrit dans Revit ni dans les projets** : décocher (ou démarrer Revit sans DanCI) rend Revit d'origine. Revit ne prévoit pas officiellement ce réglage (bibliothèque du ruban AdWindows) : chaque étape est protégée et notée dans le journal ; si Revit change lui-même de thème (Options › Couleurs), redémarrer Revit. Les palettes Propriétés / Navigateur de projet, les menus et la zone de dessin restent ceux de Revit.

### Nouveautés 0.234.0 — suivi terrain mobile (téléphone, sans internet)

- **Suivi de chantier › « Relevé mobile… »** : DanCI écrit **une page web autonome** (`Releve_terrain_<projet>_<date>.html`) avec les tâches du planning, niveau par niveau, leurs ouvrages et leurs éléments (catégorie, type, n° Revit), l'avancement prévu à la date d'état et les relevés déjà faits. Envoyez-la sur le téléphone (WhatsApp, e-mail, câble) et ouvrez-la dans le navigateur : **aucune application, aucun internet**.
- Sur le chantier : par tâche « Tout réalisé / Tout en cours / Rien de fait », ou élément par élément (**Fait**, **½** en cours avec son %, **—**) ; avancement global pour les tâches sans élément (installation…) ; **note de chantier** et **photos** (réduites à 1 280 px). Tout est gardé dans le téléphone tant que la page n'est pas « remise à zéro ».
- « Envoyer le relevé » crée un petit fichier `.json` (partage WhatsApp/e-mail quand le téléphone le permet, sinon enregistrement dans les téléchargements).
- **Suivi de chantier › « Importer un relevé terrain… »** : les éléments sont marqués à la **date du constat** ; un élément déjà relevé dans DanCI à une date plus récente **garde son relevé** ; les éléments disparus de la maquette sont ignorés et signalés ; un relevé d'un autre projet est signalé. Les photos et `Notes_de_chantier.txt` sont rangées dans `<projet>_releves_terrain\<date>_<nom>\`. Le suivi, le Gantt, la vue 3D du suivi et les situations se mettent à jour.
- **Le modèle Revit n'est pas modifié** ; seul le fichier projet (`.danciboq.json`) enregistre le relevé, comme les marques faites depuis la sélection Revit.
- Testé dans un navigateur de téléphone simulé (Chromium) ; **sur iPhone, l'aperçu de l'app Fichiers peut ne pas lancer la page** : à vérifier sur vos téléphones.

### Nouveautés 0.233.0 — couleurs des icônes, du ruban et des écritures à votre goût

- **Réglages › Interface › Couleurs des icônes et des écritures** : quatre couleurs libres, **n'importe quelle couleur** (24 pastilles proposées ou un code `#RRGGBB` tapé à la main) :
  - **Icônes** : pictogrammes du menu de gauche, tuile de la page ouverte et **pastilles des boutons DanCI du ruban de Revit** ;
  - **Pictogrammes du ruban** : le dessin posé sur chaque pastille (blanc d'origine ; foncé automatiquement sur une pastille très claire) ;
  - **Écritures** : texte courant de toutes les fenêtres DanCI (sous-titres et notes dans la même teinte, un peu fondue) ;
  - **Titres** : titres des pages, des cartes et des niveaux.
- Chaque choix s'applique et s'enregistre tout de suite (`interface.json`) ; « Origine » ou « Tout remettre aux couleurs d'origine » revient à l'affichage d'avant. Une couleur de texte peu lisible sur le fond est **signalée** (contraste < 3 : 1) mais appliquée quand même.
- Le ruban DanCI est redessiné aussitôt ; si un bouton ne change pas, redémarrer Revit. **Le fond du ruban, les noms des boutons et la police de Revit appartiennent à Revit** (Options › Couleurs › Thème de l'interface). La police des fenêtres DanCI se choisit déjà sur la même page.
- Affichage seulement : aucun calcul, aucun export (PDF, Word, Excel) et aucun modèle Revit ne change.

### Nouveautés 0.232.0 — Nomenclature Revit « DanCI — Coût par élément »

- Le bouton « Écrire codes et prix dans le modèle » crée aussi la nomenclature **« DanCI — Coût par
  élément »**. Elle est rangée dans Nomenclatures/Quantités et prête à poser sur une feuille.
- **Colonnes** : Catégorie, Famille et type, Lot, Code BOQ, Unité, PU, Montant, Prix (Renseigné /
  Manquant), kg CO2e, Détail.
- **Contenu** : toutes catégories, mais seulement les éléments qui portent un code DanCI.
  - Les lignes sont groupées par lot, avec un sous-total des montants et du CO2 pour chaque lot.
  - Le total général est en bas.
- **Mise à jour** : une nomenclature existante du même nom est mise à jour, pas recréée ; elle reste
  sur ses feuilles. Ce sont les mêmes chiffres que le BOQ, lus sur les éléments.
- Ajoutée au même Ctrl+Z que l'écriture. Si elle échoue, l'écriture des codes et des prix est gardée
  et la raison est affichée. Non vérifié dans Revit.

### Nouveautés 0.231.0 — Bilan carbone des matériaux

- **Nouvelle page « Bilan carbone »** (groupe Prix & devis). Calcul : quantité de chaque ligne du BOQ
  × facteur de son ouvrage (kg CO2e par m³, m², kg…). Périmètre : fabrication des matériaux, de
  l'extraction à la sortie d'usine (A1-A3). Résultats :
  - le total en tonnes de CO2e et le ratio par m² de pièces placées ;
  - la répartition par lot, par niveau et par ouvrage ;
  - les 10 lignes les plus émettrices et le détail ligne par ligne.
- **Facteurs de départ : valeurs génériques ICE** (Circular Ecology / Université de Bath), converties
  avec les dosages de `config\materiaux.json`. Exemple pour le béton à 350 kg/m³ :
  350 × 0,912 + granulats = 329,7 kg CO2e/m³. Toutes ces valeurs sont **indicatives et marquées « à
  vérifier »**. La page affiche la part du total calculée avec des facteurs non vérifiés.
- **Modèle Excel de vos facteurs** (bouton « Facteurs (Excel)… »).
  - Il est créé dans `%AppData%\DanCI\BOQ\Facteurs_carbone_DanCI.xlsx` avec les facteurs de départ.
  - Vous y corrigez les valeurs et ajoutez vos FDES, avec une ligne par code d'article si besoin.
  - Une fois une valeur vérifiée, cochez « Vérifié ».
  - Bouton « Relire » : recalcule le bilan avec vos valeurs.
- **Rien n'est inventé.**
  - Une ligne sans facteur est listée « Sans facteur » et n'est jamais comptée à zéro en silence.
  - Les terrassements et les coffrages sont « hors bilan », par choix de méthode affiché.
- **Dans Revit.**
  - La vue 3D « DanCI — Bilan carbone » va du vert (peu émetteur) au rouge (très émetteur) ; le violet
    signale les éléments sans facteur.
  - Un bouton sélectionne les éléments sans facteur.
  - Le paramètre `DanCI_BOQ_CO2` (kg CO2e de l'élément) est écrit avec les codes et les prix.
- **Rapport Excel `_Carbone.xlsx`** : Lisez-moi (méthode, limites), Bilan, Détail, Sans facteur,
  Facteurs utilisés.
- Ce bilan sert à comparer des variantes. Il ne remplace pas une étude réglementaire (RE2020, EDGE…).
  Non vérifié dans Revit.

### Nouveautés 0.230.0 — Écrire les résultats dans Revit

- **Prix sur les éléments.** Le bouton « Écrire codes et prix dans le modèle » écrit, en plus du
  code et du lot : `DanCI_BOQ_PU`, `DanCI_BOQ_Unite`, `DanCI_BOQ_Montant`, `DanCI_BOQ_Prix`
  (« Renseigné » / « Manquant ») et `DanCI_BOQ_Detail`.
  - Le montant d'un élément est sa part de chaque ligne, au prorata de sa quantité. Additionnés,
    les éléments d'une ligne redonnent exactement le montant de la ligne.
  - Sans prix : PU et montant restent vides. Aucun prix n'est inventé.
  - Vous pouvez faire vos propres nomenclatures Revit avec ces champs.
- **Vue 3D « DanCI — BOQ par coût »** (bouton « Coût ») : du vert (le moins cher) au rouge (le
  plus cher), en 5 classes de même effectif ; violet = sans prix.
- **Éléments sans prix.**
  - Le bouton « Sélectionner les éléments sans prix » les sélectionne dans Revit, sans modifier
    le modèle.
  - Le filtre de vue « DanCI — Sans prix » est créé à l'écriture.
- Confirmation demandée ; une seule annulation (Ctrl+Z) défait l'ensemble. Non vérifié dans Revit.

### Nouveautés 0.229.0 — Croquis de façonnage des armatures

- Chaque jeu de barres a maintenant son **croquis de façonnage**, dessiné d'après la vraie forme lue dans Revit (ligne moyenne de la barre, plis à angle vif, crochets compris), avec la longueur de chaque partie droite en mm.
- Dans le classeur **projet_Ferraillage.xlsx** (feuille Nomenclature, colonne « Croquis ») et dans la page **Ferraillage** de la fenêtre.
- Croquis schématique, comme sur une nomenclature d'aciers : les petits retours d'une barre longue sont agrandis pour être visibles ; les longueurs écrites sont les vraies. Une forme hors d'un plan (spirale) est projetée et signalée ; une forme illisible affiche « forme non lue » (rien n'est inventé).
- Aucun calcul ni masse n'est changé.

### Nouveautés 0.228.0 — Ferraillage réel (nomenclature d'aciers façonnés)

- Nouvelle page **Ferraillage** (étape 2 · Métré) et nouveau classeur **projet_Ferraillage.xlsx**, créés à partir des armatures MODÉLISÉES dans Revit (jeux de barres, armatures surfaciques et linéaires, treillis soudés).
- Pour chaque élément porteur (poteau, poutre, dalle, semelle…) : ses barres avec repère (numéro d'armature Revit), forme, diamètre, nombre, longueur d'une barre, longueur totale, masse, cotes A, B, C… et crochets.
- Récapitulatif par diamètre et **commande en barres de 12 m** (découpe optimisée, chutes en m et en %) ; masse par niveau et par diamètre ; **ratio réel kg/m³** de chaque élément et moyenne par catégorie, pour régler les ratios des éléments non ferraillés.
- « À vérifier » : barres sans repère, longueur variable (moyenne utilisée), diamètre hors table HA, nombre de barres non lu, barres plus longues que 12 m (recouvrement non ajouté).
- Mêmes masses que le BOQ : aucun calcul existant n'est changé. Les éléments sans barre modélisée restent estimés par ratio, comme avant, et sont comptés à part.

### Nouveautés 0.227.0 — Bâtiment 3D : la vue que vous regardez

- Le bâtiment 3D du tableau de bord suit maintenant la vue 3D ouverte dans Revit (si elle n'a pas de zone de coupe). Avant, c'était toujours la vue « {3D} » : si des murs y étaient masqués, ils manquaient au tableau de bord.
- La note du bâtiment 3D (ⓘ à côté de « éléments de la maquette ») dit quelles catégories du métré ne sont pas dessinées et pourquoi (masquées dans la vue, forme illisible ou trop détaillée).
- Aucun calcul ni export n'est changé.

### Nouveautés 0.226.0 — Tableau de bord plus compact

- Le haut du tableau de bord prend environ deux fois moins de place : l'en-tête tient sur une seule bande (titre, nom du projet, note de santé, mode présentation, bouton Planche).
- Le bandeau « EN DIRECT » n'apparaît plus que sur la planche, pour revenir au tableau interactif ; son aide est dans « ⓘ Aide » de l'en-tête.
- Les titres de chapitre (01, 02, 03) et la visite guidée sont plus minces ; le niveau et sa phrase tiennent sur une ligne.
- Rien n'est retiré : mêmes chiffres, mêmes boutons, mêmes clics. Aucun calcul ni export n'est changé.

### Nouveautés 0.225.0 — Bâtiment 3D : toit et dalle du parking

- Le bâtiment 3D du tableau de bord lit d'abord l'enveloppe (toits, dalles, murs, structure), puis les escaliers, portes et fenêtres, et en dernier le mobilier, les voitures et les équipements. Avant, l'ordre de lecture suivait les numéros Revit : des voitures très détaillées pouvaient épuiser le temps ou le nombre de triangles avant le toit.
- Une dalle de site (toposolide, terrain, plateforme) est montrée si elle a à peu près la taille du projet. Un terrain bien plus grand que le projet reste caché pour ne pas écraser la vue ; la note sous la 3D le signale.
- Aucun calcul ni export n'est changé.

### Nouveautés 0.224.0 — Export Excel façon Roombook

- Nouvel export **`…_Roombook.xlsx`**, construit comme l'extension Roombook / Areabook / Buildingbook d'Autodesk. Il s'ajoute aux autres : le BOQ, le « Carnet des pièces » et les autres fichiers ne changent pas.
- **Roombook** : niveau → pièce → postes numérotés (01.001.01…) et repliables : sol, plafond, murs bruts, portes et fenêtres à déduire, murs nets, plinthe, volume, portes et fenêtres (type et dimensions lues dans Revit), ouvrages métrés par DanCI. Chaque poste dit d'où il vient : Revit, calcul écrit, ou métré DanCI mesuré / estimé.
- **Areabook** : surfaces des pièces par niveau avec sous-totaux et part du niveau, puis par service.
- **Buildingbook** : toutes les quantités du métré par catégorie, type et niveau (mêmes chiffres que le BOQ).
- Créé par l'export complet quand le modèle a des pièces, ou par le bouton **Roombook Excel** de la page « Carnet des pièces ».
- Une porte ou une fenêtre sans dimensions n'est pas déduite : c'est écrit en rouge. Rien n'est inventé.

### Nouveautés 0.223.0 — Carnet des pièces (inspiré de Roombook)

- Nouvelle page **Carnet des pièces** (menu MÉTRÉ) : une ligne par pièce Revit avec niveau, numéro, nom, surface, périmètre, hauteur et volume **calculés par Revit**, finitions saisies dans la pièce (sol, murs, plafond, plinthe), portes et fenêtres.
- Pour la pièce choisie : les ouvrages que DanCI a métrés sur elle (carrelage, plinthes, enduits, peintures, faïence), avec « mesuré » ou « estimé ». Ce sont les mêmes chiffres que le BOQ.
- Totaux par niveau et par finition de sol. Les pièces non placées, non fermées ou au numéro en double sont signalées, avec ce qu'il faut faire.
- Double-clic : la pièce est sélectionnée dans Revit. Bouton **Carnet Excel** : classeur `…_Carnet_pieces.xlsx` (pièces, ouvrages par pièce, par niveau, par finition, par service, à corriger). L'export complet l'ajoute aussi quand le modèle a des pièces.
- Lecture seule ; rien n'est inventé ; le BOQ ne change pas.

## 5. Revit 2027 : ce qui a été vérifié et ce qui reste à vérifier

Consigne : *lire la doc du SDK 2027 avant d'écrire le `.addin` 2027, ne rien supposer*.

**Je n'ai pas pu lire la documentation officielle** : `help.autodesk.com` (Revit API Developer's
Guide) n'est pas joignable depuis l'environnement de développement, et le SDK 2027 (`.msi`
Autodesk) n'y est pas disponible. Ce qui suit distingue strictement le vérifié du non vérifié.

**Vérifié (par la compilation) :**
- Les paquets `Nice3point.Revit.Api.*` 2027 ciblent `net10.0-windows` ; 2025 et 2026 ciblent
  `net8.0-windows`.
- Les propriétés utilisées (`VersionNumber`, `SubVersionNumber`, `VersionBuild`, `VersionName`,
  `Language`, `CreateRibbonTab`, `GetRibbonPanels`, `PushButtonData`, `TaskDialog`…) existent avec
  la même signature en 2025, 2026 et 2027. **Aucun `#if` n'a été nécessaire à cette étape.**

**Rapporté par des sources secondaires, NON vérifié dans la doc Autodesk :**
- Revit 2027 tourne en .NET 10 ; add-ins à recompiler en `net10.0-windows`.
- Le manifeste dispose de réglages d'**isolation des dépendances** : un élément
  `ManifestSettings` avec `UseRevitContext` (false = add-in chargé dans son propre
  `AssemblyLoadContext`) et `ContextName`. Une source les attribue à Revit **2026** déjà ;
  2027 ajouterait des **dépendances déclarées** entre add-ins (types API `AddInDependencyBase`,
  `ClientIdDependency`, `ContextNameDependency`) et des réglages `PublicAssemblies` /
  `UseAllContextsForDependencyResolution`.
- En 2027, les manifestes « tous utilisateurs » seraient refusés sous `ProgramData` et devraient
  être sous `Program Files\Autodesk\Revit\Addins\2027`. **Notre installation est par utilisateur
  (`%AppData%`), donc non concernée**, si l'information est exacte.

**Décision à l'étape 1** : le manifeste 2027 est **identique** au 2026 (schéma classique, sans
isolation). C'est le choix qui ne repose sur aucune hypothèse. L'isolation deviendra utile à
l'étape 6 : ClosedXML entraîne `DocumentFormat.OpenXml`, une DLL que d'autres add-ins chargent
souvent dans une autre version (conflit classique « première version chargée gagne »).

**À faire de votre côté (ou me donner accès) avant l'étape 6** : dans le SDK 2027
(`Revit 2027 SDK\Revit API Developers Guide` ou `RevitAPI.chm`, rubrique *Add-in Registration*
et *What's New*), relever :
1. la syntaxe exacte de `ManifestSettings` / `UseRevitContext` / `ContextName`, leur
   emplacement (dans `<RevitAddIns>` ou dans `<AddIn>`) et leur **valeur par défaut** en 2027 ;
2. l'année d'introduction (2026 ou 2027) ;
3. la syntaxe des dépendances déclarées et des assemblies publiques ;
4. tout changement des dossiers de manifestes.
Je créerai alors `Manifests\DanCI.BOQ.R2027.addin.template` (et R2026 si l'isolation y existe).

## 6. Limites et risques identifiés à l'étape 1

1. **Onglet partagé « DanCI ».** Revit lève une exception si un add-in crée un onglet qui
   existe déjà. Notre code la gère. Mais si l'extension *Structures métalliques v0.91* appelle
   `CreateRibbonTab("DanCI")` **sans** l'intercepter et qu'elle charge **après** nous, c'est
   elle qui échouera. L'ordre de chargement des add-ins n'est pas garanti. Je n'ai pas son code
   source : à vérifier dans Revit (§3, point 5). Correctif de son côté : un `try/catch` autour
   de `CreateRibbonTab`.
2. **Versions flottantes des paquets Revit** (`2026.*`) : imposé par le cahier des charges et
   pratique, mais une restauration future peut prendre un paquet plus récent. Les versions
   résolues sont listées au §1. Si la reproductibilité stricte du build l'exige, on figera les
   versions.
3. **.NET 8 en fin de support** (10 novembre 2026) : les builds 2025/2026 restent en `net8.0`
   car c'est le runtime de ces versions de Revit. Une assembly `net8.0` se charge dans un
   runtime .NET 10 : si Autodesk bascule 2025/2026 en .NET 10, le build actuel doit continuer
   à charger. La ligne « Runtime .NET » du journal permettra de le constater.

## 7. Dépendances : compatibilité .NET 8 → .NET 10

Ajoutées à l'étape 6, versions figées dans `DanCI.BOQ.Export.csproj`.

| Paquet | Version (figée) | Frameworks publiés | .NET 10 |
|---|---|---|---|
| ClosedXML | 0.105.1 | netstandard2.0, netstandard2.1 | ✅ testé (export complet sous net10.0) |
| DocumentFormat.OpenXml (dép. de ClosedXML) | 3.x | net8.0, **net10.0**, netstandard2.0 | ✅ |
| QuestPDF | 2026.9.2 | net6.0, net8.0, **net10.0**, netstandard2.0 + natifs Windows x64 | ✅ testé (PDF généré sous net10.0) ; licence : voir §4 quinquies |
| System.Text.Json | inclus dans le runtime | — | ✅ (fourni par .NET 8 / .NET 10 ; pas de version NuGet embarquée) |

Point d'attention pour ClosedXML : il est publié pour netstandard uniquement. Il fonctionne
sous .NET 10, mais ses dépendances transitives (polices, `SixLabors.Fonts`…) sont à vérifier
dans Revit même, et c'est là que l'isolation du §5 compte.
