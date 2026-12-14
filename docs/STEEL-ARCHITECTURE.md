# DanCI Steel — Architecture du module charpente métallique

*Phase 1 : architecture, analyse de l'API Revit 2026, moteur géométrique testé.*

---

## 1. Périmètre

Le module génère, à partir d'une configuration paramétrique, la charpente d'un bâtiment à deux
versants, puis la met à jour sans doublon quand une dimension change.

| Inclus | Hors périmètre (décidé) |
|---|---|
| Poteaux, portiques à âme pleine, fermes Pratt / Howe / Warren | Assemblages : platines, goussets, raidisseurs, boulons, tiges d'ancrage |
| Pannes courantes, sablières, faîtières | Vérifications EN 1993 (prévues plus tard, séparées de la géométrie) |
| Lisses de long pan | Structures spatiales, mixtes acier-béton, fermes personnalisées (annoncées, refusées proprement) |
| Poutre au vent, palées de stabilité | Potelets et lisses de pignon (phase 4) |
| JSON, bibliothèque de profils, quantitatif | Dynamo et Python : inutiles, tout est en C# sur l'API Revit |

**Les profils sont des hypothèses de modélisation.** La génération ne dimensionne rien ; chaque
génération le rappelle dans ses messages.

---

## 2. Place dans DanCI Structural Studio

Un nouveau projet, **`DanCI.Structural.Steel`**, à côté des modules béton. Comme `Core` et
`Engine`, il ne connaît ni Revit ni WPF — la règle de dépendance de la CI le vérifie désormais.

```
DanCI.Structural.Core      unités, conversions mm <-> pieds (réutilisé)
DanCI.Structural.Steel     NOUVEAU — moteur acier, testable sans Revit
   Configuration/          JSON : modèle, lecture/écriture, validation
   Profiles/               bibliothèque de profils (JSON embarqué + fichiers du bureau d'études)
   Geometry/               Point3, Vector3 (mm)
   Generation/             HangarGeometry (résolution), SteelStructureGenerator
   Model/                  StructuralMember, SteelStructureModel
   Synchronisation/        SyncPlan : créer / modifier / garder / supprimer
   Takeoff/                quantitatif théorique
DanCI.Structural.Revit     phase 2 : Steel/ — écriture des barres, lecture de l'existant
DanCI.Structural.UI        phase 3 : fenêtre DanCI Steel
DanCI.Structural.App       phase 2-3 : bouton « Steel » du ruban
```

### Le flux

```
JSON ──► SteelConfigSerializer ──► SteelConfigValidator ──► HangarGeometry (m → mm, une fois)
                                                                   │
                                                  SteelStructureGenerator
                                                                   │
                                             SteelStructureModel (barres + clés + signatures)
                                   ┌───────────────┬───────────────┼────────────────┐
                              aperçu (UI)   TheoreticalTakeoff   SyncPlan ◄── éléments DanCI lus dans Revit
                                                                   │
                                                       transaction Revit unique (phase 2)
```

---

## 3. La mise à jour paramétrique : clé, signature, plan

C'est l'exigence centrale du cahier des charges (§6). Le principe retenu :

1. **On ne déplace jamais d'anciens objets.** À chaque actualisation, le moteur régénère toute
   la structure à partir de la configuration — c'est une fonction pure, testée comme telle.
2. **Chaque barre a une clé de génération stable** qui décrit sa place dans la logique de la
   structure, pas sa position : `COL/F03/R` (poteau droit du portique 3), `DIAG/F00/L/02`,
   `PURLIN/L/03/B02` (panne 3 du versant gauche, travée 2), `RBRACE/R/B07/P04/A`…
