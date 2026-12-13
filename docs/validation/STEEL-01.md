# STEEL-01 — Profilé IPE 300 en S235 : caractéristiques et vérifications EN 1993-1-1

## 1. Énoncé

| Donnée | Valeur |
|---|---|
| Profilé | IPE 300 : h = 300, b = 150, t_w = 7,1, t_f = 10,7, r = 15 mm |
| Acier | S235, t_f ≤ 40 mm → f_y = 235 MPa (EN 1993-1-1 tab. 3.1) |
| Annexe Nationale | NF EN 1993-1-1/NA : γ_M0 = γ_M1 = 1,00 |
| Cas a | N_Ed = 500 kN, L_cr,y = L_cr,z = 3,00 m |
| Cas b | M_y,Ed = 50 kN·m, L entre maintiens = 6,00 m, moment uniforme (C1 = 1), charge au centre de cisaillement |
| Cas c | N_Ed = 600 kN et M_y,Ed = 50 kN·m (section) |

## 2. Calcul manuel

### 2.1 Caractéristiques (congés compris)

Un congé = carré r × r moins un quart de disque : aire (1 − π/4) r² = 48,29 mm²,
centre de gravité à r (10 − 3π)/(12 − 3π) = 3,35 mm des deux faces.

```
A      = 2 × 150 × 10,7 + 278,6 × 7,1 + 4 × 48,29                = 5 381 mm²
I_y    = [150 × 300³ − 142,9 × 278,6³] / 12
         + 4 × 48,29 × (150 − 10,7 − 3,35)²                       = 8 356 cm⁴
W_pl,y = 150 × 10,7 × 289,3 + 7,1 × 278,6² / 4 + 4 × 48,29 × 135,95 = 628,4 cm³
A_v,z  = A − 2 b t_f + (t_w + 2r) t_f = 5 381 − 3 210 + 37,1 × 10,7 = 2 568 mm²
I_t    (El Darwish et Johnston, raccordements compris)            = 19,9 cm⁴
I_w    = I_z (h − t_f)² / 4 = 603,8 × 28,93² / 4                 = 126,3 × 10³ cm⁶
```

Tables du producteur : A = 53,81 cm², I_y = 8 356 cm⁴, W_pl,y = 628,4 cm³,
A_v,z = 25,68 cm², I_t = 20,12 cm⁴, I_w = 125,9 × 10³ cm⁶.

### 2.2 Résistances de section — 6.2

```
N_pl,Rd = 5 381 × 235            = 1 264,5 kN    (6.2.4)
M_pl,Rd = 628,4 × 10³ × 235       = 147,7 kN·m    (6.2.5)
V_pl,Rd = 2 568 × 235 / √3        = 348,4 kN      (6.2.6)
```

Classe en flexion simple (tab. 5.2) : âme c/t = 248,6 / 7,1 = 35,0 ≤ 72 ; semelle
c/t = 56,45 / 10,7 = 5,28 ≤ 9 → **classe 1**.

### 2.3 Cas a — flambement autour de z-z — 6.3.1

```
N_cr,z  = π² × 210 000 × 603,8 × 10⁴ / 3 000²   = 1 390 kN
λ̄_z     = √(1 264,5 / 1 390)                    = 0,954
courbe b (h/b = 2 > 1,2, t_f ≤ 40 mm, axe z-z) → α = 0,34
Φ       = 0,5 [1 + 0,34 (0,954 − 0,2) + 0,954²] = 1,083
χ_z     = 1 / (1,083 + √(1,083² − 0,954²))      = 0,627
N_b,z,Rd = 0,627 × 1 264,5                      = 792 kN   → taux 500 / 792 = 0,63
```

### 2.4 Cas b — déversement — 6.3.2.2 et annexe MB de la NF EN 1993-1-1/NA

```
π² E I_z / L²   = 347,6 kN
√[I_w/I_z + L² G I_t / (π² E I_z)] = √(20 934 + 46 416) = 259,5 mm
M_cr            = 347,6 × 259,5                          = 90,2 kN·m
λ̄_LT            = √(628,4 × 10³ × 235 / 90,2 × 10⁶)     = 1,280
courbe a (h/b = 2 ≤ 2, tab. 6.4, cas général) → α_LT = 0,21
Φ_LT            = 0,5 [1 + 0,21 × 1,080 + 1,637]         = 1,432
χ_LT            = 1 / (1,432 + √(1,432² − 1,637))        = 0,482
M_b,Rd          = 0,482 × 147,7                          = 71,2 kN·m
```

### 2.5 Cas c — flexion et effort normal — 6.2.9.1

```
n = 600 / 1 264,5 = 0,474 > 0,25 → réduction
a = (5 381 − 2 × 150 × 10,7) / 5 381 = 0,403
M_N,y,Rd = 147,7 × (1 − 0,474) / (1 − 0,5 × 0,403) = 97,3 kN·m
```

## 3. Résultat moteur

| Grandeur | Moteur |
|---|---|
| A / I_y / W_pl,y | 53,81 cm² / 8 356 cm⁴ / 628,4 cm³ |
| I_t / I_w | 19,92 cm⁴ / 126,3 × 10³ cm⁶ |
| N_pl,Rd / M_pl,Rd / V_pl,Rd | 1 264,6 kN / 147,66 kN·m / 348,4 kN |
| N_b,z,Rd | 792,4 kN (λ̄ = 0,954, χ = 0,627) |
| M_cr / M_b,Rd | 90,20 kN·m / 71,2 kN·m (λ̄_LT = 1,279, χ_LT = 0,482) |
| M_N,y,Rd | 97,2 kN·m |

## 4. Comparaison

| Grandeur | Manuel | Moteur | Écart |
|---|---|---|---|
| W_pl,y | 628,4 cm³ | 628,4 cm³ | 0 % |
| I_t | 20,12 cm³ (table) | 19,92 cm⁴ | −1,0 % (formule des raccordements) |
| N_b,z,Rd | 792 kN | 792,4 kN | < 0,1 % |
| M_b,Rd | 71,2 kN·m | 71,2 kN·m | 0 % |
| M_N,y,Rd | 97,3 kN·m | 97,2 kN·m | 0,1 % (arrondis) |

Les caractéristiques de IPE 200, IPE 600, HEA 200 et HEB 300 sont aussi confrontées aux
tables (`SectionCatalogTests`) : écarts inférieurs à 1 % pour A, I, W, A_v et à 3 % pour I_t.

## 5. Conclusion

**Validé.** Le déversement est traité par le cas général (6.3.2.2) avec λ̄_LT,0 = 0,2,
la méthode la plus prudente ; la méthode spécifique aux laminés (6.3.2.3) n'est pas employée.
Tests : `SectionCatalogTests`, `Ec3MemberTests`.
