# DanCI Studio — organisation du package

Ce document décrit comment les 10 extensions de DanCI Studio sont organisées : la base commune,
les licences, le choix du pays, de la langue et de la monnaie, et l'ordre de développement.

> Règle de fond : DanCI Studio **aide** à vérifier et à chiffrer. Il ne remplace ni l'ingénieur,
> ni le bureau de contrôle, ni les textes officiels. Les outils de vérification affichent toujours
> « **Aide à la vérification, pas une certification** ».

---

## 1. Vue d'ensemble

```
DANIEL/ (dépôt)
├── boq/                      DanCI — Métré & BOQ (produit existant, licence à part)
│   └── src/DanCI.BOQ.Core    ← base commune réutilisée : licence RSA, essai, journal, métré, prix
│       src/DanCI.BOQ.UI      ← base commune réutilisée : style (ThemeColors), fenêtres d'activation et de progression
│       src/DanCI.BOQ.RevitAdapter ← métré depuis Revit (utilisé par 06 et 03)
└── studio/                   DanCI Studio
    ├── config/               fichiers MODIFIABLES, jamais codés en dur
    │   ├── pays.json                 27 pays, zones, langues proposées, monnaie proposée
    │   ├── monnaies.json             XAF, XOF, CDF, NGN, GHS, GNF… (aucun taux de change)
    │   ├── references_normatives.json NF/DTU, Eurocodes, BS, texte national, autre
    │   ├── langues/fr.json, en.json  textes de l'interface (pt et es prévus)
    │   ├── regles/modele/*.json      ce que les outils savent vérifier, SANS valeur
    │   ├── change_tracker.json       tolérances et paramètres ignorés de la comparaison
    │   └── bim_doctor.json           seuils proposés de BIM Doctor (modifiables)
    ├── src/
    │   ├── DanCI.Studio.Common       base commune du Studio (sans Revit)
    │   ├── DanCI.Studio.RevitCommon  base commune côté Revit : licence, réglages, style, ruban
    │   ├── DanCI.ChangeTracker.Core  06 : comparaison et coût (sans Revit)
    │   ├── DanCI.ChangeTracker.Export 06 : Excel et CSV (sans Revit)
    │   ├── DanCI.ChangeTracker.Addin 06 : ruban, lecture Revit, fenêtres
    │   ├── DanCI.BimDoctor.Core      01 : contrôles, note, historique (sans Revit)
    │   ├── DanCI.BimDoctor.Export    01 : Excel et CSV (sans Revit)
    │   ├── DanCI.BimDoctor.Addin     01 : ruban, lecture Revit, fenêtre
    │   ├── DanCI.Planning.Core       03 : import P6 / MS Project / CSV, rattachement, 4D (sans Revit)
    │   ├── DanCI.Planning.Export     03 : Excel et CSV (sans Revit)
    │   └── DanCI.Planning.Addin      03 : ruban, lecture Revit, couleurs 4D, fenêtre
    ├── build/StudioAddin.targets     paquet de chaque extension (un dossier, un zip)
    └── tests/DanCI.Studio.Tests
```

Chaque extension suit le même découpage : **Core** (calcul, testable sans Revit) → **Export** →
**Addin** (seule partie qui parle à Revit). La règle « le Core ne connaît pas Revit » est vérifiée
par les tests et par la CI, comme pour le BOQ.

---

## 2. La base commune