3. **Chaque barre a une signature** : rôle, profil, extrémités au dixième de mm, orientation.
4. **Le plan de synchronisation** compare la génération aux éléments DanCI présents dans Revit
   (clé et signature lues dans l'Extensible Storage) :

| Situation | Action Revit |
|---|---|
| Clé absente du modèle | **Créer** |
| Clé présente, signature différente | **Modifier en place** (ligne, type, orientation) — l'ElementId, les cotes et les étiquettes survivent |
| Clé présente, signature identique | **Ne pas toucher** |
| Élément DanCI dont la clé n'est plus générée | **Supprimer** |
| Deux éléments pour une même clé (copier-coller manuel) | Rattacher le premier, signaler l'autre |

Une clé donne au plus un élément : **la duplication est impossible par construction.** Le plan
exige une confirmation de l'utilisateur dès qu'il supprime, ou qu'il modifie plus du quart des
éléments.

Exemple testé (portée 20 → 25 m) : les poteaux gauches restent intacts, les poteaux droits
sont modifiés en place, les fermes passent de 6 à 7 panneaux par versant (montants, diagonales,
pannes et croix de la poutre au vent nouveaux créés), et une seconde actualisation ne trouve
plus rien à faire.

---

## 4. Analyse de l'API Revit 2026

### Méthode

Un programme sonde reprenant **chaque appel prévu pour la phase 2** a été compilé contre
`RevitAPI.dll` 2026 (paquet `Nice3point.Revit.Api.RevitAPI` 2026.4.10, celui du projet), et la
documentation XML livrée avec la DLL a été lue pour les points sensibles. Compiler prouve que
l'appel existe avec cette signature ; cela ne prouve pas son comportement, qui reste à vérifier
dans Revit (phase 2).

Résultat : **tous les appels existent**, à une correction près — l'énumération de justification
s'appelle `YZJustificationOption`, pas `YZJustifications`. C'est exactement le genre d'erreur que
cette étape devait attraper avant d'écrire du code de production.

### Appels retenus

| Besoin | API Revit 2026 | Remarque |
|---|---|---|
| Charger une famille de profil, activer un type | `Document.LoadFamily(string, out Family)`, `Family.GetFamilySymbolIds()`, `FamilySymbol.Activate()` | Le type doit être actif avant la création |
| Poutre, panne, lisse, membrure | `Creation.Document.NewFamilyInstance(Curve, FamilySymbol, Level, StructuralType.Beam)` | Catégorie Structural Framing |
| Diagonale, contreventement | idem avec `StructuralType.Brace` | Structural Framing, usage contreventement |
| Poteau vertical | `NewFamilyInstance(XYZ, FamilySymbol, Level, StructuralType.Column)` + `FAMILY_BASE_LEVEL_PARAM`, `FAMILY_TOP_LEVEL_PARAM`, `..._OFFSET_PARAM` | Catégorie Structural Columns ; orientation par `ElementTransformUtils.RotateElement` |
| Modifier en place | `LocationCurve.Curve`, `LocationPoint.Point`, `Element.ChangeTypeId` | Conserve l'ElementId |
| Orientation de la section | `STRUCTURAL_BEND_DIR_ANGLE` | Pannes perpendiculaires au versant, lisses âme horizontale |
| Calage sur l'axe | `Z_JUSTIFICATION`, `YZ_JUSTIFICATION` (`YZJustificationOption.Uniform`) | Le moteur décrit des axes ; la justification « centre » les y place |
| Empêcher Revit de raccourcir les barres | `StructuralFramingUtils.DisallowJoinAtEnd(instance, 0/1)` | **Structural Framing seulement** (lève une exception sur un poteau) |
| Matériau | `STRUCTURAL_MATERIAL_PARAM` | Nuance S235…S460 |
| Identifiant de génération | `ExtensibleStorage` : `SchemaBuilder`, `Entity`, `Element.SetEntity` | Déjà employé par `DesignDataStore` |
| Paramètres lisibles en nomenclature | `ExternalDefinitionCreationOptions(name, SpecTypeId.String.Text)`, `InstanceBinding`, `GroupTypeId.IdentityData` | Rôle, clé, profil, numéro de portique |
| Retrouver les éléments | `FilteredElementCollector.OfCategory(OST_StructuralFraming / OST_StructuralColumns)` | Filtrés ensuite par schéma DanCI |
| Identifiant d'élément | `ElementId.Value` (`long`) | `IntegerValue` a disparu de l'API 2026 (absent de la DLL) |
| Suppression | `Document.Delete(ICollection<ElementId>)` | |
| Annulation en un Ctrl+Z | `TransactionGroup` + `Transaction`, `FailureHandlingOptions` | Comme les modules béton |
| Conversion d'unités | `UnitConverter.MmToFeet` (Core) ou `UnitUtils.ConvertToInternalUnits` | Une seule conversion, dans la couche Revit |

### Choix écartés, et pourquoi

- **La ferme native Revit (`Truss.Create`)** existe, mais elle dépend d'une famille de ferme
  préparée et sa triangulation se pilote mal depuis l'extérieur. Les barres de ferme sont donc
  créées une à une comme Structural Framing : chacune garde sa clé, son profil et son
  quantitatif, et la mise à jour reste uniforme.
- **`DirectShape` / géométrie importée** : exclus par le cahier des charges — ce ne sont pas
  des objets BIM.
- **Steel Connections (Advance Steel)** : sans objet, les assemblages sont hors périmètre.
- **Dynamo** : n'apporte rien que l'API ne fasse plus directement.

### Revit 2027

Tout le code Revit est confiné dans `DanCI.Structural.Revit` et `DanCI.Structural.App`. Le
passage à 2027 consiste à monter la version des paquets `Nice3point.Revit.Api.*` et à
recompiler : le compilateur désigne alors exactement les appels qui ont changé. Le moteur
acier, qui n'en dépend pas, ne bouge pas.

### Ce qui ne peut être vérifié qu'en ouvrant Revit

- La présence des familles de profils européennes dans le gabarit utilisé, et leurs noms de types
  (`IPE400` ou `IPE 400`…). La phase 2 prévoit une table de correspondance profil → famille/type,
  avec un message clair si un type manque.
- Le comportement réel des justifications et de l'angle de rotation sur une panne inclinée.
- Les performances : environ 430 éléments pour le hangar de démonstration, dans une seule transaction.

---

## 5. Géométrie générée

Repère : **X** suit la longueur, **Y** la portée, **Z** la verticale ; origine au pied du poteau
gauche du premier portique. Toutes les barres sont décrites par leur **axe**, en mm.

- **Travées.** Si la longueur n'est pas un multiple de l'entraxe : travées égales par défaut
  (43 m / 5,5 m → 8 travées de 5,375 m, avec avertissement), ou `fixed_with_end_remainder`
  (7 × 5,5 m + 4,5 m).
- **Fermes.** Triangulées, membrure inférieure horizontale à l'égout, talon sur le poteau. Le
  nombre de panneaux par versant découle de l'espacement maximal des pannes : **chaque panne
  tombe sur un nœud**, jamais en travée de membrure. Membrures continues (une barre par
  versant, un seul entrait) ; montants et diagonales en barres individuelles ; poinçon au faîtage.
- **Pannes.** Sur appuis simples, une barre par travée, âme perpendiculaire au versant.
- **Lisses.** Files équidistantes entre le pied et l'égout, âme horizontale (le vent sur l'axe fort).
- **Contreventement.** Travées de rive par défaut (ou liste explicite) : croix dans chaque
  panneau de versant entre deux lignes de pannes, croix pleine hauteur sur chaque long pan.

