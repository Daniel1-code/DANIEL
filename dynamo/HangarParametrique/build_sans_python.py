# -*- coding: utf-8 -*-
"""Génère HangarSansPython.dyn : hangar paramétrique SANS nœud Python.

Uniquement des nœuds livrés avec Dynamo (curseurs, interrupteurs, listes
déroulantes Revit et un bloc de code DesignScript) : le graphe marche dans
Revit 2026 et 2027 sans moteur Python ni package.

Éléments créés avec les familles / types système Revit choisis :
poteaux, fermes (portique, Pratt, Howe, Warren), pannes, contreventements,
potelets de pignon, lisses, murs (bardage), dalle, couverture par extrusion.
"""
import io
import json
import os
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))

# (variable, libellé Player, type, défaut, min, max, pas)
# type : 'd' curseur réel, 'i' curseur entier, 'b' oui/non, 'sel:<Classe>' liste Revit
# L'ordre alphabétique des variables = ordre d'apparition dans le bloc de code
# = ordre des ports d'entrée (les ports sont reliés par leur rang).
INPUTS = [
    ('a01_longueur',          u"Longueur du hangar (m)",                    'd', 40.0, 5.0, 150.0, 0.5),
    ('a02_portee',            u"Portée / largeur (m)",                      'd', 20.0, 5.0, 60.0, 0.5),
    ('a03_hauteur_poteaux',   u"Hauteur des poteaux (m)",                   'd', 7.0, 2.0, 20.0, 0.1),
    ('a04_pente',             u"Pente de toiture (°)",                      'd', 11.0, 2.0, 45.0, 0.5),
    ('a05_entraxe_portiques', u"Entraxe des portiques (m)",                 'd', 5.0, 2.0, 12.0, 0.1),
    ('a06_entraxe_pannes',    u"Entraxe des pannes (m)",                    'd', 1.5, 0.5, 4.0, 0.05),
    ('a07_type_ferme',        u"Ferme : 0 portique (traverses), 1 Pratt, 2 Howe, 3 Warren", 'i', 0, 0, 3, 1),
    ('a08_panneaux',          u"Panneaux par ferme (treillis)",             'i', 8, 2, 24, 2),
    ('a09_debord',            u"Débord de toiture (m)",                     'd', 0.5, 0.0, 2.0, 0.05),
    ('a10_hauteur_pannes',    u"Hauteur des pannes (mm)",                   'd', 140.0, 50.0, 400.0, 5.0),
    ('a11_entraxe_potelets',  u"Entraxe des potelets de pignon (m)",        'd', 5.0, 2.0, 10.0, 0.1),
    ('a12_entraxe_lisses',    u"Entraxe des lisses de bardage (m)",         'd', 1.8, 0.8, 3.0, 0.05),
    ('a13_decalage_parois',   u"Murs : décalage vers l'extérieur des poteaux (m)", 'd', 0.25, 0.0, 1.0, 0.01),
    ('a14_origine_x',         u"Origine X (m)",                             'd', 0.0, -200.0, 200.0, 0.5),
    ('a15_origine_y',         u"Origine Y (m)",                             'd', 0.0, -200.0, 200.0, 0.5),
    ('a16_unite',             u"Unité de longueur du projet : 0 mm, 1 cm, 2 m", 'i', 0, 0, 2, 1),
    ('a17_avec_poteaux',      u"Poteaux",                                   'b', True),
    ('a18_avec_fermes',       u"Fermes / traverses",                        'b', True),
    ('a19_avec_pannes',       u"Pannes",                                    'b', True),
    ('a20_avec_cv',           u"Contreventements (travées d'extrémité)",    'b', True),
    ('a21_avec_potelets',     u"Potelets de pignon",                        'b', True),
    ('a22_avec_lisses',       u"Lisses de bardage",                         'b', True),
    ('a23_avec_murs',         u"Murs / bardage",                            'b', True),
    ('a24_avec_dalle',        u"Dalle",                                     'b', True),
    ('a25_avec_toit',         u"Couverture",                                'b', True),
    ('a26_niveau',            u"Niveau",                                    'sel:Levels'),
    ('a27_type_poteaux',      u"Type des poteaux",                          'sel:StructuralColumnTypes'),
    ('a28_type_fermes',       u"Type des fermes / traverses",               'sel:StructuralFramingTypes'),
    ('a29_type_pannes',       u"Type des pannes",                           'sel:StructuralFramingTypes'),
    ('a30_type_cv',           u"Type des contreventements",                 'sel:StructuralFramingTypes'),
    ('a31_type_potelets',     u"Type des potelets",                         'sel:StructuralColumnTypes'),
    ('a32_type_lisses',       u"Type des lisses",                           'sel:StructuralFramingTypes'),
    ('a33_type_murs',         u"Type de mur (bardage)",                     'sel:WallTypes'),
    ('a34_type_dalle',        u"Type de dalle",                             'sel:FloorTypes'),
    ('a35_type_toit',         u"Type de toit (couverture)",                 'sel:RoofTypes'),
]

