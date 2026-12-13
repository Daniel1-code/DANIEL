# -*- coding: utf-8 -*-
# DanCI - Mini-barrage hydroelectrique (avant-projet), Revit 2026 / Dynamo 3.x (CPython3)
#
# Modelise en DirectShapes (categorie Modeles generiques) :
#   barrage poids beton (2 plots non deversants + plot evacuateur), parafouille,
#   garde-corps de crete, passerelle sur l'evacuateur, bassin de dissipation + bajoyers,
#   prise d'eau, conduite forcee, centrale (murs, dalle, toiture, turbine, alternateur),
#   canal de fuite, retenue d'eau.
# Calcule la stabilite du profil non deversant (glissement, renversement, tiers central)
# et une puissance indicative.
#
# Reexecuter le script remplace les elements crees precedemment par lui (et eux seuls).
#
# Entrees (toutes en metres sauf mention) :
#   IN[0] hauteur du barrage H                       (8.0)
#   IN[1] longueur de crete L                        (30.0)
#   IN[2] largeur de crete b                         (3.0)
#   IN[3] largeur de l'evacuateur                    (6.0)
#   IN[4] abaissement du seuil sous la crete         (1.5)
#   IN[5] debit turbine Q (m3/s)                     (1.0)
#   IN[6] cote de fondation Z0                       (0.0)
#
# Avant-projet : a verifier et valider par l'ingenieur responsable (geotechnique,
# crue de projet, sismique, sous-pressions reelles).

import clr
import math
import traceback

clr.AddReference('RevitServices')
from RevitServices.Persistence import DocumentManager
from RevitServices.Transactions import TransactionManager

clr.AddReference('RevitAPI')
from Autodesk.Revit.DB import (
    XYZ, Line, Arc, CurveLoop, GeometryCreationUtilities, SolidOptions,
    DirectShape, ElementId, BuiltInCategory, BuiltInParameter, GeometryObject,
    FilteredElementCollector, Material, Color, UnitUtils, UnitTypeId,
)

clr.AddReference('System')
from System.Collections.Generic import List

doc = DocumentManager.Instance.CurrentDBDocument

APP_ID = 'DanCI.MiniBarrage'
APP_DATA = 'v1'


# ---------------------------------------------------------------- entrees
def entree(i, defaut):
    try:
        v = IN[i]
        if v is None:
            return defaut
        v = float(v)
        return v if v > 0 or i == 6 else defaut
    except Exception:
        return defaut


H = entree(0, 8.0)
L = entree(1, 30.0)
B_CRETE = entree(2, 3.0)
L_EVAC = entree(3, 6.0)
ABAISSEMENT = entree(4, 1.5)
Q_TURB = entree(5, 1.0)
Z0 = entree(6, 0.0)

# Hypotheses de profil et de calcul
FRUIT_AMONT = 0.05      # m/m, parement amont
FRUIT_AVAL = 0.75       # m/m, parement aval
GAMMA_BETON = 24.0      # kN/m3
GAMMA_EAU = 10.0        # kN/m3
TAN_PHI = math.tan(math.radians(35.0))   # contact beton / rocher, sans cohesion
REVANCHE = 0.5          # m entre PHE et crete
C_DEVERSOIR = 2.1       # coefficient de debit (seuil type Creager), m^0.5/s
RENDEMENT = 0.80        # turbine + alternateur
PERTES_CHARGE = 0.5     # m

Z_SEUIL = H - ABAISSEMENT            # retenue normale = seuil de l'evacuateur
Z_PHE = H - REVANCHE                 # plus hautes eaux
LAME = max(Z_PHE - Z_SEUIL, 0.0)

X_EVAC_0 = (L - L_EVAC) / 2.0
X_EVAC_1 = X_EVAC_0 + L_EVAC
Y_TALON = -FRUIT_AMONT * H                  # pied amont
Y_PIED = B_CRETE + FRUIT_AVAL * H           # pied aval


def y_amont(z):
    return -FRUIT_AMONT * (H - z)


def y_aval(z):
    return B_CRETE + FRUIT_AVAL * (H - z)


# ---------------------------------------------------------------- stabilite
def aire_centre(poly):
    """Aire et abscisse du centre de gravite d'un polygone (y, z)."""
    a = 0.0
    cy = 0.0
    n = len(poly)
    for i in range(n):
        y1, z1 = poly[i]
        y2, z2 = poly[(i + 1) % n]
        c = y1 * z2 - y2 * z1
        a += c
        cy += (y1 + y2) * c
    a *= 0.5
    return abs(a), cy / (6.0 * a)


