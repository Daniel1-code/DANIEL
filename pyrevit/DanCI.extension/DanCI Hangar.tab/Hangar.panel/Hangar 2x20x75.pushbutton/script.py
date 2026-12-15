# -*- coding: utf-8 -*-
"""Hangar metallique jumele 2 x 20 m x 75 m - generation du modele Revit 2027.

Avant-projet charpente metallique (source : fiche "Hangar metallique jumele
2 x 20 m x 75 m") :
  - 2 nefs de 20,00 m accolees sur une file centrale commune (B), 40,00 m
  - 75,00 m = 12 travees de 6,25 m (13 portiques, files 1 a 13)
  - poteaux 5,50 m sous sabliere, fleche 1,20 m, faitage 6,70 m, pente 12 %
  - poteaux de rive IPE 450 (files A et C), poteau central HEA 260 (file B)
  - traverses IPE 400 (jarrets 2,50 m : non modelises, cf. README)
  - pannes IPE 120, 9 lignes par versant
  - lisses UAP 100 a 1,60 / 3,20 / 4,60 m
  - potelets de pignon HEA 180, 8 par pignon, encadrant les portes
  - palees L 70x7 en croix travees 1, 7, 12 ; poutres au vent travees 1 et 12
  - 4 portes sectionnelles 6,00 x 4,50 (pignons) + 2 portes pietonnes 1,00 x 2,10
  - 55 semelles isolees BA, dallage BA, couverture bac acier, bardage nervure

Utilisation :
  * bouton pyRevit (cette extension), ou
  * via un serveur MCP pyRevit : executer le contenu de ce fichier dans Revit
    (la variable `doc` ou `__revit__` doit exister), ou
  * hors Revit : `python script.py` -> auto-test de la geometrie + metre acier.

Compatible IronPython 2.7 et CPython 3 (pythonnet) : pas de f-strings.
Le script est re-executable : il supprime d'abord ce qu'il a cree la fois
precedente (elements marques TAG dans "Commentaires").
"""
from __future__ import print_function, division

import math
import os

# =============================================================================
# 1. PARAMETRES DU PROJET (tout est en metres)
# =============================================================================
CFG = {
    "TAG": "HANGAR-2x20x75",
    "DELETE_PREVIOUS": True,

    # Geometrie generale
    "NAVE_SPAN": 20.00,          # portee d'une nef
    "N_NAVES": 2,
    "BAY": 6.25,                 # entraxe des portiques
    "N_BAYS": 12,                # 12 travees -> 13 portiques
    "EAVE_H": 5.50,              # hauteur sous sabliere
    "RISE": 1.20,                # fleche -> faitage 6,70 m
    # Noms des files longitudinales, de haut en bas sur le plan (A en haut)
    "AXIS_NAMES": ["A", "B", "C"],

    # Profiles
    "PROF_EDGE_COL": "IPE450",   # poteaux de rive A et C
    "PROF_MID_COL": "HEA260",    # poteau central B
    "PROF_RAFTER": "IPE400",     # traverses
    "PROF_PURLIN": "IPE120",     # pannes
    "PROF_RAIL": "UAP100",       # lisses de bardage
    "PROF_GABLE_POST": "HEA180", # potelets de pignon
    "PROF_BRACE": "L70x7",       # contreventements

    # Ossature secondaire
    "PURLINS_PER_SLOPE": 9,
    "PURLIN_END_GAP": 0.15,      # recul de la 1re/derniere panne (sabliere / faitage)
    "RAIL_LEVELS": [1.60, 3.20, 4.60],
    # Potelets : distances depuis la file de gauche de chaque nef (8 par pignon)
    "GABLE_POSTS_IN_NAVE": [3.50, 7.00, 13.00, 16.50],
    "WALL_BRACED_BAYS": [1, 7, 12],   # palees de stabilite (long-pans A et C)
    "ROOF_BRACED_BAYS": [1, 12],      # poutres au vent (toiture)

    # Portes (pignons files 1 et 13 uniquement)
    "SECTIONAL_DOOR": (6.00, 4.50),   # largeur, hauteur ; centree dans chaque nef
    "PEDESTRIAN_DOOR": (1.00, 2.10),
    "PEDESTRIAN_DOOR_NAVE": 0,        # nef 1 (A-B)
    "PEDESTRIAN_DOOR_FROM_LEFT": 18.25,  # entre potelet 16,50 et file B

    # Encombrement des poteaux (demi-epaisseur vers l'exterieur)
    "COL_HALF_LONGPAN": 0.225,   # IPE 450 : h/2, ame dans le plan du portique
    "COL_HALF_GABLE": 0.095,     # IPE 450 : b/2
    "RAIL_DEPTH": 0.10,          # epaisseur lisse + bardage interieur
    "ROOF_ON_RAFTER": 0.12,      # hauteur panne IPE 120 : couverture posee dessus

    # Rotations en plan (degres) - A VERIFIER visuellement selon la famille
    "ROT_FRAME_COL": 0.0,        # ame des poteaux de portique dans le plan YZ
    "ROT_GABLE_POST": 90.0,      # potelets : inertie forte vers le vent de pignon
    "TILT_PURLINS": True,        # pannes perpendiculaires au versant
    "RAIL_SECTION_ROT": 90.0,    # lisses UAP : ame horizontale

    # Fondations (hypotheses de predimensionnement, A VALIDER par le BE)
    "FOOTING_TOP": -0.20,        # arase des semelles sous dallage
    "FOOTINGS": {
        "edge": (1.60, 1.60, 0.50),     # 26 semelles de rive
        "mid": (2.00, 2.00, 0.60),      # 13 semelles centrales
        "post": (1.00, 1.00, 0.40),     # 16 semelles de potelets
    },

    # Bibliotheques Revit fouillees pour charger les profiles manquants
    "LIBRARY_ROOTS": [
        r"C:\ProgramData\Autodesk\RVT 2027\Libraries",
        r"C:\ProgramData\Autodesk\RVT 2026\Libraries",
    ],
    # Chemins de familles imposes (prioritaires) : {"IPE": r"...\IPE.rfa", ...}
    "FAMILY_FILES": {},
}

