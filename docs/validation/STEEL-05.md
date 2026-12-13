# STEEL-05 — Faîtage boulonné : traverses IPE 360, deux platines d'about

## 1. Énoncé

| Donnée | Valeur |
|---|---|
| Traverses | IPE 360 : h = 360, b = 170, t_w = 8, t_f = 12,7, r = 18 mm ; pente 10° ; S235 |
| Jarret de faîtage | aucun (d_h = 0) |
| Platines | 2 × 461 × 170 × 15 mm, S235 ; débord inférieur E = 80 mm, débord supérieur 15 mm |
| Boulons | 6 M20 classe 8.8, entraxe w = 90 mm ; rangées à y = 35 / 138 / 387 mm du **bas** de la platine |
| Cordons | semelles a = 9 mm, âme a = 5 mm |

Coefficients : γ_M0 = γ_M1 = 1,00, γ_M2 = 1,25 (NF EN 1993-1-8/NA).

Les deux platines sont identiques. Une rangée est donc limitée par **une** platine, par ses
boulons et par l'âme de la traverse tendue. Il n'y a ni poteau ni panneau d'âme : la
compression n'est limitée que par la semelle comprimée de la traverse (6.2.6.7).

## 2. Calcul manuel

### 2.1 Géométrie de la coupe verticale

```
h_r / cos 10°  = 365,55 mm ; t_f' = 12,7 / cos 10° = 12,90 mm
Semelle inf. (tendue sous gravité) : y = 80 à 92,90 mm (centre 86,45)
Semelle sup. (comprimée)           : y = 432,65 à 445,55 mm (centre 439,10)
Hauteur de platine                 : 80 + 365,55 + 15 = 460,55 mm
Bras (gravité)     : 439,10 − 35 = 404,10 ; − 138 = 301,10 ; − 387 = 52,10 mm
Bras (moment inv.) : 387 − 86,45 = 300,55 ; 138 − 86,45 = 51,55 mm
```

### 2.2 Données communes

```
F_t,Rd = 0,9 × 800 × 245 / 1,25          = 141,12 kN ; B_p,Rd = 263 kN (ne gouverne pas)
a_w   = ⌈8 × 235 / (2 × 207,8)⌉          = 5 mm (âme à pleine résistance)
m     = (90 − 8)/2 − 0,8 × 5 √2          = 35,34 mm ; e = (170 − 90)/2 = 40 mm
Débord : m_x = 45 − 0,8 × 9 √2 = 34,82 mm ; e_x = 35 mm
```

### 2.3 Rangées (bas tendu)

```
Rangée 1 (débord) : l_eff = min(189,4 ; 85) = 85 mm
  M_pl = 0,25 × 85 × 15² × 235 = 1,124 kN·m
  Mode 1 = 4 M_pl / m_x = 129,1 kN  ← gouverne                     F_t1,Rd = 129,1 kN

Rangée 2 (voisine de la semelle tendue) :
  l_eff,cp = 2π m = 222,1 ; l_eff,nc = max(4,45 m ; 4m + 1,25e) = 191,4 mm
  M_pl = 2,530 kN·m ; Mode 1 = 286,3 kN
  Mode 2 = (5,059 + 40 × 282,24 × 10⁻³) / 75,34 = 217,0 kN  ← gouverne
  Âme tendue : 191,4 × 8 × 235 = 359,8 kN                         F_t2,Rd = 217,0 kN

Rangée 3 (voisine de la semelle comprimée) : même tronçon       F_t3,Rd = 217,0 kN
```

Les groupes contenant la rangée de débord sont exclus (la semelle les sépare) ; le groupe
2-3 ne gouverne pas.

### 2.4 Compression et moment

```
W_pl (coupe verticale, sans congés) = 2 × 170 × 12,90 × 352,65 / 2 + 8 × 339,76² / 4
                                     = 773 130 + 230 875 = 1 004 005 mm³
F_c,Rd = 1 004 005 × 235 / 352,65   = 669,0 kN
Σ F_t  = 129,1 + 217,0 + 217,0      = 563,1 kN < 669,0 kN : pas de réduction
1,9 F_t,Rd = 268 kN > F_tr : pas de distribution triangulaire

M_j,Rd (bas tendu)   = 129,1 × 0,4041 + 217,0 × 0,3011 + 217,0 × 0,0521 = 128,8 kN·m
M_j,Rd (moment inv.) = 217,0 × (0,3006 + 0,0516)                        = 76,4 kN·m
```

### 2.5 Cordons des semelles (pleine résistance)

```
f_vw,d = 360 / √3 / (0,8 × 1,25) = 207,8 MPa
170 × 12,7 × 235 / (2 × 170 − 8 − 2 × 18) = 1 714 N/mm ≤ 207,8 × 9 = 1 871 N/mm  (0,92)
```

## 3. Résultat moteur

| Grandeur | Moteur |
|---|---|
| Rangées (y) | 35 / 138 / 387 mm |
| F_t1 / F_t2 / F_t3 | 129,1 / 217,0 / 217,0 kN |
| F_c,Rd | 669,0 kN |
| M_j,Rd (bas tendu) | 128,8 kN·m |
| M_j,Rd (moment inverse) | 76,4 kN·m |

## 4. Comparaison

Le moteur retrouve le calcul manuel à 0,1 kN et 0,1 kN·m près. Un jarret de faîtage de
200 mm porte M_j,Rd à 198 kN·m (test `Apex_haunch_increases_the_moment_resistance`).

## 5. Conclusion

**Validé.** Ces hypothèses sont prudentes et sont écrites dans la note de calcul :
- α = 4,45 (borne inférieure de la figure 6.11) pour les rangées voisines d'une semelle.
- W_pl de la coupe verticale sans les congés de raccordement.
- Interaction M + N (6.2.7.1(3)) au-delà de 5 % de N_pl, avec N_j,Rd pris égal à 2 F_c,Rd
  en compression ou à la somme des rangées en traction.

Ce qui n'est pas couvert :
- les boulons précontraints ;
- la valeur exacte de α par la figure 6.11 ;
- la vérification de la traverse le long du jarret de faîtage.

Tests : `ApexJointTests`.