def stabilite(hw):
    """Profil non deversant, par metre lineaire, retenue a la cote hw (par rapport au pied)."""
    profil = [(Y_TALON, 0.0), (Y_PIED, 0.0), (B_CRETE, H), (0.0, H)]
    aire, yg = aire_centre(profil)
    base = Y_PIED - Y_TALON
    W = GAMMA_BETON * aire
    P = 0.5 * GAMMA_EAU * hw * hw                         # poussee horizontale
    Vw = GAMMA_EAU * 0.5 * FRUIT_AMONT * hw * hw          # eau sur le fruit amont
    yw = Y_TALON + FRUIT_AMONT * hw / 3.0
    U = 0.5 * GAMMA_EAU * hw * base                       # sous-pression triangulaire, sans drainage
    Ms = W * (Y_PIED - yg) + Vw * (Y_PIED - yw)           # moments / pied aval
    Mr = P * hw / 3.0 + U * (2.0 * base / 3.0)
    N = W + Vw - U
    d = (Ms - Mr) / N                                     # position de la resultante depuis le pied aval
    e = base / 2.0 - d
    return {
        'aire': aire, 'base': base, 'W': W, 'P': P, 'U': U, 'N': N,
        'FS_glissement': N * TAN_PHI / P if P > 0 else float('inf'),
        'FS_renversement': Ms / Mr if Mr > 0 else float('inf'),
        'excentricite': e,
        'tiers_central': abs(e) <= base / 6.0,
        'sigma_max': N / base * (1.0 + 6.0 * abs(e) / base),
        'sigma_min': N / base * (1.0 - 6.0 * abs(e) / base),
    }


def puissance():
    hn = max(Z_SEUIL - PERTES_CHARGE, 0.0)
    return RENDEMENT * GAMMA_EAU * Q_TURB * hn, hn


# ---------------------------------------------------------------- geometrie
def m(v):
    return UnitUtils.ConvertToInternalUnits(v, UnitTypeId.Meters)


def pt(x, y, z):
    return XYZ(m(x), m(y), m(z + Z0))


def aire_signee(pts2d):
    s = 0.0
    n = len(pts2d)
    for i in range(n):
        a1, b1 = pts2d[i]
        a2, b2 = pts2d[(i + 1) % n]
        s += a1 * b2 - a2 * b1
    return s


def boucle(pts3d):
    lp = CurveLoop()
    n = len(pts3d)
    for i in range(n):
        lp.Append(Line.CreateBound(pts3d[i], pts3d[(i + 1) % n]))
    return lp


def loops(*lps):
    lst = List[CurveLoop]()
    for lp in lps:
        lst.Add(lp)
    return lst


def prisme_x(profil_yz, x0, x1, opts):
    """Profil dans le plan (Y, Z) a x = x0, extrude vers +X."""
    if aire_signee(profil_yz) < 0:
        profil_yz = list(reversed(profil_yz))
    lp = boucle([pt(x0, y, z) for (y, z) in profil_yz])
    return GeometryCreationUtilities.CreateExtrusionGeometry(loops(lp), XYZ.BasisX, m(x1 - x0), opts)


def boite(x0, x1, y0, y1, z0, z1, opts):
    lp = boucle([pt(x0, y0, z0), pt(x1, y0, z0), pt(x1, y1, z0), pt(x0, y1, z0)])
    return GeometryCreationUtilities.CreateExtrusionGeometry(loops(lp), XYZ.BasisZ, m(z1 - z0), opts)


def cylindre(centre, rayon, axe, longueur, opts):
    """axe = 'Y' (horizontal, vers +Y) ou 'Z' (vertical, vers +Z) ; centre = (x, y, z) de la base."""
    c = pt(*centre)
    r = m(rayon)
    if axe == 'Y':
        u, v, d = XYZ.BasisZ, XYZ.BasisX, XYZ.BasisY
    else:
        u, v, d = XYZ.BasisX, XYZ.BasisY, XYZ.BasisZ
    lp = CurveLoop()
    lp.Append(Arc.Create(c, r, 0.0, math.pi, u, v))
    lp.Append(Arc.Create(c, r, math.pi, 2.0 * math.pi, u, v))
    return GeometryCreationUtilities.CreateExtrusionGeometry(loops(lp), d, m(longueur), opts)


def materiau(nom, rgb, transparence):
    for mat in FilteredElementCollector(doc).OfClass(Material):
        if mat.Name == nom:
            return mat.Id
    mid = Material.Create(doc, nom)
    mat = doc.GetElement(mid)
    mat.Color = Color(rgb[0], rgb[1], rgb[2])
    mat.Transparency = transparence
    return mid


crees = []