# Masses lineiques (kg/m) pour le metre de controle
KG_PER_M = {
    "IPE450": 77.6, "HEA260": 68.2, "IPE400": 66.3, "IPE120": 10.4,
    "UAP100": 10.5, "HEA180": 35.5, "L70x7": 7.38,
}


# =============================================================================
# 2. GEOMETRIE PURE (aucune dependance Revit)
# =============================================================================
def build_plan(c):
    """Retourne la description complete de l'ouvrage, en metres."""
    span = c["NAVE_SPAN"]
    width = span * c["N_NAVES"]
    length = c["BAY"] * c["N_BAYS"]
    H = c["EAVE_H"]
    rise = c["RISE"]
    half = span / 2.0
    slope = rise / half                                   # 0,12
    L_slope = math.hypot(half, rise)                      # 10,07 m

    # Files : A en haut (y = largeur), C en bas (y = 0)
    names = c["AXIS_NAMES"]
    axes_y = [(names[i], width - i * span) for i in range(c["N_NAVES"] + 1)]
    xs = [i * c["BAY"] for i in range(c["N_BAYS"] + 1)]
    naves = [(width - (i + 1) * span, width - i * span) for i in range(c["N_NAVES"])]  # (y_lo, y_hi)

    def rafter_z(y):
        """Altitude du dessus de traverse a l'ordonnee y (peut sortir de [0, L])."""
        for (lo, hi) in naves:
            if lo - 1e-9 <= y <= hi + 1e-9:
                return H + rise - slope * abs(y - (lo + half))
        # hors emprise : prolonge le versant le plus proche
        lo, hi = naves[-1] if y < 0 else naves[0]
        return H + rise - slope * abs(y - (lo + half))

    p = {"columns": [], "beams": [], "footings": [], "doors": [],
         "xs": xs, "axes_y": axes_y, "naves": naves,
         "width": width, "length": length, "slope": slope, "rafter_z": rafter_z,
         "L_slope": L_slope}

    def beam(role, prof, a, b, stype="Beam", **kw):
        d = {"role": role, "profile": prof, "p0": a, "p1": b, "stype": stype}
        d.update(kw)
        p["beams"].append(d)

    # --- Poteaux de portique + semelles -----------------------------------
    for i, x in enumerate(xs):
        for (name, y) in axes_y:
            mid = name not in (names[0], names[-1])
            prof = c["PROF_MID_COL"] if mid else c["PROF_EDGE_COL"]
            p["columns"].append({
                "role": "Poteau {}{}".format(name, i + 1), "profile": prof,
                "x": x, "y": y, "z0": 0.0, "z1": H, "rot": c["ROT_FRAME_COL"]})
            p["footings"].append({"role": "Semelle {}{}".format(name, i + 1),
                                  "kind": "mid" if mid else "edge", "x": x, "y": y})

    # --- Traverses (2 par nef et par portique) --------------------------------
    for i, x in enumerate(xs):
        for k, (lo, hi) in enumerate(naves):
            ridge = (x, lo + half, H + rise)
            beam("Traverse P{} nef {}".format(i + 1, k + 1), c["PROF_RAFTER"],
                 (x, hi, H), ridge, zjust="top")
            beam("Traverse P{} nef {}".format(i + 1, k + 1), c["PROF_RAFTER"],
                 ridge, (x, lo, H), zjust="top")

    # --- Pannes : 9 lignes par versant, une barre par travee -------------
    n = c["PURLINS_PER_SLOPE"]
    gap = c["PURLIN_END_GAP"]
    step = (L_slope - 2 * gap) / (n - 1)
    p["purlin_spacing"] = step
    tilt = math.degrees(math.atan(slope))
    for k, (lo, hi) in enumerate(naves):
        ridge_y = lo + half
        for eave_y in (hi, lo):
            sgn = 1.0 if ridge_y > eave_y else -1.0
            for j in range(n):
                s = gap + j * step
                y = eave_y + sgn * s * half / L_slope
                z = H + s * rise / L_slope
                for b in range(c["N_BAYS"]):
                    beam("Panne nef {} y={:.2f}".format(k + 1, y), c["PROF_PURLIN"],
                         (xs[b], y, z), (xs[b + 1], y, z), zjust="bottom",
                         bend=(sgn * tilt if c["TILT_PURLINS"] else 0.0), nojoin=True)

    # --- Potelets de pignon ---------------------------------------------------
    post_ys = []
    for (lo, hi) in naves:
        for d in c["GABLE_POSTS_IN_NAVE"]:
            post_ys.append(hi - d)          # mesure depuis la file de gauche (haut du plan)
    post_ys.sort()
    for x, file_no in ((xs[0], 1), (xs[-1], len(xs))):
        for y in post_ys:
            p["columns"].append({
                "role": "Potelet file {} y={:.2f}".format(file_no, y),
                "profile": c["PROF_GABLE_POST"], "x": x, "y": y,
                "z0": 0.0, "z1": rafter_z(y), "rot": c["ROT_GABLE_POST"]})
            p["footings"].append({"role": "Semelle potelet file {} y={:.2f}".format(file_no, y),
                                  "kind": "post", "x": x, "y": y})

    # --- Portes (sur les pignons uniquement) ----------------------------------
    dw, dh = c["SECTIONAL_DOOR"]
    pw, ph = c["PEDESTRIAN_DOOR"]
    for gable, x in (("1", xs[0]), (str(len(xs)), xs[-1])):
        for k, (lo, hi) in enumerate(naves):
            p["doors"].append({"role": "Porte sectionnelle file {} nef {}".format(gable, k + 1),
                               "kind": "sectional", "gable_x": x, "y": lo + half,
                               "w": dw, "h": dh})
        lo, hi = naves[c["PEDESTRIAN_DOOR_NAVE"]]
        p["doors"].append({"role": "Porte pietonne file {}".format(gable), "kind": "pedestrian",
                           "gable_x": x, "y": hi - c["PEDESTRIAN_DOOR_FROM_LEFT"],
                           "w": pw, "h": ph})

    # --- Lisses de bardage ----------------------------------------------------
    off_l = c["COL_HALF_LONGPAN"] + c["RAIL_DEPTH"] / 2.0
    off_g = c["COL_HALF_GABLE"] + c["RAIL_DEPTH"] / 2.0
    for (name, y) in (axes_y[0], axes_y[-1]):
        yy = y + off_l if y > 0 else y - off_l
        for z in c["RAIL_LEVELS"]:
            for b in range(c["N_BAYS"]):
                beam("Lisse long-pan {} z={:.2f}".format(name, z), c["PROF_RAIL"],
                     (xs[b], yy, z), (xs[b + 1], yy, z), rot=c["RAIL_SECTION_ROT"], nojoin=True)
    supports = sorted(set([y for (_, y) in axes_y] + post_ys))
    for x, sgn in ((xs[0], -1.0), (xs[-1], 1.0)):
        xx = x + sgn * off_g
        doors_here = [d for d in p["doors"] if abs(d["gable_x"] - x) < 1e-6]
        for z in c["RAIL_LEVELS"]:
            for a, b in zip(supports[:-1], supports[1:]):
                pieces = [(a, b)]
                for d in doors_here:
                    if z >= d["h"]:
                        continue
                    d0, d1 = d["y"] - d["w"] / 2.0, d["y"] + d["w"] / 2.0
                    nxt = []
                    for (s0, s1) in pieces:
                        if d1 <= s0 + 1e-6 or d0 >= s1 - 1e-6:
                            nxt.append((s0, s1))
                            continue
                        if d0 - s0 > 0.30:
                            nxt.append((s0, d0))
                        if s1 - d1 > 0.30:
                            nxt.append((d1, s1))
                    pieces = nxt
                for (s0, s1) in pieces:
                    beam("Lisse pignon x={:.0f} z={:.2f}".format(x, z), c["PROF_RAIL"],
                         (xx, s0, z), (xx, s1, z), rot=c["RAIL_SECTION_ROT"], nojoin=True)

    # --- Palees de stabilite (long-pans) --------------------------------------
    for (name, y) in (axes_y[0], axes_y[-1]):
        for t in c["WALL_BRACED_BAYS"]:
            x0, x1 = xs[t - 1], xs[t]
            beam("Palee {} travee {}".format(name, t), c["PROF_BRACE"], (x0, y, 0.0), (x1, y, H), "Brace", nojoin=True)
            beam("Palee {} travee {}".format(name, t), c["PROF_BRACE"], (x1, y, 0.0), (x0, y, H), "Brace", nojoin=True)

    # --- Poutres au vent (plan des versants) ----------------------------------
    for t in c["ROOF_BRACED_BAYS"]:
        x0, x1 = xs[t - 1], xs[t]
        for k, (lo, hi) in enumerate(naves):
            r = lo + half
            for e in (hi, lo):
                beam("Poutre au vent travee {} nef {}".format(t, k + 1), c["PROF_BRACE"],
                     (x0, e, H), (x1, r, H + rise), "Brace", nojoin=True)
                beam("Poutre au vent travee {} nef {}".format(t, k + 1), c["PROF_BRACE"],
                     (x1, e, H), (x0, r, H + rise), "Brace", nojoin=True)
    return p


