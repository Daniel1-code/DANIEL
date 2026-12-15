"""Génère les plans SVG : coupe transversale, élévation long-pan, plan d'implantation."""
S, E, L, HP, F = 20.0, 6.25, 75.0, 5.5, 1.2
HF = HP + F
B = 2 * S
NP = 9  # pannes par versant
INK, RED, BLUE, GREY = "#1d2430", "#b3261e", "#1f5fa8", "#8a94a3"
FONT = "font-family='Helvetica,Arial,sans-serif'"

def dim_h(x1, x2, y, txt, k, off=0):
    """cote horizontale (coordonnées écran)"""
    return (f"<line x1='{x1}' y1='{y}' x2='{x2}' y2='{y}' stroke='{BLUE}' stroke-width='1'/>"
            f"<line x1='{x1}' y1='{y-6}' x2='{x1}' y2='{y+6}' stroke='{BLUE}'/><line x1='{x2}' y1='{y-6}' x2='{x2}' y2='{y+6}' stroke='{BLUE}'/>"
            f"<line x1='{x1-4}' y1='{y+4}' x2='{x1+4}' y2='{y-4}' stroke='{BLUE}' stroke-width='2'/><line x1='{x2-4}' y1='{y+4}' x2='{x2+4}' y2='{y-4}' stroke='{BLUE}' stroke-width='2'/>"
            f"<text x='{(x1+x2)/2}' y='{y-6+off}' {FONT} font-size='{k}' fill='{BLUE}' text-anchor='middle'>{txt}</text>")

def dim_v(x, y1, y2, txt, k):
    return (f"<line x1='{x}' y1='{y1}' x2='{x}' y2='{y2}' stroke='{BLUE}'/>"
            f"<line x1='{x-6}' y1='{y1}' x2='{x+6}' y2='{y1}' stroke='{BLUE}'/><line x1='{x-6}' y1='{y2}' x2='{x+6}' y2='{y2}' stroke='{BLUE}'/>"
            f"<line x1='{x-4}' y1='{y1+4}' x2='{x+4}' y2='{y1-4}' stroke='{BLUE}' stroke-width='2'/><line x1='{x-4}' y1='{y2+4}' x2='{x+4}' y2='{y2-4}' stroke='{BLUE}' stroke-width='2'/>"
            f"<text x='{x-8}' y='{(y1+y2)/2}' {FONT} font-size='{k}' fill='{BLUE}' text-anchor='middle' transform='rotate(-90 {x-8} {(y1+y2)/2})'>{txt}</text>")

def bubble(x, y, t):
    return (f"<circle cx='{x}' cy='{y}' r='14' fill='white' stroke='{INK}' stroke-width='1.4'/>"
            f"<text x='{x}' y='{y+5}' {FONT} font-size='14' font-weight='700' fill='{INK}' text-anchor='middle'>{t}</text>")

def frame(title, sub, w, h, body):
    return (f"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {w} {h}' width='{w}' height='{h}'>"
            f"<rect width='{w}' height='{h}' fill='#fbfaf7'/>"
            f"<text x='30' y='38' {FONT} font-size='20' font-weight='700' fill='{INK}'>{title}</text>"
            f"<text x='30' y='60' {FONT} font-size='13' fill='{GREY}'>{sub}</text>{body}</svg>")

# ---------------- COUPE TRANSVERSALE ----------------
k = 30; ox, oy = 120, 400                       # 1 m = 30 px
X = lambda x: ox + x * k; Y = lambda z: oy - z * k
b = []
b.append(f"<rect x='{X(-1.5)}' y='{oy}' width='{(B+3)*k}' height='70' fill='#e9e4da'/>")
b.append(f"<line x1='{X(-1.5)}' y1='{oy}' x2='{X(B+1.5)}' y2='{oy}' stroke='{INK}' stroke-width='2'/>")
for x in (0, S, B):
    b.append(f"<rect x='{X(x)-30}' y='{oy+16}' width='60' height='30' fill='#c9c2b4' stroke='{INK}'/>")
    b.append(f"<rect x='{X(x)-15}' y='{oy}' width='30' height='16' fill='#c9c2b4' stroke='{INK}'/>")