CODE = u"""// Hangar paramétrique SANS Python (DesignScript, nœuds Dynamo de base)
// Toutes les cotes des curseurs sont en metres, f convertit vers l unite du projet.
// Repère : X = longueur (portiques), Y = portée, Z = hauteur depuis le niveau.
def pt(x, y, z, ox, oy, z0, f) {
    return Point.ByCoordinates((ox + x) * f, (oy + y) * f, z0 + z * f);
}
def ln(a, b) {
    return Line.ByStartPointEndPoint(a, b);
}
def nbOk(e : var[]..[]) {
    return List.Count(List.Clean(List.Flatten([e], -1), false));
}

def zr(y, W, He, R) {
    return He + R * (1 - Math.Abs(y - W / 2) / (W / 2));
}

L = a01_longueur + 0 * (a02_portee + a03_hauteur_poteaux + a04_pente + a05_entraxe_portiques + a06_entraxe_pannes + a07_type_ferme + a08_panneaux + a09_debord + a10_hauteur_pannes + a11_entraxe_potelets + a12_entraxe_lisses + a13_decalage_parois + a14_origine_x + a15_origine_y + a16_unite);
bOk = [a17_avec_poteaux, a18_avec_fermes, a19_avec_pannes, a20_avec_cv, a21_avec_potelets, a22_avec_lisses, a23_avec_murs, a24_avec_dalle, a25_avec_toit];
types = [a26_niveau, a27_type_poteaux, a28_type_fermes, a29_type_pannes, a30_type_cv, a31_type_potelets, a32_type_lisses, a33_type_murs, a34_type_dalle, a35_type_toit];

W = a02_portee;
He = a03_hauteur_poteaux;
R = W / 2 * Math.Tan(a04_pente);
Hr = He + R;
hp = a10_hauteur_pannes / 1000;
deb = a09_debord;
ox = a14_origine_x;
oy = a15_origine_y;
f = a16_unite == 1 ? 100 : (a16_unite == 2 ? 1 : 1000);
niv = a26_niveau;
z0 = niv.ProjectElevation;
nFr = Math.Max(1, Math.Round(L / a05_entraxe_portiques));

// ---- Poteaux de portique ----
lPoteaux = [Imperative] {
    r1 = [];
    i1 = 0;
    while (i1 <= nFr) {
        x1 = L * i1 / nFr;
        r1 = List.AddItemToEnd(ln(pt(x1, 0, 0, ox, oy, z0, f), pt(x1, 0, He, ox, oy, z0, f)), r1);
        r1 = List.AddItemToEnd(ln(pt(x1, W, 0, ox, oy, z0, f), pt(x1, W, He, ox, oy, z0, f)), r1);
        i1 = i1 + 1;
    }
    return r1;
};

// ---- Fermes : 0 portique (2 traverses), 1 Pratt, 2 Howe, 3 Warren ----
lFermes = [Imperative] {
    r2 = [];
    kd = a07_type_ferme;
    np = a08_panneaux;
    if (np < 2) {
        np = 2;
    }
    if (np % 2 == 1) {
        np = np + 1;
    }
    mid = np / 2;
    eps = 0.001;
    i2 = 0;
    while (i2 <= nFr) {
        x2 = L * i2 / nFr;
        // traverses (membrure supérieure)
        r2 = List.AddItemToEnd(ln(pt(x2, 0, He, ox, oy, z0, f), pt(x2, W / 2, Hr, ox, oy, z0, f)), r2);
        r2 = List.AddItemToEnd(ln(pt(x2, W / 2, Hr, ox, oy, z0, f), pt(x2, W, He, ox, oy, z0, f)), r2);
        if (kd > 0) {
            // entrait (membrure inférieure)
            r2 = List.AddItemToEnd(ln(pt(x2, 0, He, ox, oy, z0, f), pt(x2, W, He, ox, oy, z0, f)), r2);
            k2 = 1;
            while (k2 < np) {
                yk = W * k2 / np;
                if (kd != 3) {
                    // montants (légèrement décalés : une poutre ne peut pas être verticale)
                    r2 = List.AddItemToEnd(ln(pt(x2, yk, He, ox, oy, z0, f), pt(x2, yk + eps, zr(yk, W, He, R), ox, oy, z0, f)), r2);
                }
                k2 = k2 + 1;
            }
            k3 = 0;
            while (k3 < np) {
                ya = W * k3 / np;
                yb = W * (k3 + 1) / np;
                za = zr(ya, W, He, R);
                zb = zr(yb, W, He, R);
                gauche = k3 < mid;
                // diagonale : (ya, haut) -> (yb, bas) ou (ya, bas) -> (yb, haut)
                descend = true;
                if (kd == 1) {
                    descend = gauche;
                } elseif (kd == 2) {
                    descend = !gauche;
                } else {
                    descend = (k3 % 2 == 1);
                }
                if (descend) {
                    if (za - He > 0.01) {
                        r2 = List.AddItemToEnd(ln(pt(x2, ya, za, ox, oy, z0, f), pt(x2, yb, He, ox, oy, z0, f)), r2);
                    }
                } else {
                    if (zb - He > 0.01) {
                        r2 = List.AddItemToEnd(ln(pt(x2, ya, He, ox, oy, z0, f), pt(x2, yb, zb, ox, oy, z0, f)), r2);
                    }
                }
                k3 = k3 + 1;
            }
        }
        i2 = i2 + 1;
    }
    return r2;
};

// ---- Pannes : posées sur les traverses, du débord ouest au débord est ----
lPannes = [Imperative] {
    r3 = [];
    lr = Math.Sqrt((W / 2) * (W / 2) + R * R);
    n3 = Math.Max(1, Math.Ceiling(lr / a06_entraxe_pannes));
    j3 = 0;
    while (j3 <= n3) {
        y3 = (W / 2) * j3 / n3;
        z3 = zr(y3, W, He, R) + hp;
        r3 = List.AddItemToEnd(ln(pt(0 - deb, y3, z3, ox, oy, z0, f), pt(L + deb, y3, z3, ox, oy, z0, f)), r3);
        if (j3 < n3) {
            r3 = List.AddItemToEnd(ln(pt(0 - deb, W - y3, z3, ox, oy, z0, f), pt(L + deb, W - y3, z3, ox, oy, z0, f)), r3);
        }
        j3 = j3 + 1;
    }
    return r3;
};

// ---- Contreventements : croix en toiture et en long-pans, travées d extrémité ----
lCv = [Imperative] {
    r4 = [];
    bays = [0, nFr - 1];
    if (nFr < 2) {
        bays = [0];
    }
    for (b4 in bays) {
        xa = L * b4 / nFr;
        xb = L * (b4 + 1) / nFr;
        // poutre au vent : une croix par versant
        r4 = List.AddItemToEnd(ln(pt(xa, 0, He, ox, oy, z0, f), pt(xb, W / 2, Hr, ox, oy, z0, f)), r4);
        r4 = List.AddItemToEnd(ln(pt(xb, 0, He, ox, oy, z0, f), pt(xa, W / 2, Hr, ox, oy, z0, f)), r4);
        r4 = List.AddItemToEnd(ln(pt(xa, W, He, ox, oy, z0, f), pt(xb, W / 2, Hr, ox, oy, z0, f)), r4);
        r4 = List.AddItemToEnd(ln(pt(xb, W, He, ox, oy, z0, f), pt(xa, W / 2, Hr, ox, oy, z0, f)), r4);
        // palées de long-pan : croix de Saint-André
        for (y4 in [0, W]) {
            r4 = List.AddItemToEnd(ln(pt(xa, y4, 0, ox, oy, z0, f), pt(xb, y4, He, ox, oy, z0, f)), r4);
            r4 = List.AddItemToEnd(ln(pt(xb, y4, 0, ox, oy, z0, f), pt(xa, y4, He, ox, oy, z0, f)), r4);
        }
    }
    return r4;
};

// ---- Potelets de pignon (jusque sous la traverse) ----
lPotelets = [Imperative] {
    r5 = [];
    m5 = Math.Max(1, Math.Ceiling(W / a11_entraxe_potelets));
    k5 = 1;
    while (k5 < m5) {
        y5 = W * k5 / m5;
        h5 = zr(y5, W, He, R) - 0.2;
        for (x5 in [0, L]) {
            r5 = List.AddItemToEnd(ln(pt(x5, y5, 0, ox, oy, z0, f), pt(x5, y5, h5, ox, oy, z0, f)), r5);
        }
        k5 = k5 + 1;
    }
    return r5;
};

// ---- Lisses de bardage (long-pans et pignons, sous la sablière) ----
lLisses = [Imperative] {
    r6 = [];
    zb6 = 0.3;
    zt6 = He - 0.15;
    n6 = Math.Max(1, Math.Ceiling((zt6 - zb6) / a12_entraxe_lisses));
    d6 = a13_decalage_parois / 2;
    j6 = 0;
    while (j6 <= n6) {
        z6 = zb6 + (zt6 - zb6) * j6 / n6;
        r6 = List.AddItemToEnd(ln(pt(0, 0 - d6, z6, ox, oy, z0, f), pt(L, 0 - d6, z6, ox, oy, z0, f)), r6);
        r6 = List.AddItemToEnd(ln(pt(0, W + d6, z6, ox, oy, z0, f), pt(L, W + d6, z6, ox, oy, z0, f)), r6);
        r6 = List.AddItemToEnd(ln(pt(0 - d6, 0, z6, ox, oy, z0, f), pt(0 - d6, W, z6, ox, oy, z0, f)), r6);
        r6 = List.AddItemToEnd(ln(pt(L + d6, 0, z6, ox, oy, z0, f), pt(L + d6, W, z6, ox, oy, z0, f)), r6);
        j6 = j6 + 1;
    }
    return r6;
};

// ---- Murs (bardage), tracés dans le sens horaire : face extérieure dehors ----
dm = a13_decalage_parois;
pm = [pt(0 - dm, 0 - dm, 0, ox, oy, z0, f), pt(0 - dm, W + dm, 0, ox, oy, z0, f),
      pt(L + dm, W + dm, 0, ox, oy, z0, f), pt(L + dm, 0 - dm, 0, ox, oy, z0, f)];
lMurs = [ln(pm[0], pm[1]), ln(pm[1], pm[2]), ln(pm[2], pm[3]), ln(pm[3], pm[0])];

// ---- Dalle (contour sur l axe des poteaux) ----
cDalle = PolyCurve.ByPoints([pt(0, 0, 0, ox, oy, z0, f), pt(L, 0, 0, ox, oy, z0, f),
                             pt(L, W, 0, ox, oy, z0, f), pt(0, W, 0, ox, oy, z0, f)], true);

// ---- Couverture : toit par extrusion, profil à deux pentes posé sur les pannes ----
yd = deb;
zd = He + hp - deb * R / (W / 2);
profil = PolyCurve.ByPoints([pt(L / 2, 0 - yd, zd, ox, oy, z0, f), pt(L / 2, W / 2, Hr + hp, ox, oy, z0, f),
                             pt(L / 2, W + yd, zd, ox, oy, z0, f)], false);
// longueur d extrusion : en pieds (unité interne de Revit), de part et d autre du plan
ext = (L / 2 + deb) / 0.3048;

// ---- Création des éléments Revit (types choisis dans les listes déroulantes) ----
// Interrupteur : List.TakeItems garde toute la liste (oui) ou aucun élément (non)
poteaux = Revit.Elements.StructuralFraming.ColumnByCurve(List.TakeItems(lPoteaux, a17_avec_poteaux ? 100000 : 0), niv, a27_type_poteaux);
fermes = Revit.Elements.StructuralFraming.BeamByCurve(List.TakeItems(lFermes, a18_avec_fermes ? 100000 : 0), niv, a28_type_fermes);
pannes = Revit.Elements.StructuralFraming.BeamByCurve(List.TakeItems(lPannes, a19_avec_pannes ? 100000 : 0), niv, a29_type_pannes);
cv = Revit.Elements.StructuralFraming.BraceByCurve(List.TakeItems(lCv, a20_avec_cv ? 100000 : 0), niv, a30_type_cv);
potelets = Revit.Elements.StructuralFraming.ColumnByCurve(List.TakeItems(lPotelets, a21_avec_potelets ? 100000 : 0), niv, a31_type_potelets);
lisses = Revit.Elements.StructuralFraming.BeamByCurve(List.TakeItems(lLisses, a22_avec_lisses ? 100000 : 0), niv, a32_type_lisses);
murs = Revit.Elements.Wall.ByCurveAndHeight(List.TakeItems(lMurs, a23_avec_murs ? 100000 : 0), He * f, niv, a33_type_murs);
dalle = Revit.Elements.Floor.ByOutlineTypeAndLevel(List.TakeItems([cDalle], a24_avec_dalle ? 100000 : 0), a34_type_dalle, niv);
rpA = List.TakeItems([pt(L / 2, 0, 0, ox, oy, z0, f)], a25_avec_toit ? 100000 : 0);
rpB = List.TakeItems([pt(L / 2, W, 0, ox, oy, z0, f)], a25_avec_toit ? 100000 : 0);
plan = Revit.Elements.ReferencePlane.ByStartPointEndPoint(rpA, rpB);
toit = Revit.Elements.Roof.ByOutlineExtrusionTypeAndLevel(profil, a35_type_toit, niv, plan, 0 - ext, ext);

nb = [a17_avec_poteaux ? List.Count(lPoteaux) : 0, a18_avec_fermes ? List.Count(lFermes) : 0,
      a19_avec_pannes ? List.Count(lPannes) : 0, a20_avec_cv ? List.Count(lCv) : 0,
      a21_avec_potelets ? List.Count(lPotelets) : 0, a22_avec_lisses ? List.Count(lLisses) : 0];
rapport = "Hangar " + L + " x " + W + " m - poteaux " + He + " m - faitage " + (Math.Round(Hr * 100) / 100) + " m - " + (nFr + 1) + " portiques - barres : poteaux " + nb[0] + ", fermes " + nb[1] + ", pannes " + nb[2] + ", contreventements " + nb[3] + ", potelets " + nb[4] + ", lisses " + nb[5] + " --- CREES DANS REVIT : murs " + nbOk(murs) + ", dalle " + nbOk(dalle) + ", plan de ref " + nbOk(plan) + ", toit " + nbOk(toit) + ", poteaux " + nbOk(poteaux) + ", fermes " + nbOk(fermes);
"""