def steel_takeoff(p):
    """Metre acier (kg) par profile, a partir du plan geometrique."""
    out = {}
    for col in p["columns"]:
        out[col["profile"]] = out.get(col["profile"], 0.0) + (col["z1"] - col["z0"])
    for b in p["beams"]:
        (x0, y0, z0), (x1, y1, z1) = b["p0"], b["p1"]
        out[b["profile"]] = out.get(b["profile"], 0.0) + math.sqrt((x1 - x0) ** 2 + (y1 - y0) ** 2 + (z1 - z0) ** 2)
    return dict((k, (v, v * KG_PER_M.get(k, 0.0))) for k, v in out.items())


def report_takeoff(p):
    rows = steel_takeoff(p)
    total = 0.0
    print("  {:<8} {:>10} {:>11}".format("Profile", "Longueur", "Masse"))
    for k in sorted(rows, key=lambda r: -rows[r][1]):
        l, kg = rows[k]
        total += kg
        print("  {:<8} {:>8.1f} m {:>9.0f} kg".format(k, l, kg))
    surf = p["width"] * p["length"]
    print("  Total brut         {:>9.0f} kg".format(total))
    print("  + 10 % (jarrets, platines, boulons) = {:.0f} kg -> {:.1f} kg/m2".format(total * 1.1, total * 1.1 / surf))
    return total * 1.1