| Besoin | Où | Repris du BOQ ? |
|---|---|---|
| Licence RSA, essai 15 jours, plusieurs PC, délai de grâce, horloge reculée | `DanCI.BOQ.Core.Licensing` | oui, tel quel |
| Licence **par extension** ou **pack** | `DanCI.Studio.Common.ModuleLicense` | nouveau, au-dessus du BOQ |
| Contexte d'une extension dans Revit, porte de licence, fenêtre Réglages, boutons communs | `DanCI.Studio.RevitCommon` | nouveau (sorti de Change Tracker à l'arrivée de BIM Doctor) |
| Style futuriste / classique | `DanCI.BOQ.UI.Themes.ThemeColors` | oui (le choix fait dans le BOQ s'applique au Studio) |
| Fenêtre d'activation | `DanCI.BOQ.UI.Views.ActivationWindow` | oui, avec le nom de l'extension |
| Fenêtre de progression annulable | `DanCI.BOQ.UI.Progress.ProgressDialog` | oui |
| Journal d'erreurs | `DanCI.Studio.Common.StudioLog` | même règle que BoqLog, un fichier par extension |
| Exports Excel | ClosedXML (même version que le BOQ) | oui |
| Exports PDF | QuestPDF (composants PDF du BOQ) | prévu : pas encore branché dans le Studio |
| Métré et prix | `DanCI.BOQ.Core` (moteur, bibliothèques de prix) | oui |
| Pays, monnaies, langues, règles par pays | `DanCI.Studio.Common` | nouveau |

**Pourquoi réutiliser les projets du BOQ au lieu de les copier ?** Une seule version du code de
licence et de métré : une correction profite à tous. Contrepartie : dans Revit, le BOQ et le Studio
partagent `DanCI.BOQ.Core.dll`, et Revit n'en charge qu'une copie. **Le BOQ et le Studio doivent
donc être installés depuis la même livraison.** Même règle entre extensions du Studio, qui partagent
`DanCI.Studio.Common.dll` et `DanCI.Studio.RevitCommon.dll`. Chaque extension vérifie au démarrage
ces versions et prévient si un BOQ ou une autre extension installée est trop ancienne ; l'installateur
le signale aussi.

Plus tard (quand trois extensions seront livrées), on pourra sortir cette base dans un dossier
`shared/` : ce sera un simple déplacement de fichiers, les noms de produits signés ne changent pas.

---

## 3. Licences

* Le nom du produit fait partie du **texte signé** de la licence. Une licence n'ouvre que le produit
  qu'elle nomme :

  | Clé | Ouvre |
  |---|---|
  | `DanCI — Métré & BOQ` | le BOQ (toutes les licences déjà émises) |
  | `DanCI Studio — 06 Change Tracker` (et 01 à 10) | cette extension seulement |
  | `DanCI Studio — Pack complet` | les 10 extensions du Studio (pas le BOQ) |

* Même fonctionnement que le BOQ : nom + e-mail + code du PC, **sans Internet**. Le code du PC est
  le même pour toutes les extensions DanCI : un client n'a qu'un code à envoyer.
* Essai de 15 jours **par extension** (essayer l'une n'use pas l'essai d'une autre).
* Emplacements : `%AppData%\DanCI\Studio\<Extension>\` et `%AppData%\DanCI\Studio\Pack\`.
* Outil de l'éditeur : `DanCI-Licences creer --produit 06 …` ou `--produit pack …`. En mode
  interactif, la ligne « Produit : » de la demande du client est reprise.
* Une clé d'un autre produit est refusée avec un message clair (« licence d'un autre produit DanCI »).

**Décision à confirmer :** le pack Studio n'ouvre pas le BOQ (produit à part). Si tu veux un
« pack tout DanCI », il suffit d'ajouter un nom de produit de plus — dis-le moi.

---

## 4. Pays, langue, monnaie, normes

Chaque extension a le bouton **Réglages** (le même partout). Ils sont enregistrés à côté de la
maquette (`<maquette>_DanCI_studio.json`) et comme valeurs par défaut du poste.

* **Pays** : 27 pays (Afrique centrale, Afrique de l'Ouest, Sahel). Le choix propose une langue et
  une monnaie, sans les imposer.
* **Langue** : français, anglais. Portugais (Angola, Cap-Vert, Guinée-Bissau, Sao Tomé) et espagnol
  (Guinée équatoriale) sont listés comme « prévus » : ajouter `pt.json` ou `es.json` dans
  `config/langues` suffit. Un texte manquant s'affiche en français, jamais vide.
* **Monnaie** : choisie par projet. **Aucun taux de change n'est livré, aucune conversion
  automatique.** Si les prix du BOQ ne sont pas dans la monnaie du projet, l'outil le dit.
* **Référence normative** : NF/DTU, Eurocodes, BS, texte national, autre — rien n'est imposé.
  Tant qu'elle n'est pas choisie, les réglages le signalent.

### Règles par pays

* Les fichiers `config/regles/modele/<domaine>.json` (accessibilité, incendie, surfaces,
  ferraillage, carbone) listent **ce que les outils savent vérifier, sans aucune valeur**.
* Les valeurs sont saisies par l'utilisateur pour son pays, avec leur **source** (texte officiel et
  article), puis **validées** (nom et date). Fichier : `%AppData%\DanCI\Studio\regles\<PAYS>\`.
* Une règle non renseignée est signalée : « DanCI ne l'invente pas : saisissez la valeur de votre
  texte officiel ». Une règle saisie mais non validée est signalée aussi.
* L'éditeur de règles (fenêtre) sera livré avec la première extension qui en a besoin (10, 05 ou 08).

---

## 5. Les 10 extensions et l'ordre de développement

Une extension terminée (validée dans Revit) avant de commencer la suivante. À ta demande, BIM Doctor
puis BIM Planning ont été commencés avant la validation des précédentes dans Revit : les trois
restent « à valider ».

| Vague | N° | Extension | Ce qu'elle réutilise | État |
|---|---|---|---|---|
| 1 | 06 | Change Tracker | métré et prix du BOQ, « Ce qui a changé » | **0.3.1 livrée — à valider dans Revit** |
| 1 | 01 | BIM Doctor | base commune, style de rapport du BOQ | **0.3.1 livrée — à valider dans Revit** |
| 2 | 03 | BIM Planning 4D & 5D | n'ajoute que ce que le BOQ n'a pas : import P6 / MS Project / CSV, rattachement, couleurs 4D dans Revit (Gantt, courbe en S, 5D restent dans le BOQ) | **0.3.1 livrée — à valider dans Revit** |
| 2 | 04 | Smart Coordination | — | à faire |
| 2 | 02 | Auto Documentation | — | à faire |
| 3 | 05 | Structural Detailing | DanCI Structural Studio (racine du dépôt) | à faire — règles validées par un ingénieur |
| 3 | 10 | Regulatory Checker | règles par pays | à faire — jamais une certification |
| 3 | 08 | Energy & Carbon | règles « carbone », climat chaud sec / humide | à faire |
| 3 | 07 | Family Generator | — | à faire |
| 3 | 09 | Facility Management | — | à faire — Excel / COBie d'abord |

---

## 6. Livraison

* `studio/build-all.ps1` : compile 2025, 2026, 2027, lance les tests, produit un zip par extension
  et par année (`ETAPE1_DanCI-Studio-<Extension>_<version>_Revit<année>.zip`). Toutes les
  extensions du Studio portent le même numéro de version (une livraison).
* Un seul installateur (`install/Installer.ps1`) pour toutes les extensions : il lit le manifeste
  du paquet.
* Le BOQ se compile toujours avec `boq/build-all.ps1`.
* Rien n'est publié sur GitHub Releases sans accord.
* Jamais dans le dépôt : clé privée (`.pem`), registre des licences, clés des clients, fichiers
  personnels (`.gitignore` du Studio et du BOQ, et le script de paquet refuse un `.pem` ou une
  `.danci-licence` dans un zip).