b.append(f"<rect x='{X(0)}' y='{oy-5}' width='{B*k}' height='5' fill='#bdb6a8'/>")
pts = [(0, HP), (S/2, HF), (S, HP), (1.5*S, HF), (B, HP)]
b.append(f"<polyline points='{' '.join(f'{X(x)},{Y(z)}' for x, z in pts)}' fill='none' stroke='{INK}' stroke-width='8' stroke-linejoin='miter'/>")
b.append(f"<polyline points='{' '.join(f'{X(x)},{Y(z)-7}' for x, z in pts)}' fill='none' stroke='{GREY}' stroke-width='3'/>")
jl, jh = 2.5, 0.55   # jarrets : longueur 2,50 m, hauteur 0,55 m
for x0, d in ((0, 1), (B, -1)):
    b.append(f"<polygon points='{X(x0)},{Y(HP)} {X(x0+d*jl)},{Y(HP+F*jl/(S/2))} {X(x0)},{Y(HP-jh)}' fill='{INK}'/>")
b.append(f"<polygon points='{X(S)},{Y(HP)} {X(S-jl)},{Y(HP+F*jl/(S/2))} {X(S)},{Y(HP-jh)} {X(S+jl)},{Y(HP+F*jl/(S/2))}' fill='{INK}'/>")
for x, w in ((0, 13), (S, 10), (B, 13)):
    b.append(f"<rect x='{X(x)-w/2}' y='{Y(HP)}' width='{w}' height='{HP*k}' fill='{INK}'/>")
    b.append(f"<rect x='{X(x)-20}' y='{oy-4}' width='40' height='4' fill='{RED}'/>")
for i0 in range(4):
    xa, xb = i0*S/2, (i0+1)*S/2
    za, zb = (HP, HF) if i0 % 2 == 0 else (HF, HP)
    for i in range(NP):
        t = i/(NP-1); px, pz = xa+(xb-xa)*t, za+(zb-za)*t
        b.append(f"<rect x='{X(px)-4}' y='{Y(pz)-16}' width='8' height='10' fill='{RED}'/>")
for x in (0, B):
    for z in (1.6, 3.2, 4.6):
        b.append(f"<rect x='{X(x)+(-16 if x==0 else 6)}' y='{Y(z)-5}' width='10' height='10' fill='{RED}'/>")
b.append(f"<path d='M{X(S)-14},{Y(HP)-3} v14 h28 v-14' fill='none' stroke='{BLUE}' stroke-width='3'/>")
b.append(f"<text x='{X(S)+12}' y='{Y(HP)+46}' {FONT} font-size='12' fill='{BLUE}'>chéneau central</text>")
lab = [(X(S*0.30), Y(HP-0.9), "Traverse IPE 400 + jarrets", "middle"), (X(S*1.70), Y(HP-0.9), "Traverse IPE 400 + jarrets", "middle"),
       (X(0)+16, Y(2.6), "Poteau IPE 450", "start"), (X(S)+12, Y(2.6), "Poteau HEA 260", "start"),
       (X(B)-16, Y(2.6), "Poteau IPE 450", "end"), (X(S/2), Y(HF)-30, f"Pannes IPE 120 (×{NP}/versant, e ≈ 1,26 m)", "middle"),
       (X(1.5*S), Y(HF)-30, "Couverture bac acier 75/100e", "middle")]
for lx, ly, t, anc in lab:
    b.append(f"<text x='{lx}' y='{ly}' {FONT} font-size='13' fill='{INK}' text-anchor='{anc}'>{t}</text>")
