# STEEL-03 — Pieds de poteaux EN 1993-1-8 : articulé IPE 450 et encastré HEA 260

## 1. Énoncé

| Donnée | Pied articulé (cas A) | Pied encastré (cas B) |
|---|---|---|
| Profilé | IPE 450, S235 | HEA 260, S235 |
| Platine | 490 × 250 × 20 mm, S235 | 460 × 300 × 30 mm, S235 |
| Tiges | 2 M24 classe 4.6, entraxe 120 mm de part et d'autre de l'âme | 4 M30 classe 4.6, une rangée à 55 mm de chaque semelle, entraxe 160 mm |
| Cordons | a = 8 mm | a = 7 mm |
| Béton | C25/30, calage 30 mm, fondation inconnue (α = 1) | idem |
| Actions | (1) N = 500 kN, V = 60 kN ; (2) soulèvement N = −150 kN, V = 40 kN | N = 66,1 kN (compression), M = 101,4 kN·m |

Coefficients : γ_M0 = 1,00, γ_M2 = 1,25 (NF EN 1993-1-8/NA) ; γ_c = 1,5, α_cc = 1 (NF EN 1992-1-1/NA).

## 2. Calcul manuel

### 2.1 Cas A — compression, 6.2.5

```
f_jd  = β_j α f_cd = 2/3 × 1 × 25/1,5          = 11,11 MPa
c     = t_p √(f_y / (3 f_jd γ_M0)) = 20 × 2,656 = 53,1 mm
Semelle : x de 225 − 14,6 − 53,1 = 157,3 à min(225 + 53,1 ; 245) = 245 → 87,7 mm
          y : 190 + 2 × 53,1 = 296 > 250 → limité à la platine, 250 mm  → 21 930 mm²
Âme     : 2 × 157,3 = 314,6 mm × (9,4 + 2 × 53,1) = 115,6 mm       → 36 370 mm²
A_eff   = 2 × 21 930 + 36 370                    = 80 230 mm²
N_j,Rd  = 11,11 × 80 230                         = 891 kN   → taux 500 / 891 = 0,56
```

### 2.2 Cas A — soulèvement, 6.2.6.11 et tableau 6.2

```
m     = 120/2 − 9,4/2 − 0,8 × 8 √2               = 46,25 mm
e     = 250/2 − 120/2                            = 65 mm
l_eff : 2π m = 290,6 ; 4 m + 1,25 e = 266,25      → l_eff,1 = 266,25 mm
F_t,Rd = 0,9 × 400 × 353 / 1,25                  = 101,7 kN par tige
L_b   = 8 d + calage + t_p + rondelle + ½ écrou  = 192 + 30 + 20 + 4,8 + 9,6 = 256 mm
L_b*  = 8,8 m³ A_s n_b / (l_eff,1 t_p³)          = 144 mm < L_b → pas d'effet de levier
M_pl  = 0,25 × 266,25 × 20² × 235                = 6,26 kN·m
F_T,1-2,Rd = 2 M_pl / m                          = 270,6 kN
F_T,3,Rd   = 2 × 101,7                           = 203,3 kN  → gouverne
Âme tendue : 266,25 × 9,4 × 235                  = 588 kN
                                                 → taux 150 / 203,3 = 0,74
```

### 2.3 Cas A — glissement, 6.2.2

```
F_2,vb,Rd = α_bc f_ub A_s / γ_M2, α_bc = 0,44 − 0,0003 × 240 = 0,368
          = 0,368 × 400 × 353 / 1,25             = 41,6 kN par tige
F_1,vb,Rd (pression diamétrale, k_1 = 2,5, α_b = 1) = 345,6 kN
Soulèvement (pas de frottement) : V_Rd = 2 × 41,6 = 83,1 kN → taux 40 / 83,1 = 0,48
Compression 500 kN : V_Rd = 0,2 × 500 + 83,1    = 183,1 kN
```

### 2.4 Cas A — scellement, EN 1992-1-1 8.4

```
f_ctd   = 0,7 × 0,30 × 25^(2/3) / 1,5            = 1,20 MPa
f_bd    = 2,25 × 1,20                            = 2,69 MPa
σ_sd    = 75 000 / 353                           = 212,5 MPa
l_b,rqd = (24/4) × 212,5 / 2,69                  = 473 mm → scellement retenu 500 mm
```

### 2.5 Cas B — flexion composée, tableau 6.7

```
Côté tendu, rangée en débord, tableau 6.6 :
  m_x = 55 − 0,8 × 7 √2 = 47,1 mm ; e_x = 50 ; e = 70 ; w = 160 ; b_p = 300
  l_eff = min(2π m_x ; π m_x + w ; π m_x + 2e ; 4 m_x + 1,25 e_x ; e + 2 m_x + 0,625 e_x ;
              0,5 b_p ; 0,5 w + 2 m_x + 0,625 e_x) = 0,5 b_p = 150 mm
  F_T,1-2 = 2 × 0,25 × 150 × 30² × 235 / 47,1     = 336,9 kN
  F_T,3   = 2 × 0,9 × 400 × 561 / 1,25            = 323,1 kN → F_T,l,Rd = 323,1 kN
Côté comprimé : c = 30 √(235 / 33,3) = 79,7 mm
  aire sous la semelle (204,7 − 32,8) × 300      = 51 570 mm² → F_C,pl = 573 kN
  semelle du poteau M_c,Rd / (h − t_f) = 216 / 0,2375 = 910 kN → F_C,r,Rd = 573 kN
Bras : z_T = 125 + 55 = 180 mm ; z_C = (250 − 12,5)/2 = 118,75 mm ; z = 298,75 mm
Effort dans les tiges : F_l = (N z_C + M) / z = (−66,1 × 0,11875 + 101,4) / 0,29875 = 313,1 kN
Compression :           F_r = (N z_T − M) / z = −379,3 kN
Taux = max(313,1 / 323,1 ; 379,3 / 573) = 0,969 → M_j,Rd = 101,4 / 0,969 = 104,6 kN·m
```

## 3. Résultat moteur

| Grandeur | Moteur |
|---|---|
| f_jd / c / A_eff / N_j,Rd | 11,111 MPa / 53,10 mm / 80 221 mm² / 891,3 kN |
| m / l_eff,1 / L_b / L_b* | 46,25 / 266,25 / 256,4 / 144,3 mm |
| F_T,1-2 / F_T,3 (cas A) | 270,6 / 203,3 kN |
| n F_vb,Rd | 83,14 kN |
| l_b,rqd | 473 mm, scellement 500 mm |
| Cas B : l_eff, F_T,l,Rd, M_j,Rd | 150 mm, 323,1 kN, 104,6 kN·m (taux 0,969) |

## 4. Comparaison

Tous les écarts sont inférieurs à 0,1 %, et dus aux arrondis du calcul manuel. L'aire
efficace vaut 80 230 mm² à la main contre 80 221 mm² dans le moteur, parce que c a été
arrondi à 53,1 mm.

## 5. Conclusion

**Validé.** Ce qui reste hors du périmètre est écrit dans la note de calcul :
- cône d'arrachement du béton et ferraillage de la fondation, selon l'EN 1992-4 ;
- tiges lisses à crosse : le scellement est calculé comme pour des tiges filetées
  assimilées à des barres HA ;
- bêche de cisaillement : non dimensionnée. Le moteur signale le glissement quand le
  frottement et les tiges ne suffisent pas.

Tests : `ColumnBaseTests`.