def poser(nom, solides):
    ds = DirectShape.CreateElement(doc, ElementId(BuiltInCategory.OST_GenericModel))
    ds.ApplicationId = APP_ID
    ds.ApplicationDataId = APP_DATA
    geo = List[GeometryObject]()
    for s in solides:
        geo.Add(s)
    ds.SetShape(geo)
    try:
        ds.SetName(nom)
    except Exception:
        pass
    p = ds.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
    if p is not None and not p.IsReadOnly:
        p.Set('Mini-barrage - ' + nom)
    crees.append(nom)
    return ds


def supprimer_anciens():
    ids = List[ElementId]()
    for ds in FilteredElementCollector(doc).OfClass(DirectShape):
        if ds.ApplicationId == APP_ID:
            ids.Add(ds.Id)
    if ids.Count > 0:
        doc.Delete(ids)
    return ids.Count


def construire():
    beton = SolidOptions(materiau('DanCI - Beton barrage', (170, 168, 160), 0), ElementId.InvalidElementId)
    acier = SolidOptions(materiau('DanCI - Acier conduite', (70, 90, 110), 0), ElementId.InvalidElementId)
    eau = SolidOptions(materiau('DanCI - Eau retenue', (40, 110, 190), 60), ElementId.InvalidElementId)
    machine = SolidOptions(materiau('DanCI - Groupe turbine', (200, 120, 30), 0), ElementId.InvalidElementId)

    # 1. Corps du barrage : deux plots non deversants
    profil_plein = [(Y_TALON, 0.0), (Y_PIED, 0.0), (y_aval(H), H), (y_amont(H), H)]
    poser('Plot rive gauche', [prisme_x(profil_plein, 0.0, X_EVAC_0, beton)])
    poser('Plot rive droite', [prisme_x(profil_plein, X_EVAC_1, L, beton)])

    # 2. Plot evacuateur (seuil abaisse)
    profil_seuil = [(Y_TALON, 0.0), (Y_PIED, 0.0), (y_aval(Z_SEUIL), Z_SEUIL), (y_amont(Z_SEUIL), Z_SEUIL)]
    poser('Evacuateur de crues - seuil', [prisme_x(profil_seuil, X_EVAC_0, X_EVAC_1, beton)])

    # 3. Parafouille sous le talon amont
    poser('Parafouille', [boite(0.0, L, Y_TALON, Y_TALON + 1.0, -1.5, 0.0, beton)])

    # 4. Garde-corps de crete (beton, 1,0 m) sur les plots non deversants
    gc = []
    for (xa, xb) in ((0.0, X_EVAC_0), (X_EVAC_1, L)):
        gc.append(boite(xa, xb, 0.0, 0.25, H, H + 1.0, beton))
        gc.append(boite(xa, xb, B_CRETE - 0.25, B_CRETE, H, H + 1.0, beton))
    poser('Garde-corps de crete', gc)

    # 5. Passerelle sur l'evacuateur (continuite de la crete)
    poser('Passerelle evacuateur', [boite(X_EVAC_0, X_EVAC_1, 0.0, B_CRETE, H - 0.3, H, beton)])

    # 6. Bassin de dissipation, seuil terminal et bajoyers
    lg_bassin = max(2.0 * H, 8.0)
    y_fin = Y_PIED + lg_bassin
    poser('Bassin de dissipation', [
        boite(X_EVAC_0, X_EVAC_1, Y_PIED - 1.0, y_fin, -0.8, 0.0, beton),
        boite(X_EVAC_0, X_EVAC_1, y_fin - 0.6, y_fin, 0.0, 0.8, beton),
    ])
    h_baj = max(LAME + 2.0, 3.0)
    y_baj0 = y_aval(min(h_baj, Z_SEUIL))
    poser('Bajoyers', [
        boite(X_EVAC_0 - 0.4, X_EVAC_0, y_baj0, y_fin, -0.8, h_baj, beton),
        boite(X_EVAC_1, X_EVAC_1 + 0.4, y_baj0, y_fin, -0.8, h_baj, beton),
    ])

    # 7. Prise d'eau (tour accolee au parement amont, plot rive gauche)
    x_pe0 = min(3.0, max(X_EVAC_0 - 4.0, 0.5))
    x_pe1 = x_pe0 + 3.0
    x_axe = (x_pe0 + x_pe1) / 2.0
    poser("Prise d'eau", [boite(x_pe0, x_pe1, Y_TALON - 2.6, y_amont(0.0) + 0.2, 0.0, H, beton)])

    # 8. Conduite forcee (DN 1000) a travers le plot, vers la centrale
    y_cent0 = Y_PIED + 2.0
    y_cent1 = y_cent0 + 7.0
    z_axe = 1.5
    y_dep = Y_TALON - 2.0
    poser('Conduite forcee DN1000', [cylindre((x_axe, y_dep, z_axe), 0.5, 'Y', (y_cent0 + 3.0) - y_dep, acier)])

    # 9. Centrale : radier, murs, toiture
    xc0 = max(x_axe - 4.0, 0.0)
    xc1 = xc0 + 8.0
    hc = 5.0
    ep = 0.3
    poser('Centrale - radier', [boite(xc0, xc1, y_cent0, y_cent1, -0.5, 0.0, beton)])
    poser('Centrale - murs', [
        boite(xc0, xc1, y_cent0, y_cent0 + ep, 0.0, hc, beton),
        boite(xc0, xc1, y_cent1 - ep, y_cent1, 0.0, hc, beton),
        boite(xc0, xc0 + ep, y_cent0 + ep, y_cent1 - ep, 0.0, hc, beton),
        boite(xc1 - ep, xc1, y_cent0 + ep, y_cent1 - ep, 0.0, hc, beton),
    ])
    poser('Centrale - toiture', [boite(xc0 - 0.3, xc1 + 0.3, y_cent0 - 0.3, y_cent1 + 0.3, hc, hc + 0.25, beton)])

    # 10. Groupe : turbine (spirale simplifiee) + alternateur
    y_turb = y_cent0 + 3.0
    poser('Turbine', [cylindre((x_axe, y_turb + 0.6, 0.0), 1.1, 'Z', 2.2, machine)])
    poser('Alternateur', [cylindre((x_axe, y_turb + 0.6, 2.2), 0.8, 'Z', 1.4, machine)])

    # 11. Canal de fuite (restitution a la riviere)
    yf0 = y_cent1
    yf1 = yf0 + 8.0
    poser('Canal de fuite', [
        boite(x_axe - 1.5, x_axe + 1.5, yf0, yf1, -1.3, -0.9, beton),
        boite(x_axe - 1.8, x_axe - 1.5, yf0, yf1, -1.3, 0.5, beton),
        boite(x_axe + 1.5, x_axe + 1.8, yf0, yf1, -1.3, 0.5, beton),
    ])

    # 12. Retenue a la cote normale (seuil de l'evacuateur)
    profil_eau = [(-40.0, 0.0), (Y_TALON, 0.0), (y_amont(Z_SEUIL), Z_SEUIL), (-40.0, Z_SEUIL)]
    poser('Retenue (RN)', [prisme_x(profil_eau, 0.0, L, eau)])