b.append(f"<text x='{X(S/2)}' y='{Y(2.0)}' {FONT} font-size='22' fill='{GREY}' text-anchor='middle'>NEF 1 — 20,00 m</text>")
b.append(f"<text x='{X(1.5*S)}' y='{Y(2.0)}' {FONT} font-size='22' fill='{GREY}' text-anchor='middle'>NEF 2 — 20,00 m</text>")
b.append(f"<text x='{X(S*0.78)}' y='{Y(HP+0.25)}' {FONT} font-size='12' fill='{RED}' transform='rotate(6.8 {X(S*0.78)} {Y(HP+0.25)})'>pente 12 % (6,8°)</text>")
b.append(dim_h(X(0), X(S), oy+95, "20,00", 14)); b.append(dim_h(X(S), X(B), oy+95, "20,00", 14))
b.append(dim_h(X(0), X(B), oy+130, "40,00 m — largeur totale", 14))
b.append(dim_v(X(-0.9), oy, Y(HP), "5,50 poteau", 13))
b.append(dim_v(X(B+1.3), Y(HP), Y(HF), "1,20", 13))
b.append(dim_v(X(B+2.6), oy, Y(HF), "6,70 faîtage", 13))
for x, t in ((0, "A"), (S, "B"), (B, "C")):
    b.append(f"<line x1='{X(x)}' y1='{Y(HF)-50}' x2='{X(x)}' y2='{Y(HF)-28}' stroke='{GREY}' stroke-dasharray='4 3'/>")
    b.append(bubble(X(x), Y(HF)-64, t))
b.append(f"<text x='{X(B)}' y='{oy+60}' {FONT} font-size='11' fill='{GREY}' text-anchor='end'>Semelles isolées BA + platines ancrées — cotes en mètres</text>")
open("img/coupe-transversale.svg", "w").write(frame("COUPE TRANSVERSALE A-A — Portique courant", "Hangar métallique jumelé 2 × 20,00 m — échelle graphique 1 m = 30 px", 1480, 580, "".join(b)))

# ---------------- ÉLÉVATION LONG-PAN ----------------
k = 16.5; ox, oy = 70, 250
X = lambda x: ox + x * k; Y = lambda z: oy - z * k
b = [f"<rect x='{X(-2)}' y='{oy}' width='{79*k}' height='40' fill='#e9e4da'/>",
     f"<rect x='{X(0)}' y='{Y(HP)}' width='{L*k}' height='{HP*k}' fill='#dfe5ea' stroke='{INK}' stroke-width='1.5'/>"]
for i in range(1, int(L/0.25)):
    b.append(f"<line x1='{X(i*0.25)}' y1='{Y(HP)}' x2='{X(i*0.25)}' y2='{oy}' stroke='#c7cfd6' stroke-width='0.6'/>")
b.append(f"<polygon points='{X(0)},{Y(HP)} {X(L)},{Y(HP)} {X(L)},{Y(HP)-10} {X(0)},{Y(HP)-10}' fill='#7d8895'/>")
for j in range(13):
    x = j * E
    b.append(f"<line x1='{X(x)}' y1='{Y(HP)}' x2='{X(x)}' y2='{oy}' stroke='{INK}' stroke-width='1' stroke-dasharray='5 3' opacity='.6'/>")
    b.append(bubble(X(x), oy + 64, j + 1))
# croix de contreventement travées 1, 6/7, 12
for j in (0, 6, 11):
    x1, x2 = X(j*E), X((j+1)*E)
    b.append(f"<path d='M{x1},{oy} L{x2},{Y(HP)} M{x1},{Y(HP)} L{x2},{oy}' stroke='{RED}' stroke-width='1.6' fill='none'/>")
# portes sectionnelles
for x in (3*E + 0.6, 8*E + 0.6):
    b.append(f"<rect x='{X(x)}' y='{Y(4.5)}' width='{5*k}' height='{4.5*k}' fill='#a9b4bf' stroke='{INK}'/>")
    for z in range(1, 9):
        b.append(f"<line x1='{X(x)}' y1='{Y(z*0.5)}' x2='{X(x+5)}' y2='{Y(z*0.5)}' stroke='{INK}' stroke-width='.5'/>")
