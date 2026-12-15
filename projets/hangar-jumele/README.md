# Hangar métallique jumelé — 2 × 20 m × 75 m

Avant-projet de charpente métallique : deux nefs accolées de 20 m (largeur totale 40 m),
longueur 75 m, 13 portiques à 6,25 m d'entraxe, poteaux de 5,50 m, flèche de toiture 1,20 m
(faîtage à 6,70 m, pente 12 %).

![Rendu extérieur](img/rendu-exterieur.jpg)

## Contenu

| Fichier | Rôle |
|---|---|
| `index.html` | Dossier complet (rendus, plans, descriptif, prédimensionnement, métré) |
| `img/coupe-transversale.svg` | Coupe transversale cotée du portique courant |
| `img/plan-implantation.svg` | Plan des files, axes, poteaux, potelets et semelles |
| `img/elevation-pignon.svg` | Élévation pignon avec les portes |
| `img/elevation-long-pan.svg` | Élévation long-pan (sans ouverture) avec palées de stabilité |
| `img/rendu-exterieur.jpg`, `img/rendu-ossature.jpg` | Images 3D (Three.js) |
| `calc.py` → `resultats.json` | Prédimensionnement simplifié et métré acier |
| `plans.py` | Génération des plans SVG |
| `scene3d.html` | Scène 3D (`?mode=ext` ou `?mode=cut`) |

## Synthèse

| | |
|---|---|
| Surface couverte | 3 000 m² |
| Poteaux de rive | IPE 450 |
| Poteau central commun | HEA 260 |
| Traverses | IPE 400 + jarrets 2,50 m (taux ≈ 0,85) |
| Pannes | IPE 120, 9 lignes par versant (taux 0,50, flèche 27 mm < L/200) |
| Lisses | UAP 100 |
| Potelets de pignon | HEA 180, 8 par pignon |
| Contreventement | L 70×7 en croix — palées travées 1, 7, 12 ; poutres au vent travées 1, 12 |
| Acier total | ≈ 102 t (34 kg/m²) |
| Portes | Pignons uniquement : 4 portes sectionnelles 6,00 × 4,50 m + 2 portes piétonnes |
| Fondations | 55 semelles isolées BA |

Régénérer : `python3 calc.py && python3 plans.py`.

> ⚠️ Prédimensionnement indicatif (charges 0,22 kN/m² + 0,50 kN/m², S235). Vent, neige du site,
> combinaisons dissymétriques, instabilités, assemblages et fondations sont à justifier par un
> bureau d'études selon les Eurocodes 1 et 3.