def rapport():
    sn = stabilite(Z_SEUIL)
    sp = stabilite(Z_PHE)
    pkw, hn = puissance()
    q_evac = C_DEVERSOIR * L_EVAC * LAME ** 1.5
    lignes = [
        'MINI-BARRAGE - AVANT-PROJET',
        'H = %.2f m | crete L = %.2f m, b = %.2f m | fruits amont %.2f / aval %.2f'
        % (H, L, B_CRETE, FRUIT_AMONT, FRUIT_AVAL),
        'Base = %.2f m | RN = %.2f m | PHE = %.2f m | crete = %.2f m (cotes / fondation)'
        % (sn['base'], Z_SEUIL, Z_PHE, H),
        'Evacuateur : %.2f m, lame %.2f m -> Q ~ %.1f m3/s' % (L_EVAC, LAME, q_evac),
    ]
    for titre, s in (('RN', sn), ('PHE', sp)):
        lignes.append(
            '%s : W=%.0f P=%.0f U=%.0f kN/m | glissement %.2f (>=%s) | renversement %.2f (>=1.5) | '
            'tiers central %s | sigma %.0f / %.0f kPa'
            % (titre, s['W'], s['P'], s['U'], s['FS_glissement'], '1.5' if titre == 'RN' else '1.3',
               s['FS_renversement'], 'OK' if s['tiers_central'] else 'NON',
               s['sigma_max'], s['sigma_min']))
    lignes.append('Puissance indicative : Q = %.2f m3/s, Hn = %.2f m -> P ~ %.0f kW' % (Q_TURB, hn, pkw))
    lignes.append('Avant-projet : a verifier par l\'ingenieur responsable (geotechnique, crue, sismique).')
    return lignes


try:
    TransactionManager.Instance.EnsureInTransaction(doc)
    n_supp = supprimer_anciens()
    construire()
    TransactionManager.Instance.TransactionTaskDone()
    OUT = rapport() + ['Elements crees : %d (anciens supprimes : %d)' % (len(crees), n_supp)] + crees
except Exception as e:
    TransactionManager.Instance.ForceCloseTransaction()
    OUT = 'ERREUR : ' + str(e) + '\n' + traceback.format_exc()
