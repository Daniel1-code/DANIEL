"""Hangar métallique jumelé 2 x 20 m x 75 m — prédimensionnement et métrés.
Avant-projet : à vérifier par l'ingénieur (EN 1991 / EN 1993, charges locales)."""
import math, json

# --- Données du projet -------------------------------------------------------
B_TOT, N_NEF, L = 40.0, 2, 75.0          # largeur totale, nombre de nefs, longueur
S = B_TOT / N_NEF                         # portée d'une nef : 20 m
E = 6.25                                  # entraxe des portiques
H_POT, F = 5.5, 1.2                       # hauteur poteau, flèche de toiture
H_FAI = H_POT + F                         # hauteur au faîtage : 6.70 m
N_TRAV = round(L / E); N_PORT = N_TRAV + 1
L_RAMP = math.hypot(S / 2, F)             # longueur d'un versant
PENTE = F / (S / 2); ANGLE = math.degrees(math.atan(PENTE))

# --- Hypothèses de charges (kN/m²) — à adapter au site ------------------------
G_couv, G_pannes = 0.10, 0.12             # bac acier 0.75 mm + pannes
Q = 0.50                                  # entretien / neige forfaitaire
W = 0.60                                  # pression dynamique de vent (indicative)
q_elu = 1.35 * (G_couv + G_pannes) + 1.5 * Q
q_els = G_couv + G_pannes + Q

# Pannes IPE 120, portée 6.25 m, 9 lignes par versant
N_PANNES_VERSANT = 9
ent_p = L_RAMP / (N_PANNES_VERSANT - 1)
IPE120 = dict(I=318e4, Wpl=60.7e3, m=10.4)
q_p = q_elu * ent_p + 1.35 * IPE120['m'] * 9.81e-3
M_p = q_p * E**2 / 8
MRd_p = IPE120['Wpl'] * 235 / 1e6
fl_p = 5 * (q_els * ent_p) * (E*1e3)**4 / (384 * 210000 * IPE120['I'])

# Traverses IPE 400 + jarrets (moment au jarret ≈ wL²/10, approche conservatrice)
TRAV = dict(Wpl=1307e3, m=66.3)
w_t = q_elu * E
M_t = w_t * S**2 / 10
MRd_t = TRAV['Wpl'] * 235 / 1e6

# --- Métré acier (kg) ---------------------------------------------------------
m = {
  "Poteaux de rive IPE 450 (77.6 kg/m)":   2 * N_PORT * H_POT * 77.6,
  "Poteaux centraux HEA 260 (68.2 kg/m)":  1 * N_PORT * H_POT * 68.2,
  "Traverses IPE 400 (66.3 kg/m)":         N_PORT * 2 * N_NEF * L_RAMP * 66.3,
  "Pannes IPE 120 (10.4 kg/m)":            2 * N_NEF * N_PANNES_VERSANT * L * 10.4,
  "Lisses de bardage UAP 100 (10.5 kg/m)": 3 * 2 * (L + B_TOT) * 10.5,
  "Potelets de pignon HEA 180 (35.5 kg/m)": 2 * 8 * (H_POT + F/2) * 35.5,
  "Contreventements L 70x7 (7.38 kg/m)":   4 * 2 * 2 * N_NEF * math.hypot(E, S/2) * 7.38
                                           + 2 * 3 * 2 * math.hypot(E, H_POT) * 7.38,
}
acier = sum(m.values()) * 1.10            # +10 % jarrets, platines, boulonnerie
surface = B_TOT * L
out = dict(
  portee_nef=S, n_travees=N_TRAV, n_portiques=N_PORT, h_faitage=H_FAI,
  longueur_versant=round(L_RAMP, 3), pente_pct=round(PENTE*100, 1), angle_deg=round(ANGLE, 1),
  surface_m2=surface, volume_m3=round(surface*H_POT + L*N_NEF*S*F/2, 0),
  couverture_m2=round(2*N_NEF*L_RAMP*L, 0),
  bardage_m2=round(2*L*H_POT + 2*(B_TOT*H_POT + N_NEF*S*F/2), 0),
  pannes=dict(entraxe=round(ent_p, 2), M_Ed=round(M_p, 1), M_Rd=round(MRd_p, 1),
              taux=round(M_p/MRd_p, 2), fleche_mm=round(fl_p, 1), fleche_lim=round(E*1000/200, 1)),
  traverse=dict(w=round(w_t, 2), M_Ed=round(M_t, 1), M_Rd=round(MRd_t, 1), taux=round(M_t/MRd_t, 2)),
  q_elu=round(q_elu, 3), q_els=round(q_els, 3),
  metre={k: round(v) for k, v in m.items()},
  acier_total_kg=round(acier), ratio_kg_m2=round(acier/surface, 1),
  semelles=dict(rive=2*N_PORT, centre=N_PORT, potelets=16),
)
json.dump(out, open("resultats.json", "w"), indent=1, ensure_ascii=False)
print(json.dumps(out, indent=1, ensure_ascii=False))
