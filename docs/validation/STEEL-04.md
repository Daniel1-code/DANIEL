# STEEL-04 — Jarret boulonné : poteau IPE 450, traverse IPE 360, platine d'about

## 1. Énoncé

| Donnée | Valeur |
|---|---|
| Poteau | IPE 450 : h = 450, b = 190, t_w = 9,4, t_f = 14,6, r = 21 mm ; A_vc = 5 085 mm² |
| Traverse | IPE 360 : h = 360, b = 170, t_w = 8, t_f = 12,7, r = 18 mm ; pente 10° |
| Jarret | découpé dans un IPE 360, hauteur verticale ajoutée au nu du poteau d_h = 360 mm |
| Platine | 826 × 170 × 15 mm, S235 ; débord supérieur E = 80 mm, débord inférieur 20 mm |
| Boulons | 6 M20 classe 8.8, entraxe w = 90 mm ; rangées à y = 35 / 138 / 747 mm du haut de la platine |
| Cordons | semelles a = 9 mm, âme a = 4 mm |
| Raidisseurs | un raidisseur de compression dans le poteau, au droit de la semelle du jarret |

Coefficients : γ_M0 = γ_M1 = 1,00, γ_M2 = 1,25 (NF EN 1993-1-8/NA). Assemblage unilatéral, β = 1.

## 2. Calcul manuel

### 2.1 Géométrie au nu du poteau

```
h_r / cos 10°  = 365,55 mm ; t_f / cos 10° = 12,90 mm
D              = 365,55 + 360 = 725,55 mm
Semelle sup.   : y = 80 à 92,9 mm (centre 86,45)
Semelle jarret : centre y = 80 + 725,55 − 6,35 = 799,2 mm   ← centre de compression
Bras h_r       : 799,2 − 35 = 764,2 ; 799,2 − 138 = 661,2 ; 799,2 − 747 = 52,2 mm
```

### 2.2 Données communes

```
F_t,Rd   = 0,9 × 800 × 245 / 1,25        = 141,1 kN par boulon
B_p,Rd   = 0,6 π d_m t_p f_u / γ_M2       = 263 kN (platine), 256 kN (poteau) > F_t,Rd
Poteau   : m = (90 − 9,4)/2 − 0,8 × 21 = 23,5 mm ; e = (190 − 90)/2 = 50 mm
Platine  : m = (90 − 8)/2 − 0,8 × 4 √2 = 36,48 mm ; e = (170 − 90)/2 = 40 mm
```

### 2.3 Rangée 1 — débord, tableau 6.6

```
m_x = 80 − 35 − 0,8 × 9 √2 = 34,82 mm ; e_x = 35 mm
l_eff,cp = min(2π m_x ; π m_x + w ; π m_x + 2e)                    = 189,4 mm
l_eff,nc = min(4 m_x + 1,25 e_x ; e + 2 m_x + 0,625 e_x ; 0,5 b_p ;
               0,5 w + 2 m_x + 0,625 e_x)                          = 0,5 b_p = 85 mm
M_pl     = 0,25 × 85 × 15² × 235                                   = 1,124 kN·m
Mode 1   : 4 M_pl / m_x                                            = 129,1 kN  ← gouverne
Mode 2   : (2 M_pl + 35 × 2 × 141,1) / (34,82 + 35)                = 173,7 kN
Semelle du poteau (rangée d'extrémité, e_1 = 35) : l_eff = 113,25 mm → 210,4 kN
Âme du poteau tendue (ω = 0,973)                                   = 243,3 kN
                                                         F_t1,Rd = 129,1 kN
```

### 2.4 Rangée 2 — sous la semelle tendue

```
Platine, rangée voisine d'une semelle : l_eff,cp = 2π m = 229,2 ;
  l_eff,nc = max(α m ; 4m + 1,25 e) = max(4,45 × 36,48 ; 195,9) = 195,9 mm
  M_pl = 0,25 × 195,9 × 225 × 235 = 2,590 kN·m
  Mode 1 = 284,0 kN ; Mode 2 = (5,179 + 40 × 282,2 × 10⁻³) / 76,48 = 215,3 kN  ← gouverne
Semelle du poteau, rangée seule : 230,9 kN ; âme du poteau tendue : 311,4 kN
Groupe 1 + 2 dans la semelle du poteau :
  l_eff,nc = 86,5 + 129,75 = 216,25 mm → 416,0 kN − 129,1 = 286,9 kN
  âme tendue du groupe : 434,7 − 129,1 = 305,6 kN
                                                         F_t2,Rd = 215,3 kN
```

### 2.5 Rangée 3 — au-dessus du jarret

```
Platine : entre la semelle intermédiaire et la semelle du jarret → même calcul que la
          rangée 2                                                 = 215,3 kN
Poteau  : voisine du raidisseur de compression → l_eff,nc = max(4,45 m ; 4m + 1,25e) = 156,5 mm
          → 230,9 kN ; les groupes 2 + 3 et 1 + 2 + 3 ne gouvernent pas
                                                         F_t3,Rd = 215,3 kN
```

### 2.6 Compression et moment résistant

```
Σ F_t = 129,1 + 215,3 + 215,3 = 559,7 kN
Panneau d'âme : V_wp,Rd = 0,9 × 235 × 5 085 / √3 = 620,9 kN > 559,7 kN → pas de réduction
Aucune rangée ne dépasse 1,9 F_t,Rd = 268 kN → pas de distribution triangulaire
M_j,Rd = 129,1 × 0,7642 + 215,3 × 0,6612 + 215,3 × 0,0522 = 98,6 + 142,4 + 11,2 = 252,3 kN·m
```

## 3. Résultat moteur

| Grandeur | Moteur |
|---|---|
| Rangées (y) | 35 / 138 / 747 mm |
| F_t1 / F_t2 / F_t3 | 129,1 / 215,3 / 215,3 kN |
| Composante qui gouverne la rangée 1 | platine en flexion (débord) |
| V_wp,Rd | 620,9 kN |
| M_j,Rd (haut tendu) | 252,3 kN·m |

## 4. Comparaison

Le moteur retrouve le calcul manuel à 0,1 kN et 0,1 kN·m près. Le test
`Compression_limit_reduces_the_lowest_row_first` vérifie un poteau HEA 260 : son panneau
d'âme, limité à 351 kN, fait baisser la rangée la plus basse en premier, comme le demande
6.2.7.2(7).

## 5. Conclusion

**Validé.** Ces hypothèses sont prudentes et sont écrites dans la note de calcul :
- α = 4,45 (borne inférieure de la figure 6.11) pour les rangées voisines d'une semelle ou
  d'un raidisseur. Le résultat n'est jamais inférieur à celui d'une rangée non raidie.
- Le moment est pris au nœud du portique, et non au nu du poteau.
- Pour le panneau d'âme en cisaillement, β = 1, sans raidisseur diagonal.

Ce qui n'est pas couvert :
- la vérification de la traverse le long du jarret ;
- les boulons précontraints ;
- la valeur exacte de α par la figure 6.11.

Tests : `EavesJointTests`.