### Limites connues

- **Talon à hauteur nulle.** Près de l'appui, les membrures physiques se chevauchent (le premier
  montant mesure 0,50 m entre axes, pour 0,35 m de demi-hauteurs cumulées IPE 400 / IPE 300).
  Analytiquement juste, visuellement chargé dans Revit. Une hauteur de talon (ferme
  trapézoïdale) est prévue en phase 3.
- Pignons sans potelets ni lisses (phase 4).
- Bâtiment à un seul niveau.

---

## 6. Feuille de route

| Phase | Contenu | État |
|---|---|---|
| **S1** | Architecture, analyse de l'API, JSON, profils, moteur géométrique, plan de synchronisation, quantitatif théorique | ✅ Fait — 187 tests, fiche [STEEL-01](validation/STEEL-01.md). **Rien n'est encore écrit dans Revit.** |
| S2 | Couche Revit : table profil → famille, création des poteaux et barres, Extensible Storage, paramètres partagés, application du plan de synchronisation dans une transaction | À faire — **première validation dans Revit, par l'utilisateur** |
| S3 | Interface WPF : géométrie, système, profils, éléments secondaires, aperçu, Générer / Actualiser / Réinitialiser / Exporter ; hauteur de talon | À faire |
| S4 | Pignons : potelets, lisses de pignon ; options de contreventement | À faire |
| S5 | Quantitatif lu dans le modèle Revit, export Excel et PDF | À faire |
| S6 | Tests dans Revit, performances, installeur | À faire |
| Plus tard | Vérifications EN 1993 (sections, flambement, déversement, déformations) derrière une interface séparée, connexion Robot | — |