# =============================================================================
# 3. COUCHE REVIT
# =============================================================================
def _get_doc():
    try:
        return __revit__.ActiveUIDocument.Document  # noqa: F821 (pyRevit)
    except Exception:
        pass
    g = globals()
    if g.get("doc") is not None:
        return g["doc"]
    try:
        return g["uidoc"].Document
    except Exception:
        return None


def run_in_revit(doc, c):
    import clr
    clr.AddReference("RevitAPI")
    clr.AddReference("System")
    from System.Collections.Generic import List
    from Autodesk.Revit.DB import (
        BuiltInCategory, BuiltInParameter, CurveArray, CurveLoop, Curve, ElementId,
        ElementTransformUtils, FailureProcessingResult, FailureSeverity, FamilySymbol,
        FilteredElementCollector, Floor, FloorType, Grid, IFailuresPreprocessor, Level,
        Line, ModelCurveArray, RoofType, StorageType, Transaction, TransactionGroup,
        ViewFamily, ViewFamilyType, View3D, ViewPlan, ViewSchedule, Wall, WallKind,
        WallType, XYZ)
    from Autodesk.Revit.DB.Structure import StructuralType, StructuralFramingUtils

    FT = 1.0 / 0.3048
    TAG = c["TAG"]
    log, errors = [], []
    counts = {}

    def P(x, y, z):
        return XYZ(x * FT, y * FT, z * FT)

    def ename(el):
        try:
            return el.Name
        except Exception:
            prm = el.get_Parameter(BuiltInParameter.SYMBOL_NAME_PARAM)
            return prm.AsString() if prm is not None else ""

    def norm(s):
        return s.replace(" ", "").replace("-", "").replace("_", "").replace(".", "").lower()

    class _Swallow(IFailuresPreprocessor):
        __namespace__ = "DanCIHangarFailures{}".format(os.getpid() ^ int(1e6 * (math.modf(__import__("time").time())[0])))

        def PreprocessFailures(self, fa):
            for f in fa.GetFailureMessages():
                if f.GetSeverity() == FailureSeverity.Warning:
                    fa.DeleteWarning(f)
            return FailureProcessingResult.Continue

    def tx(name, fn):
        t = Transaction(doc, name)
        t.Start()
        o = t.GetFailureHandlingOptions()
        o.SetFailuresPreprocessor(_Swallow())
        t.SetFailureHandlingOptions(o)
        try:
            fn()
            t.Commit()
        except Exception as e:
            t.RollBack()
            errors.append("{} : {}".format(name, e))

    def bump(key):
        counts[key] = counts.get(key, 0) + 1

    def tag(el, role):
        prm = el.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        if prm is not None and not prm.IsReadOnly:
            prm.Set("{} | {}".format(TAG, role))

    def set_par(el, bips, names, val):
        for b in bips:
            try:
                prm = el.get_Parameter(b)
            except Exception:
                prm = None
            if prm is not None and not prm.IsReadOnly:
                prm.Set(val)
                return True
        for nm in names:
            prm = el.LookupParameter(nm)
            if prm is not None and not prm.IsReadOnly and prm.StorageType == StorageType.Double:
                prm.Set(val)
                return True
        return False

    def unique_name(existing, base):
        name, i = base, 2
        while name in existing:
            name = "{} ({})".format(base, i)
            i += 1
        return name

    # ------------------------------------------------------------------ nettoyage
    def purge():
        ids = List[ElementId]()
        for el in FilteredElementCollector(doc).WhereElementIsNotElementType():
            try:
                prm = el.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
            except Exception:
                continue
            if prm is not None and prm.HasValue and (prm.AsString() or "").startswith(TAG):
                ids.Add(el.Id)
        if ids.Count:
            doc.Delete(ids)
            log.append("Suppression de {} elements de l'execution precedente".format(ids.Count))

    # ------------------------------------------------------------------ niveaux
    levels = {}

    def get_level(name, elev):
        for lv in FilteredElementCollector(doc).OfClass(Level):
            if abs(lv.Elevation - elev * FT) < 0.01:
                return lv
        lv = Level.Create(doc, elev * FT)
        try:
            lv.Name = name
        except Exception:
            pass
        log.append("Niveau cree : {} ({:+.2f} m)".format(lv.Name, elev))
        return lv

    def make_levels():
        levels["fond"] = get_level("Arase fondations", c["FOOTING_TOP"])
        levels["0"] = get_level("Dallage +0.00", 0.0)
        levels["sab"] = get_level("Sabliere +{:.2f}".format(c["EAVE_H"]), c["EAVE_H"])
        levels["fai"] = get_level("Faitage +{:.2f}".format(c["EAVE_H"] + c["RISE"]), c["EAVE_H"] + c["RISE"])

    # ------------------------------------------------------------------ files
    def make_grids(p):
        existing = dict((g.Name, g) for g in FilteredElementCollector(doc).OfClass(Grid))
        ov = 4.0
        specs = [(str(i + 1), P(x, -ov, 0), P(x, p["width"] + ov, 0)) for i, x in enumerate(p["xs"])]
        specs += [(n, P(-ov, y, 0), P(p["length"] + ov, y, 0)) for (n, y) in p["axes_y"]]
        for name, a, b in specs:
            if name in existing:
                log.append("File '{}' deja presente : conservee (verifier sa position)".format(name))
                continue
            g = Grid.Create(doc, Line.CreateBound(a, b))
            g.Name = name
            bump("Files")

    # ------------------------------------------------------------------ familles
    lib_cache = []

    def lib_files():
        if not lib_cache:
            for root in c["LIBRARY_ROOTS"]:
                if os.path.isdir(root):
                    for dp, _, fs in os.walk(root):
                        for f in fs:
                            if f.lower().endswith(".rfa"):
                                lib_cache.append(os.path.join(dp, f))
            lib_cache.append(None)  # marqueur "deja parcouru"
        return [f for f in lib_cache if f]

    def type_variants(prof):
        m = "".join(ch for ch in prof if ch.isalpha())
        rest = prof[len(m):]
        v = [prof, m + " " + rest, m + "-" + rest, m + "_" + rest]
        if m.upper() == "L":
            a, t = rest.lower().split("x")
            v += ["L{0}x{0}x{1}".format(a, t), "L {0}x{0}x{1}".format(a, t), "CAE{0}x{1}".format(a, t),
                  "CAE {0}x{1}".format(a, t), "L{0}X{0}X{1}".format(a, t), "L {0} x {0} x {1}".format(a, t)]
        return v

    def file_keys(prof):
        m = "".join(ch for ch in prof if ch.isalpha()).upper()
        return {"L": ["CORNI", "CAE", "ANGLE", "L-"]}.get(m, [m])

    sym_cache = {}

    def find_symbol(prof, bic):
        key = (prof, str(bic))
        if key in sym_cache:
            return sym_cache[key]
        wanted = set(norm(v) for v in type_variants(prof))

        def search():
            for s in FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(bic):
                if norm(ename(s)) in wanted:
                    return s
            return None

        sym = search()
        if sym is None:
            prefix = "".join(ch for ch in prof if ch.isalpha()).upper()
            cands = []
            forced = c["FAMILY_FILES"].get(prefix)
            if forced:
                cands.append(forced)
            for f in lib_files():
                b = os.path.basename(f).upper()
                if any(k in b for k in file_keys(prof)):
                    cands.append(f)
            for f in cands:
                for v in type_variants(prof):
                    try:
                        if doc.LoadFamilySymbol(f, v):
                            break
                    except Exception:
                        pass
                sym = search()
                if sym is not None:
                    log.append("Profile {} charge depuis {}".format(prof, f))
                    break
        if sym is None:
            base = None
            for s in FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(bic):
                base = s
                break
            if base is None:
                errors.append("Aucune famille de categorie {} dans le projet pour {}".format(bic, prof))
                sym_cache[key] = None
                return None
            sym = base.Duplicate(prof + " (GENERIQUE A REMPLACER)")
            errors.append("Profile {} introuvable : type generique cree a partir de '{}' - a remplacer".format(prof, ename(base)))
        if not sym.IsActive:
            sym.Activate()
            doc.Regenerate()
        sym_cache[key] = sym
        return sym

    def prepare_symbols(p):
        for col in p["columns"]:
            find_symbol(col["profile"], BuiltInCategory.OST_StructuralColumns)
        for b in p["beams"]:
            find_symbol(b["profile"], BuiltInCategory.OST_StructuralFraming)

    # ------------------------------------------------------------------ ossature
    def make_columns(p):
        for col in p["columns"]:
            sym = find_symbol(col["profile"], BuiltInCategory.OST_StructuralColumns)
            if sym is None:
                continue
            try:
                fi = doc.Create.NewFamilyInstance(P(col["x"], col["y"], 0.0), sym, levels["0"], StructuralType.Column)
                fi.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM).Set(levels["0"].Id)
                fi.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM).Set(0.0)
                fi.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(levels["sab"].Id)
                fi.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set((col["z1"] - c["EAVE_H"]) * FT)
                if abs(col["rot"]) > 1e-6:
                    o = P(col["x"], col["y"], 0.0)
                    ElementTransformUtils.RotateElement(doc, fi.Id, Line.CreateBound(o, o + XYZ.BasisZ), math.radians(col["rot"]))
                tag(fi, col["role"])
                bump("Poteaux " + col["profile"])
            except Exception as e:
                errors.append("{} : {}".format(col["role"], e))

    ZJ = {"top": 0, "center": 1, "origin": 2, "bottom": 3}

    def make_beams(p, predicate, label):
        for b in p["beams"]:
            if not predicate(b):
                continue
            sym = find_symbol(b["profile"], BuiltInCategory.OST_StructuralFraming)
            if sym is None:
                continue
            try:
                a, e = P(*b["p0"]), P(*b["p1"])
                lvl = levels["sab"] if min(b["p0"][2], b["p1"][2]) >= c["EAVE_H"] - 1e-6 else levels["0"]
                st = StructuralType.Brace if b["stype"] == "Brace" else StructuralType.Beam
                fi = doc.Create.NewFamilyInstance(Line.CreateBound(a, e), sym, lvl, st)
                if b.get("nojoin"):
                    for end in (0, 1):
                        try:
                            StructuralFramingUtils.DisallowJoinAtEnd(fi, end)
                        except Exception:
                            pass
                if "zjust" in b:
                    prm = fi.get_Parameter(BuiltInParameter.Z_JUSTIFICATION)
                    if prm is not None and not prm.IsReadOnly:
                        prm.Set(ZJ[b["zjust"]])
                ang = b.get("bend", 0.0) + b.get("rot", 0.0)
                if abs(ang) > 1e-6:
                    prm = fi.get_Parameter(BuiltInParameter.STRUCTURAL_BEND_DIR_ANGLE)
                    if prm is not None and not prm.IsReadOnly:
                        prm.Set(math.radians(ang))
                tag(fi, b["role"])
                bump(label + " " + b["profile"])
            except Exception as ex:
                errors.append("{} : {}".format(b["role"], ex))

    # ------------------------------------------------------------------ fondations
    def make_footings(p):
        base = None
        for s in FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(BuiltInCategory.OST_StructuralFoundation):
            base = s
            if "rect" in s.FamilyName.lower() or "isol" in s.FamilyName.lower():
                break
        if base is None:
            errors.append("Aucune famille de semelle isolee chargee : semelles non creees "
                          "(charger p.ex. 'Semelle isolee rectangulaire' puis relancer)")
            return
        names = set(ename(s) for s in FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(BuiltInCategory.OST_StructuralFoundation))
        syms = {}
        for kind, (w, l, t) in c["FOOTINGS"].items():
            nm = "SI {:.0f}x{:.0f}x{:.0f}".format(w * 100, l * 100, t * 100)
            found = [s for s in FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(BuiltInCategory.OST_StructuralFoundation)
                     if ename(s) == nm and s.FamilyName == base.FamilyName]
            s = found[0] if found else base.Duplicate(unique_name(names, nm))
            set_par(s, [BuiltInParameter.STRUCTURAL_FOUNDATION_WIDTH], ["Largeur", "Width"], w * FT)
            set_par(s, [BuiltInParameter.STRUCTURAL_FOUNDATION_LENGTH], ["Longueur", "Length"], l * FT)
            set_par(s, [BuiltInParameter.STRUCTURAL_FOUNDATION_THICKNESS],
                    ["Epaisseur de fondation", u"\u00c9paisseur de fondation", "Foundation Thickness", u"\u00c9paisseur", "Thickness"], t * FT)
            if not s.IsActive:
                s.Activate()
            syms[kind] = s
        doc.Regenerate()
        for f in p["footings"]:
            try:
                fi = doc.Create.NewFamilyInstance(P(f["x"], f["y"], c["FOOTING_TOP"]), syms[f["kind"]], levels["fond"], StructuralType.Footing)
                tag(fi, f["role"])
                bump("Semelles isolees")
            except Exception as e:
                errors.append("{} : {}".format(f["role"], e))

    # ------------------------------------------------------------------ enveloppe
    env = {}

    def pick_type(cls, keywords, filt=None):
        types = [t for t in FilteredElementCollector(doc).OfClass(cls) if filt is None or filt(t)]
        for kw in keywords:
            for t in types:
                if kw in ename(t).lower():
                    return t
        return types[0] if types else None

    def make_envelope(p):
        W, L = p["width"], p["length"]
        wt = pick_type(WallType, ["bardage", "metal", u"m\u00e9tal", u"t\u00f4le", "cladding", "ext"],
                       lambda t: t.Kind == WallKind.Basic)
        if wt is None:
            errors.append("Aucun type de mur de base : bardage non cree")
            return
        tw = wt.Width / FT
        rd = c["RAIL_DEPTH"]
        off_l = c["COL_HALF_LONGPAN"] + rd + tw / 2.0
        off_g = c["COL_HALF_GABLE"] + rd + tw / 2.0
        e_l = off_l + tw / 2.0              # nu exterieur du bardage long-pan
        e_g = off_g + tw / 2.0
        env.update({"e_l": e_l, "e_g": e_g})
        rz = p["rafter_z"]
        roof_under = lambda y: rz(y) + c["ROOF_ON_RAFTER"]
        lv0 = levels["0"]

        # Long-pans (files A et C) : bardage continu, sans ouverture
        for (name, y) in (p["axes_y"][0], p["axes_y"][-1]):
            yy = y + off_l if y > 0 else y - off_l
            h = roof_under(yy)
            w = Wall.Create(doc, Line.CreateBound(P(-e_g, yy, 0), P(L + e_g, yy, 0)), wt.Id, lv0.Id, h * FT, 0.0, False, False)
            tag(w, "Bardage long-pan " + name)
            bump("Murs de bardage")

        # Pignons : mur a profil suivant les deux versants
        walls = {}
        for x, sgn in ((p["xs"][0], -1.0), (p["xs"][-1], 1.0)):
            xx = x + sgn * off_g
            ys = [-e_l]
            for (lo, hi) in sorted(p["naves"]):
                ys += [lo + c["NAVE_SPAN"] / 2.0, hi]
            ys[-1] = W + e_l
            pts = [P(xx, -e_l, 0)] + [P(xx, y, roof_under(y)) for y in ys] + [P(xx, W + e_l, 0)]
            prof = List[Curve]()
            for i in range(len(pts)):
                prof.Add(Line.CreateBound(pts[i], pts[(i + 1) % len(pts)]))
            w = Wall.Create(doc, prof, wt.Id, lv0.Id, False)
            tag(w, "Bardage pignon x={:.0f}".format(x))
            walls[x] = w
            bump("Murs de bardage")
        env["gable_walls"] = walls

        # Dallage BA
        ft = pick_type(FloorType, ["dallage", u"b\u00e9ton", "beton", "concrete", "generic"],
                       lambda t: not t.IsFoundationSlab)
        if ft is not None:
            loop = CurveLoop()
            corners = [P(0, 0, 0), P(L, 0, 0), P(L, W, 0), P(0, W, 0)]
            for i in range(4):
                loop.Append(Line.CreateBound(corners[i], corners[(i + 1) % 4]))
            loops = List[CurveLoop]()
            loops.Add(loop)
            fl = Floor.Create(doc, loops, ft.Id, lv0.Id)
            tag(fl, "Dallage BA")
            bump("Dallage")

        # Couverture bac acier : un toit a 2 versants par nef
        rt = pick_type(RoofType, ["bac", "acier", "metal", u"m\u00e9tal", "steel"])
        if rt is None:
            errors.append("Aucun type de toit : couverture non creee")
            return
        lvs = levels["sab"]
        zl = lvs.Elevation
        for k, (lo, hi) in enumerate(p["naves"]):
            y0, y1, x0, x1 = lo - e_l, hi + e_l, -e_g, L + e_g
            ca = CurveArray()
            pts = [XYZ(x0 * FT, y0 * FT, zl), XYZ(x1 * FT, y0 * FT, zl), XYZ(x1 * FT, y1 * FT, zl), XYZ(x0 * FT, y1 * FT, zl)]
            for i in range(4):
                ca.Append(Line.CreateBound(pts[i], pts[(i + 1) % 4]))
            try:
                res = doc.Create.NewFootPrintRoof(ca, lvs, rt)            # IronPython (out -> tuple)
            except Exception:
                res = doc.Create.NewFootPrintRoof(ca, lvs, rt, ModelCurveArray())  # pythonnet
            roof, mca = res[0], res[1]
            for mc in mca:
                d = mc.GeometryCurve.Direction
                along_x = abs(d.X) > 0.9
                try:
                    roof.set_DefinesSlope(mc, along_x)
                    if along_x:
                        roof.set_SlopeAngle(mc, p["slope"])
                except AttributeError:
                    roof.DefinesSlope[mc] = along_x
                    if along_x:
                        roof.SlopeAngle[mc] = p["slope"]
            roof.get_Parameter(BuiltInParameter.ROOF_LEVEL_OFFSET_PARAM).Set((c["ROOF_ON_RAFTER"] - p["slope"] * e_l) * FT)
            tag(roof, "Couverture nef {}".format(k + 1))
            bump("Couvertures")

    def make_doors(p):
        walls = env.get("gable_walls")
        if not walls:
            return
        door_syms = list(FilteredElementCollector(doc).OfClass(FamilySymbol).OfCategory(BuiltInCategory.OST_Doors))
        if not door_syms:
            errors.append("Aucune famille de porte chargee : portes non creees")
            return
        all_names = set(ename(s) for s in door_syms)

        def base_for(kws):
            for kw in kws:
                for s in door_syms:
                    if kw in (s.FamilyName + " " + ename(s)).lower():
                        return s
            return door_syms[0]

        bases = {"sectional": base_for(["sectionnel", "sectional", "garage", "industri", "roulant", "overhead", "basculant"]),
                 "pedestrian": base_for(["simple", "single", "pleine", "porte", "door"])}
        syms = {}
        for d in p["doors"]:
            key = (d["kind"], d["w"], d["h"])
            if key in syms:
                continue
            b = bases[d["kind"]]
            nm = unique_name(all_names, "{} {:.0f}x{:.0f}".format("Sectionnelle" if d["kind"] == "sectional" else "Pietonne", d["w"] * 100, d["h"] * 100))
            all_names.add(nm)
            s = b.Duplicate(nm)
            ok_w = set_par(s, [BuiltInParameter.DOOR_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM], ["Largeur", "Width"], d["w"] * FT)
            ok_h = set_par(s, [BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM], ["Hauteur", "Height"], d["h"] * FT)
            if not (ok_w and ok_h):
                log.append("Type '{}' : largeur/hauteur non pilotables au niveau type, reglage a l'instance".format(nm))
            if not s.IsActive:
                s.Activate()
            syms[key] = s
        doc.Regenerate()
        for d in p["doors"]:
            w = walls[d["gable_x"]]
            xw = w.Location.Curve.GetEndPoint(0).X if hasattr(w.Location, "Curve") else None
            if xw is None:
                bb = w.get_BoundingBox(None)
                xw = (bb.Min.X + bb.Max.X) / 2.0
            try:
                fi = doc.Create.NewFamilyInstance(XYZ(xw, d["y"] * FT, 0.0), syms[(d["kind"], d["w"], d["h"])], w, levels["0"], StructuralType.NonStructural)
                set_par(fi, [BuiltInParameter.DOOR_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM], ["Largeur", "Width"], d["w"] * FT)
                set_par(fi, [BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM], ["Hauteur", "Height"], d["h"] * FT)
                tag(fi, d["role"])
                bump("Portes")
            except Exception as e:
                errors.append("{} : {}".format(d["role"], e))

    # ------------------------------------------------------------------ vues
    def make_views():
        vnames = set(v.Name for v in FilteredElementCollector(doc).OfClass(View3D))
        vft = [t for t in FilteredElementCollector(doc).OfClass(ViewFamilyType) if t.ViewFamily == ViewFamily.ThreeDimensional]
        if vft and "3D - Hangar metallique" not in vnames:
            v = View3D.CreateIsometric(doc, vft[0].Id)
            v.Name = "3D - Hangar metallique"
            log.append("Vue creee : 3D - Hangar metallique")
        plans = set(v.Name for v in FilteredElementCollector(doc).OfClass(ViewPlan))
        pft = [t for t in FilteredElementCollector(doc).OfClass(ViewFamilyType) if t.ViewFamily == ViewFamily.StructuralPlan] or \
              [t for t in FilteredElementCollector(doc).OfClass(ViewFamilyType) if t.ViewFamily == ViewFamily.FloorPlan]
        for key, nm in (("fond", "Hangar - Plan des fondations"), ("0", "Hangar - Plan d'implantation"), ("sab", "Hangar - Plan de toiture")):
            if pft and nm not in plans:
                v = ViewPlan.Create(doc, pft[0].Id, levels[key].Id)
                try:
                    v.Name = nm
                except Exception:
                    pass
                log.append("Vue creee : " + v.Name)
        snames = set(v.Name for v in FilteredElementCollector(doc).OfClass(ViewSchedule))
        for bic, nm in ((BuiltInCategory.OST_StructuralFraming, "Hangar - Metre ossature"),
                        (BuiltInCategory.OST_StructuralColumns, "Hangar - Metre poteaux")):
            if nm in snames:
                continue
            try:
                vs = ViewSchedule.CreateSchedule(doc, ElementId(bic))
                vs.Name = nm
                sd = vs.Definition
                want = ["famille et type", "family and type", "type", "nombre", "count",
                        "longueur de coupe", "cut length", "longueur", "length"]
                added = set()
                for w_ in want:
                    for f in sd.GetSchedulableFields():
                        n_ = f.GetName(doc).lower()
                        if n_ == w_ and n_ not in added and len(added) < 4:
                            sd.AddField(f)
                            added.add(n_)
                log.append("Nomenclature creee : " + nm)
            except Exception as e:
                errors.append("Nomenclature {} : {}".format(nm, e))

    # ------------------------------------------------------------------ execution
    p = build_plan(c)
    tg = TransactionGroup(doc, "Hangar metallique 2x20x75")
    tg.Start()
    if c["DELETE_PREVIOUS"]:
        tx("Hangar - nettoyage", purge)
    tx("Hangar - niveaux", make_levels)
    if len(levels) < 4:
        tg.RollBack()
        print("ECHEC : niveaux non crees -> " + "; ".join(errors))
        return
    tx("Hangar - files", lambda: make_grids(p))
    tx("Hangar - profiles", lambda: prepare_symbols(p))
    tx("Hangar - fondations", lambda: make_footings(p))
    tx("Hangar - poteaux et potelets", lambda: make_columns(p))
    tx("Hangar - traverses", lambda: make_beams(p, lambda b: b["role"].startswith("Traverse"), "Traverses"))
    tx("Hangar - pannes", lambda: make_beams(p, lambda b: b["role"].startswith("Panne"), "Pannes"))
    tx("Hangar - lisses", lambda: make_beams(p, lambda b: b["role"].startswith("Lisse"), "Lisses"))
    tx("Hangar - contreventements", lambda: make_beams(p, lambda b: b["stype"] == "Brace", "Contreventements"))
    tx("Hangar - enveloppe", lambda: make_envelope(p))
    tx("Hangar - portes", lambda: make_doors(p))
    tx("Hangar - vues", make_views)
    tg.Assimilate()

    print("=" * 70)
    print("HANGAR METALLIQUE JUMELE 2 x 20 m x 75 m - modele Revit genere")
    print("=" * 70)
    for k in sorted(counts):
        print("  {:<40} {:>5}".format(k, counts[k]))
    print("-" * 70)
    for l in log:
        print("  . " + l)
    print("Metre acier de controle (geometrie generee) :")
    report_takeoff(p)
    if errors:
        print("-" * 70)
        print("{} ALERTE(S) :".format(len(errors)))
        for e in errors[:60]:
            print("  ! " + e)
        if len(errors) > 60:
            print("  ... et {} autres".format(len(errors) - 60))
    print("Avant-projet : a faire valider par un bureau d'etudes (EN 1991 / EN 1993).")


def selftest(c):
    p = build_plan(c)
    print("Auto-test geometrie (hors Revit)")
    kinds = {}
    for col in p["columns"]:
        kinds[col["profile"]] = kinds.get(col["profile"], 0) + 1
    for b in p["beams"]:
        k = b["role"].split(" ")[0] + " " + b["profile"]
        kinds[k] = kinds.get(k, 0) + 1
    for k in sorted(kinds):
        print("  {:<28} {:>5}".format(k, kinds[k]))
    print("  Semelles                     {:>5}".format(len(p["footings"])))
    print("  Portes                       {:>5}".format(len(p["doors"])))
    print("  Entraxe des pannes : {:.3f} m, longueur de versant : {:.2f} m".format(p["purlin_spacing"], p["L_slope"]))
    total = report_takeoff(p)
    return p, total


if __name__ == "__main__" or "__revit__" in globals() or globals().get("doc") is not None:
    _doc = _get_doc()
    if _doc is not None:
        run_in_revit(_doc, CFG)
    elif __name__ == "__main__":
        selftest(CFG)