def uid(*parts):
    return uuid.uuid5(uuid.NAMESPACE_URL, "/".join(("hangar-sans-python",) + parts)).hex


def port(pid, name, desc):
    return {"Id": pid, "Name": name, "Description": desc, "UsingDefaultValue": False,
            "Level": 2, "UseLevels": False, "KeepListStructure": False}


def fmt(x):
    if isinstance(x, bool):
        return "true" if x else "false"
    return "%g" % x


def build():
    cb_id = uid("cb")
    nodes, views, conns, meta = [], [], [], []
    cb_inputs = []
    for i, spec in enumerate(INPUTS):
        var, label, kind = spec[0], spec[1], spec[2]
        nid, oid = uid("in", var), uid("in", var, "out")
        name = u"%02d · %s" % (i + 1, label)
        if kind.startswith('sel:'):
            cls = kind.split(':', 1)[1]
            nodes.append({"ConcreteType": "DSRevitNodesUI.%s, DSRevitNodesUI" % cls,
                          "SelectedIndex": 0, "SelectedString": "", "NodeType": "ExtensionNode",
                          "Id": nid, "Inputs": [], "Outputs": [port(oid, cls, u"Élément choisi")],
                          "Replication": "Disabled", "Description": u"Liste déroulante Revit"})
            meta.append({"Id": nid, "Name": name, "Type": "selection", "Type2": "dropdownSelection",
                         "Value": "", "Description": label, "SelectedIndex": 0})
        elif kind == 'b':
            d = spec[3]
            nodes.append({"ConcreteType": "CoreNodeModels.Input.BoolSelector, CoreNodeModels",
                          "NodeType": "BooleanInputNode", "InputValue": bool(d),
                          "Id": nid, "Inputs": [], "Outputs": [port(oid, "", "Boolean")],
                          "Replication": "Disabled", "Description": "Enables selection between True and False"})
            meta.append({"Id": nid, "Name": name, "Type": "boolean", "Type2": "boolean",
                         "Value": fmt(bool(d)), "Description": label, "SelectedIndex": 0})
        elif kind == 'i':
            d, lo, hi, st = spec[3:7]
            nodes.append({"ConcreteType": "CoreNodeModels.Input.IntegerSlider, CoreNodeModels",
                          "NumberType": "Integer", "MaximumValue": int(hi), "MinimumValue": int(lo),
                          "StepValue": int(st), "InputValue": int(d), "NodeType": "NumberInputNode",
                          "Id": nid, "Inputs": [], "Outputs": [port(oid, "", "Int64")],
                          "Replication": "Disabled", "Description": u"Génère des valeurs entières"})
            meta.append({"Id": nid, "Name": name, "Type": "number", "Type2": "number",
                         "Value": fmt(int(d)), "MaximumValue": int(hi), "MinimumValue": int(lo),
                         "StepValue": int(st), "NumberType": "Integer", "Description": label,
                         "SelectedIndex": 0})
        else:
            d, lo, hi, st = spec[3:7]
            nodes.append({"ConcreteType": "CoreNodeModels.Input.DoubleSlider, CoreNodeModels",
                          "NumberType": "Double", "MaximumValue": float(hi), "MinimumValue": float(lo),
                          "StepValue": float(st), "InputValue": float(d), "NodeType": "NumberInputNode",
                          "Id": nid, "Inputs": [], "Outputs": [port(oid, "", "Double")],
                          "Replication": "Disabled", "Description": "Produces numeric values"})
            meta.append({"Id": nid, "Name": name, "Type": "number", "Type2": "number",
                         "Value": fmt(float(d)), "MaximumValue": float(hi), "MinimumValue": float(lo),
                         "StepValue": float(st), "NumberType": "Double", "Description": label,
                         "SelectedIndex": 0})
        views.append({"Id": nid, "Name": name, "IsSetAsInput": True, "IsSetAsOutput": False,
                      "Excluded": False, "ShowGeometry": False, "X": 0.0, "Y": 90.0 * i})
        pid = uid("cb", "in", var)
        cb_inputs.append(port(pid, var, var))
        conns.append({"Start": oid, "End": pid, "Id": uid("wire", var), "IsHidden": "False"})

    # Ports de sortie du bloc de code : une par instruction d'affectation de
    # premier niveau (Dynamo les recrée au chargement ; seuls les identifiants
    # comptent pour les liaisons, il n'y en a pas en sortie).
    cb_out = [port(uid("cb", "out", "rapport"), "rapport", u"Compte rendu")]
    nodes.append({"ConcreteType": "Dynamo.Graph.Nodes.CodeBlockNodeModel, DynamoCore",
                  "Code": CODE, "Id": cb_id, "NodeType": "CodeBlockNode",
                  "Inputs": cb_inputs, "Outputs": cb_out, "Replication": "Disabled",
                  "Description": u"Hangar paramétrique (DesignScript, sans Python)"})
    views.append({"Id": cb_id, "Name": u"Hangar sans Python (calcul + création Revit)",
                  "IsSetAsInput": False, "IsSetAsOutput": True, "Excluded": False,
                  "ShowGeometry": True, "X": 700.0, "Y": 0.0})
    return {
        "Uuid": str(uuid.uuid5(uuid.NAMESPACE_URL, "hangar-sans-python/graph")),
        "IsCustomNode": False,
        "Description": (u"Hangar paramétrique SANS Python : curseurs + types Revit choisis dans les "
                        u"listes déroulantes. Marche dans Revit 2026 et 2027 sans moteur Python."),
        "Name": u"Hangar paramétrique (sans Python)",
        "ElementResolver": {"ResolutionMap": {}},
        "Inputs": meta,
        "Outputs": [{"Id": cb_id, "Name": u"Compte rendu", "Type": "unknown", "InitialValue": "",
                     "Description": u"Dimensions et nombre de barres créées"}],
        "Nodes": nodes,
        "Connectors": conns,
        "Dependencies": [],
        "NodeLibraryDependencies": [],
        "EnableLegacyPolyCurveBehavior": True,
        "Thumbnail": "",
        "GraphDocumentationURL": None,
        "ExtensionWorkspaceData": [],
        "Author": "",
        "Linting": {"activeLinter": "None", "activeLinterId": "7b75fb44-43fd-4631-a878-29f4d5d8399a",
                    "warningCount": 0, "errorCount": 0},
        "Bindings": [],
        "View": {
            "Dynamo": {"ScaleFactor": 0.01, "HasRunWithoutCrash": True, "IsVisibleInDynamoLibrary": True,
                       "Version": "3.7.0.11777", "RunType": "Manual", "RunPeriod": "1000"},
            "Camera": {"Name": "_Background Preview", "EyeX": -17.0, "EyeY": 24.0, "EyeZ": 50.0,
                       "LookX": 12.0, "LookY": -13.0, "LookZ": -58.0, "UpX": 0.0, "UpY": 1.0, "UpZ": 0.0},
            "ConnectorPins": [], "NodeViews": views, "Annotations": [],
            "X": 0.0, "Y": 0.0, "Zoom": 0.5,
        },
    }


if __name__ == '__main__':
    out = os.path.join(HERE, 'HangarSansPython.dyn')
    with io.open(out, 'w', encoding='utf-8') as fo:
        fo.write(json.dumps(build(), ensure_ascii=False, indent=2))
    print(u"Écrit : " + out)
