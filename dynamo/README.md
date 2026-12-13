# Scripts Dynamo

## MiniBarrage_H8_L30.dyn — mini-barrage hydroélectrique (avant-projet)

Graphe Dynamo 3.x (Revit 2026, moteur CPython3). Il modélise un barrage poids en béton
en DirectShapes (catégorie *Modèles génériques*) et vérifie sa stabilité.

**Ouvrir :** Revit 2026 → *Gérer* → *Dynamo* → *Fichier* → *Ouvrir* → `MiniBarrage_H8_L30.dyn`,
puis *Exécuter*. Relancer le graphe remplace le modèle qu'il a créé précédemment ; les autres
éléments ne sont pas touchés.

| Entrée | Défaut |
|---|---|
| Hauteur H | 8,0 m |
| Longueur de crête L | 30,0 m |
| Largeur de crête b | 3,0 m |
| Largeur de l'évacuateur | 6,0 m |
| Abaissement du seuil sous la crête | 1,5 m |
| Débit turbiné Q | 1,0 m³/s |
| Cote de fondation Z0 | 0,0 m |

Éléments créés : deux plots non déversants, un plot évacuateur, un parafouille, les
garde-corps de crête, une passerelle, un bassin de dissipation avec ses bajoyers, la prise
d'eau, une conduite forcée DN1000, la centrale (radier, murs, toiture, turbine, alternateur),
le canal de fuite et la retenue à la cote normale.

Hypothèses du calcul (profil non déversant, par mètre linéaire) :

- fruits : 0,05 à l'amont, 0,75 à l'aval ;
- poids volumiques : béton 24 kN/m³, eau 10 kN/m³ ;
- frottement béton/rocher : φ = 35°, sans cohésion ;
- sous-pression triangulaire pleine, sans drainage ;
- revanche de 0,5 m ;
- seuil de type Creager (C = 2,1) ;
- rendement du groupe : 0,80.

Résultats pour les valeurs par défaut :

| Retenue | Glissement | Renversement | Tiers central |
|---|---|---|---|
| RN (6,5 m) | 2,97 | 2,98 | OK |
| PHE (7,5 m) | 2,12 | 2,44 | OK |

- Évacuateur : environ 12,6 m³/s.
- Puissance : environ 48 kW pour 1 m³/s.

> ⚠️ Avant-projet. Il ne remplace ni l'étude géotechnique, ni l'hydrologie (crue de projet),
> ni la vérification sismique. À faire valider par l'ingénieur responsable.

Le code Python se trouve dans `src/mini_barrage.py`. Après l'avoir modifié, régénérer le
`.dyn` avec :

```bash
python dynamo/build_mini_barrage_dyn.py
```