b.append(f"<line x1='{X(-2)}' y1='{oy}' x2='{X(77)}' y2='{oy}' stroke='{INK}' stroke-width='2'/>")
b.append(dim_h(X(0), X(E), oy+100, "6,25", 12))
b.append(dim_h(X(0), X(L), oy+130, "75,00 m — 12 travées × 6,25 m", 14))
b.append(dim_v(X(-1.2), oy, Y(HP), "5,50", 12))
b.append(f"<text x='{X(L)}' y='{Y(HP)-20}' {FONT} font-size='12' fill='{RED}' text-anchor='end'>Palées de stabilité (croix de St-André) : travées 1, 7 et 12 — portes sectionnelles 5,00 × 4,50 indicatives</text>")
open("img/elevation-long-pan.svg", "w").write(frame("ÉLÉVATION LONG-PAN", "Files 1 à 13 — bardage acier nervuré vertical", 1360, 420, "".join(b)))

# ---------------- PLAN D'IMPLANTATION ----------------
k = 16.5; ox, oy = 80, 150
POT = (4, 8, 12, 16, 24, 28, 32, 36)
X = lambda x: ox + x * k; Yp = lambda y: oy + y * k     # x = longueur, y = largeur
b = [f"<rect x='{X(0)}' y='{Yp(0)}' width='{L*k}' height='{B*k}' fill='#eef1f4' stroke='{INK}' stroke-width='2'/>"]
for yy, t in ((0, "A"), (S, "B"), (B, "C")):
    b.append(f"<line x1='{X(-2.5)}' y1='{Yp(yy)}' x2='{X(L+1)}' y2='{Yp(yy)}' stroke='{GREY}' stroke-dasharray='8 4'/>")
    b.append(bubble(X(-3.4), Yp(yy), t))
for j in range(13):
    x = j * E
    b.append(f"<line x1='{X(x)}' y1='{Yp(-2.5)}' x2='{X(x)}' y2='{Yp(B+1)}' stroke='{GREY}' stroke-dasharray='8 4'/>")
    b.append(bubble(X(x), Yp(-3.4), j + 1))
    for yy, w in ((0, 12), (S, 10), (B, 12)):
        b.append(f"<rect x='{X(x)-w/2}' y='{Yp(yy)-w/2}' width='{w}' height='{w}' fill='{INK}'/>")
        b.append(f"<rect x='{X(x)-12}' y='{Yp(yy)-12}' width='24' height='24' fill='none' stroke='{GREY}'/>")
for x in (0, L):
    for yy in POT:
        b.append(f"<rect x='{X(x)-5}' y='{Yp(yy)-5}' width='10' height='10' fill='{RED}'/>")
for j in (0, 11):
    for y0 in (0, S):
        x1, x2 = X(j*E), X((j+1)*E)
        b.append(f"<path d='M{x1},{Yp(y0)} L{x2},{Yp(y0+S)} M{x1},{Yp(y0+S)} L{x2},{Yp(y0)}' stroke='{RED}' stroke-width='1.3' fill='none'/>")
b.append(f"<text x='{X(L/2)}' y='{Yp(S/2)+6}' {FONT} font-size='18' fill='{GREY}' text-anchor='middle'>NEF 1 — 20 × 75 m = 1 500 m²</text>")
b.append(f"<text x='{X(L/2)}' y='{Yp(1.5*S)+6}' {FONT} font-size='18' fill='{GREY}' text-anchor='middle'>NEF 2 — 20 × 75 m = 1 500 m²</text>")
b.append(dim_h(X(0), X(L), Yp(B)+70, "75,00 m", 14))
b.append(dim_v(X(L)+50, Yp(B), Yp(0), "40,00 m", 13))
b.append(f"<text x='{X(0)}' y='{Yp(B)+110}' {FONT} font-size='12' fill='{GREY}'>■ poteaux (39) — ■ potelets de pignon (16) — □ semelles isolées — croix rouges : poutres au vent en toiture (travées 1 et 12)</text>")
open("img/plan-implantation.svg", "w").write(frame("PLAN D'IMPLANTATION — Portiques et fondations", "Surface couverte 3 000 m² (2 nefs de 20 × 75 m) — 13 portiques, entraxe 6,25 m", 1400, 950, "".join(b)))
print("ok")
