# STEEL-01 — Le hangar de démonstration, côté moteur

**Module** : DanCI Steel, génération géométrique
**Tests** : `tests/DanCI.Structural.Tests/Steel/` (187 cas)
**Version** : 3.16.0 + module acier, phase S1

> Cette fiche valide le **moteur** : géométrie, clés, plan de mise à jour, quantitatif
> théorique. Elle ne dit rien du modèle Revit, qui n'est pas encore écrit (phase S2).

---

## 1. Les données du cahier des charges

| | |
|---|---|
| Longueur | 43 m |
| Portée | 20 m |
| Égout | 6 m |
| Relevé du faîtage | 3 m |
| Entraxe | 5,5 m |
| Système | Fermes triangulées Pratt |
| Poteaux / arbalétriers | HEB 300 / IPE 400 (hypothèses de modélisation) |

Fichier : [`docs/steel/hangar-demo.json`](../steel/hangar-demo.json). Il est relu et généré
par les tests : il ne peut pas diverger du code.

Le JSON de l'exemple §7 du cahier des charges, recopié tel quel, est lu et validé sans
modification.

## 2. Ce qu'il fallait trancher

**43 m n'est pas un multiple de 5,5 m** (43 / 5,5 = 7,82). Le moteur ne l'ignore pas :

- par défaut, **8 travées égales de 5,375 m**, et un avertissement le dit ;
- en option, 7 travées de 5,5 m et une travée de rive de 4,5 m.

**Nombre de panneaux de ferme.** Rampant de √(10² + 3²) = 10,44 m, pannes à 2,0 m au plus :
6 panneaux de 1,74 m le long du rampant. Chaque panne tombe sur un nœud de la ferme — vérifié
par test, panne par panne.

## 3. Résultat

Pente 16,7°, faîtage à 9,00 m, 9 portiques, **426 barres** :

| Rôle | Profil | Nombre | Longueur | Masse théorique |
|---|---|---:|---:|---:|
| Poteaux | HEB 300 | 18 | 108,00 m | 12 636 kg |
| Membrures supérieures | IPE 400 | 18 | 187,93 m | 12 459 kg |
| Entraits | IPE 300 | 9 | 180,00 m | 7 596 kg |
| Montants (dont 9 poinçons) | SHS 100×100×6 | 99 | 162,00 m | 2 819 kg |
| Diagonales | SHS 100×100×6 | 90 | 207,61 m | 3 612 kg |
| Pannes courantes | IPE 160 | 80 | 430,00 m | 6 794 kg |
| Sablières | IPE 160 | 16 | 86,00 m | 1 359 kg |
| Faîtières | IPE 160 | 8 | 43,00 m | 679 kg |
| Lisses (2 files) | IPE 120 | 32 | 172,00 m | 1 789 kg |
| Poutre au vent | CHS 60,3×3,2 | 48 | 271,18 m | 1 223 kg |
| Palées de long pan | CHS 76,1×3,2 | 8 | 64,44 m | 371 kg |
| **Total** | | **426** | | **51 337 kg** |

Longueurs d'axe, sans assemblages ni coupes. Vérification manuelle des poteaux :
18 × 6 m × 117 kg/m = 12 636 kg ✓.

Soit environ 60 kg/m² au sol. C'est élevé pour un hangar de 20 m : une membrure de ferme en
IPE 400 est un choix lourd. Le chiffre reflète les hypothèses du cahier des charges, pas un
dimensionnement.

## 4. Ce que les tests garantissent

**Bibliothèque de profils** (65 profils IPE, HEA, HEB, CHS, SHS, RHS) — pour chacun, l'aire
calculée sur les dimensions nominales recoupe l'aire tabulée à moins de 1 %, et la masse
tabulée vaut l'aire × 7 850 kg/m³ à moins de 1 %. Contrôle du contrôle : une épaisseur
d'aile du HEB 300 portée volontairement de 19 à 29 mm fait échouer le test (écart de 38,75 %).

**Géométrie**
- nombre exact de barres par rôle ; clés et signatures toutes uniques (aucun objet superposé) ;
- âme de chaque barre perpendiculaire à son axe ; poteaux âme dans le plan du portique, pannes
  âme perpendiculaire au versant, lisses âme horizontale ;
- chaque montant et chaque diagonale relie une membrure supérieure à l'entrait ;
- Pratt : diagonales descendant vers le milieu ; Howe : montant vers le milieu ; Warren : aucun
  montant hors poinçon ;
- chaque demi-ferme vérifie b = 2j − 3 (treillis plan isostatique) pour Pratt, Howe et Warren,
  de 1 à 9 panneaux ;
- même configuration ⇒ mêmes barres, mêmes clés, mêmes signatures.

**Mise à jour paramétrique**
- régénérer sans changement : 426 « garder », rien d'autre ;
- portée 20 → 25 m : poteaux gauches gardés, poteaux droits modifiés en place (même
  identifiant), 7 panneaux au lieu de 6, nouvelles barres créées, aucune suppression ; après
  application, exactement la nouvelle structure, sans doublon ; une seconde actualisation est vide ;
- retour à 20 m : les barres en trop sont supprimées, avec demande de confirmation ;
- allongement à 49,5 m : le contreventement de la travée de rive passe de la travée 7 à la 8 ;
- changement du profil des poteaux : 18 modifications, 408 éléments intacts ;
- élément copié à la main : signalé comme doublon.

**Configuration** — clé mal orthographiée refusée et nommée, valeur d'énumération inconnue
refusée avec la liste des valeurs admises, hauteur en millimètres dans un fichier en mètres
arrêtée, systèmes prévus mais non générés annoncés comme tels, profil inconnu refusé avec les
familles disponibles.

## 5. Ce qui n'est pas validé

- **Rien dans Revit.** Familles, justifications, orientation réelle, performances : phase S2.
- Aucune vérification de résistance. Les profils restent des hypothèses.
