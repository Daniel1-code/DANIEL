# STEEL-06 — Échantignolle : panne IPE 120 sur traverse IPE 360

## 1. Énoncé

| Donnée | Valeur |
|---|---|
| Panne | IPE 120 : h = 120, b = 64, t_w = 4,4, t_f = 6,3, r = 7 mm ; S235 |
| Traverse | IPE 360 (b = 170 mm), pente 10° |
| Plat | 65 × 110 × 8 mm, S235, soudé sur la traverse par 2 cordons a = 4 mm |
| Fourrure | (64 − 4,4)/2 = 29,8 mm, entre l'âme de la panne et le plat |
| Boulons | 2 M12 classe 8.8 (un par panne), à z = 39 mm du dessus de la traverse, à ±30 mm du milieu |
| Sollicitations (ELU) | soulèvement 10 kN perpendiculaire au versant, 3 kN parallèle au versant |

Coefficients : γ_M0 = 1,00, γ_M2 = 1,25 (NF EN 1993-1-8/NA).

**Modèle.** La composante descendante perpendiculaire au versant passe par contact de la
panne sur la traverse. Le soulèvement cisaille les boulons. La composante de versant est
prise, de façon prudente, en traction des boulons (échantignolle éventuellement côté amont)
et en flexion du plat, avec un bras égal à la hauteur des boulons.

## 2. Calcul manuel

### 2.1 Proportions

```
d_0 = 14 mm ; e = ⌈1,5 d_0⌉₅ = 25 mm
Boulons : x = ±(10/2 + 25) = ±30 mm ; b = 2 (30 + 25) = 110 mm
Bas de fourrure : t_f + r = 13,3 mm ; z = ⌈13,3 + 25⌉ = 39 mm ; h = ⌈39 + 25⌉₅ = 65 mm
```

### 2.2 Boulons

```
β_p = 9 d / (8 d + 3 t_p) = 108 / (96 + 89,4)             = 0,5825   (3.6.1(12))
F_v,Rd = 0,6 × 800 × 84,3 / 1,25 × 0,5825                 = 18,86 kN
F_t,Rd = 0,9 × 800 × 84,3 / 1,25                          = 48,56 kN ; B_p,Rd = 84,2 kN
F_v,Ed = 10 / 2 = 5,0 kN ; F_t,Ed = 3 / 2 = 1,5 kN
Cisaillement : 5,0 / 18,86                                = 0,265
Interaction  : 0,265 + 1,5 / (1,4 × 48,56)                = 0,287
```

### 2.3 Pression diamétrale (effort vers le haut)

```
Plat : e_1 = 65 − 39 = 26 → α_b = 26 / 42 = 0,619 ; k_1 = min(2,8 × 25/14 − 1,7 ; 2,5) = 2,5
       F_b,Rd = 2,5 × 0,619 × 360 × 12 × 8 / 1,25          = 42,8 kN
Âme de panne (pas de bord libre vers le bas) : α_b = 1 ; e_2 = 25 → k_1 = 2,5
       F_b,Rd = 2,5 × 1 × 360 × 12 × 4,4 / 1,25            = 38,0 kN  ← gouverne
5,0 / 38,0                                                 = 0,132
```

### 2.4 Plat et soudures

```
M_Ed = 3 000 × 39 = 0,117 kN·m ; M_pl,Rd = 110 × 8² × 235 / 4 = 0,414 kN·m
N_pl,Rd = 110 × 8 × 235 = 206,8 kN
M/M_pl + N/N_pl = 0,283 + 0,048                            = 0,331
L_w = 110 − 2 × 4 = 102 mm
F_M = 117 000 / ((8 + 4) × 102) = 95,6 ; F_N = 10 000 / 204 = 49,0 ; F_V = 3 000 / 204 = 14,7 N/mm
F_w,Ed = √(144,6² + 14,7²) = 145,4 N/mm ≤ 207,8 × 4 = 831,4 N/mm  (0,175)
```

## 3. Résultat moteur

| Vérification | Main | Moteur |
|---|---|---|
| Boulons au cisaillement | 0,265 | 0,265 |
| Interaction cisaillement + traction | 0,287 | 0,287 |
| Pression diamétrale | 0,132 | 0,132 |
| Plat en flexion | 0,331 | 0,331 |
| Cordons | 0,175 | 0,175 |

Dans le hangar par défaut (20 × 30 m, pannes IPE 120 à 1,69 m, travées de 6 m), les
réactions par traverse intermédiaire sont 9,50 kN / 1,68 kN (gravité) et −4,21 kN / 0,55 kN
(soulèvement), vérifiées dans `Hangar_designs_its_purlin_cleat`.

## 4. Conclusion

**Validé.** Hypothèses prudentes, écrites dans la note de calcul :
- composante de versant en traction des boulons et en flexion du plat sur toute la hauteur
  des boulons ;
- couple des deux cordons avec le bras t + a.

Non couvert : écrasement local de l'âme de la panne au droit de l'appui (charges faibles),
pannes continues ou éclissées (réactions isostatiques ici).

Tests : `PurlinCleatTests`.
