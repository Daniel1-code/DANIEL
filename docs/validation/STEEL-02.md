# STEEL-02 — Hangar 20 × 30 m : efforts du portique et dimensionnement

## 1. Énoncé

| Donnée | Valeur |
|---|---|
| Géométrie | portée 20 m, 5 travées de 6 m, poteaux de 6 m, pente 10°, pieds articulés |
| Profilés initiaux | poteaux IPE 400, traverses IPE 360, pannes IPE 140, S235 |
| G | 0,25 kN/m² de couverture et pannes + poids propre des profilés |
| S | s_k = 0,45 kN/m², μ₁ = 0,8 |
| W | q_p = 0,60 kN/m² ; c_pe D = +0,7, E = −0,3, toiture −0,6 ; c_pi = +0,2 / −0,3 |

## 2. Calcul manuel

### 2.1 Réactions verticales — équilibre

```
Traverse   : longueur 10 / cos 10° = 10,154 m
G toiture  : 0,25 × 6 × 2 × 10,154                  = 30,46 kN
G profilés : 0,560 × 20,31 + 0,650 × 2 × 6          = 19,17 kN   (IPE 360 : 57,1 kg/m, IPE 400 : 66,3 kg/m)
V_G        = (30,46 + 19,17) / 2                    = 24,8 kN par pied
V_S        = 0,8 × 0,45 × 6 × 20 / 2                = 21,6 kN par pied
```

### 2.2 Poussée sous neige — méthode des forces

Inconnue hyperstatique : la poussée H. Structure isostatique de référence : appui double
à gauche, appui simple à droite. Déformations d'effort normal négligées.

```
H = ∫ M₀ y ds / EI  /  ∫ y² ds / EI
  avec M₀ = V x − q x²/2 dans les traverses, y = hauteur du point courant,
  q = 0,8 × 0,45 × 6 = 2,16 kN/m en projection horizontale,
  I_poteau = 23 130 cm⁴, I_traverse = 16 270 cm⁴
H = 9,721 kN   (intégration numérique, 20 000 pas par barre)
```

Le solveur plan est par ailleurs confronté à trois solutions fermées (`FrameModel2DTests`) :
poutre bi-encastrée (qL²/12, qL²/24), flèche isostatique (5qL⁴/384EI), portique rectangulaire
articulé (Kleinlogel, M = qL² / [4 (2k + 3)]).

### 2.3 Stabilité du portique — 5.2.1(4)B

α_cr = (H_Ed / V_Ed)(h / δ_H,Ed) sous une force horizontale fictive, pour chaque combinaison.
α_cr ≥ 10 : analyse au premier ordre suffisante.

## 3. Résultat moteur

| Grandeur | Moteur |
|---|---|
| V_G / V_S par pied | 24,82 kN / 21,60 kN |
| H_S | 9,72 kN |
| α_cr (IPE 400 / IPE 360) | 18,0 |
| Vérification dimensionnante, IPE 400 | déversement de la semelle intérieure sur 6 m, taux 1,07 → **non conforme** |
| Optimisation | poteaux **IPE 450**, traverses **IPE 360**, pannes **IPE 120** |
| Taux après optimisation | poteaux 0,91 (éq. 6.62), traverses 0,99 (éq. 6.61), pannes 0,93 (flèche L/200) |
| α_cr après optimisation | 19,6 |
| ELS | faîtage 53 mm ≤ 100 mm ; tête de poteau 32 mm ≤ 40 mm |

## 4. Comparaison

| Grandeur | Manuel | Moteur | Écart |
|---|---|---|---|
| V_G | 24,8 kN | 24,82 kN | < 0,1 % |
| V_S | 21,6 kN | 21,60 kN | 0 % |
| H_S | 9,721 kN | 9,72 kN | < 0,1 % |

## 5. Conclusion

**Validé** pour les efforts et l'équilibre. Hypothèses à garder en tête, toutes reportées
dans la note de calcul :

- semelle intérieure des poteaux non maintenue par défaut (prudent) : un bracon à mi-hauteur
  se déclare dans la fenêtre et allège nettement les poteaux ;
- jarrets ignorés en raideur et en résistance (prudent) ;
- coefficients C1 = C_my = C_mLT = 1 (moment uniforme, prudent) ;
- amplification 1 / (1 − 1/α_cr) appliquée à tous les efforts quand 3 ≤ α_cr < 10 (prudent) ;
- vent transversal seulement : les contreventements ne sont pas encore dimensionnés.

Tests : `HangarTests`, `FrameModel2DTests`.
