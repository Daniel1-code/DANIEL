# STEEL-07 — Structure secondaire : lisses, potelets, poutre au vent, palées, sablières

## 1. Énoncé

Hangar par défaut : portée 20 m, 5 travées de 6 m, poteaux de 6 m, pente 10°, S235.
q_p = 0,60 kN/m² ; c_pe = +0,7 (D) et −0,3 (E) ; c_pi = +0,2 / −0,3.

| Élément | Données |
|---|---|
| Lisses | IPE 120, portée 6 m, entraxe 6 000 / 3 = 2 000 mm |
| Potelets | 3 potelets, entraxe 20 000 / 4 = 5 000 mm, hauteurs 6,88 / 7,76 / 6,88 m |
| Poutre au vent | travée de rive, 2 panneaux par versant (largeur 3 × 1 692 = 5 077 mm) |
| Palée de long-pan | travée de rive, 6 × 6 m |
| Ronds | M20, S235 fileté |
| Sablière | IPE 160, longueur 6 m |

Coefficients : γ_Q = 1,5, γ_G = 1,35, γ_M0 = γ_M1 = 1,00, γ_M2 = 1,25.

## 2. Calcul manuel

### 2.1 Vent sur parois

```
Pression   : (0,7 − (−0,3)) × 0,60 = 0,60 kN/m²
Dépression : (−0,3 − 0,2) × 0,60    = −0,30 kN/m²
```

### 2.2 Lisse IPE 120 (I_y = 317,8 cm⁴, W_pl,y = 60,7 cm³)

```
q_Ed = 1,5 × 0,60 × 2,0 = 1,80 kN/m ; M_Ed = 1,80 × 6² / 8 = 8,10 kN·m ≤ 14,3 kN·m
Flèche : 5 × 1,20 × 6 000⁴ / (384 × 210 000 × 317,8 × 10⁴) = 30,3 mm ≤ 6 000 / 150 = 40 mm
```

### 2.3 Potelet au faîtage

```
H = 6 000 + 10 000 × tan 10° = 7 763 mm
q_Ed = 1,5 × 0,60 × 5,0 = 4,50 kN/m ; M_Ed = 4,50 × 7,763² / 8 = 33,9 kN·m
```

L'IPE 200 passe en pression (semelle extérieure tenue par les lisses de pignon). En
dépression, la semelle intérieure est libre sur 7,76 m et l'IPE 200 déverse (taux 1,02).
L'optimiseur retient l'IPE 220.

### 2.4 Poutre au vent et palée

```
Réactions de tête : 1,5 × 0,60 × 5,0 × H / 2 = 2,25 H
                  = 15,48 / 17,47 / 15,48 kN
Effort tranchant à la rive : (15,48 + 17,47 + 15,48) / 2   = 24,22 kN
Diagonale de toiture : tan φ = 5 077 / 6 000 → φ = 40,2°
                       N = 24,22 / cos 40,2°                = 31,72 kN
Poteau d'angle : 1,5 × 0,60 × 2,5 × 6,0 / 2                 = 6,75 kN
Tête de palée : 24,22 + 6,75                                = 30,97 kN
Diagonale de palée (45°) : 30,97 × √2                       = 43,79 kN
```

### 2.5 Stabilisation des traverses (EN 1993-1-1 5.3.3)

Plus grand moment de traverse (IPE 360, ELU) : 170,11 kN·m.

```
N_Ed = 170,11 / (0,360 − 0,0127)                           = 489,8 kN par traverse
m = ⌈6 portiques / 2 poutres au vent⌉                        = 3
L = 2 × 10 154,3                                           = 20 308,5 mm
α_m = √(0,5 (1 + 1/3)) = 0,816 ; e_0 = 0,816 × L / 500     = 33,16 mm
δ_q = L / 2 500                                            = 8,12 mm (poutre au vent raide)
q_d = 3 × 489,8 × 8 × (33,16 + 8,12) / L²                  = 1,177 kN/m
Effort tranchant d'about : 1,177 × 20,31 / 2               = 11,95 kN
```

Cumulé au vent sur pignon (prudent) :

```
V = 24,22 + 11,95 = 36,17 kN → diagonale de toiture 36,17 / cos 40,2° = 47,4 kN
Tête de palée : 36,17 + 6,75 = 42,92 kN → diagonale de palée 42,92 × √2 = 60,7 kN
```

### 2.6 Ronds

```
M20 : A f_y = 314,2 × 235 = 73,8 kN ; 0,9 A_s f_u / γ_M2 = 0,9 × 245 × 360 / 1,25 = 63,5 kN
      sans 5.3.3 : 43,79 / 63,5 = 0,69 ; avec 5.3.3 : 60,7 / 63,5 = 0,96
M16 : 0,9 × 157 × 360 / 1,25 = 40,7 kN < 60,7 kN → l'optimiseur garde le M20
```

### 2.7 Sablière

Sans 5.3.3, compression 30,97 kN : l'IPE 160 passe (N_b,z,Rd = 35,8 kN, interaction 6.62 = 0,95).
Avec 5.3.3, compression 42,92 kN : l'optimiseur retient l'IPE 180 (taux 0,89).

## 3. Comparaison

Le moteur retrouve toutes les valeurs ci-dessus (tests `HangarSecondaryTests`).

## 4. Conclusion

**Validé.** Hypothèses, écrites dans la note de calcul :
- c_pe des long-pans utilisés aussi pour le pignon et pour les lisses, à confirmer selon
  l'EN 1991-1-4 (zones A et B en dépression non traitées) ;
- lisses et potelets isostatiques ; poids propre des lisses repris par des suspentes ;
- tête de potelet glissante, sans charge de toiture ;
- diagonales croisées en traction seule, rond fileté ;
- flèche L/150 sous vent, réglable, à confirmer selon les DPM et le bardage ;
- tout le vent sur pignon passe par une seule travée contreventée (prudent).

- stabilisation 5.3.3 avec le plus grand moment de traverse, δ_q = L/2500, cumulée au vent.

Non couvert : vent longitudinal par frottement, flèche réelle de la poutre au vent,
assemblages des ronds et des potelets.
