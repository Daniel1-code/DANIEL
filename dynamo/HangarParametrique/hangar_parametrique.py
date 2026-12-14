# -*- coding: utf-8 -*-
"""
Hangar paramétrique - Revit 2026 / Dynamo 3.x (CPython3 ou PythonNet3)

Script embarqué dans HangarParametrique.dyn. Il s'exécute depuis Dynamo Player :
l'utilisateur ne voit qu'une petite fenêtre de saisie (WinForms), jamais le graphe.

Fonctionnement :
  1. Une fenêtre s'ouvre, pré-remplie avec les dernières valeurs utilisées.
  2. L'utilisateur modifie longueur, portée, hauteurs, entraxe des portiques, etc.
     Un aperçu (coupe + plan) se met à jour en direct.
  3. « Générer / Mettre à jour » : l'ancien hangar (repéré par le commentaire
     HANGAR_PARAMETRIQUE) est supprimé puis reconstruit avec les nouvelles cotes.
     « Supprimer le hangar » : retire le hangar du modèle.

Éléments créés : dalle, 2 longs pans, 2 pignons (profil à deux pentes),
toiture par extrusion à deux versants avec débord, portes (ouvertures) en
pignon et poteaux structurels aux portiques (si une famille est choisie).
"""

import clr
import os
import json
import math
import traceback

clr.AddReference('System')
clr.AddReference('System.Drawing')
clr.AddReference('System.Windows.Forms')
import System
import System.Drawing as SD
import System.Drawing.Drawing2D as D2D
import System.Windows.Forms as WF

clr.AddReference('RevitAPI')
import Autodesk.Revit.DB as DB
from Autodesk.Revit.DB.Structure import StructuralType

clr.AddReference('RevitServices')
from RevitServices.Persistence import DocumentManager
from RevitServices.Transactions import TransactionManager

from System.Collections.Generic import List

doc = DocumentManager.Instance.CurrentDBDocument
uidoc = DocumentManager.Instance.CurrentUIDocument

TAG = "HANGAR_PARAMETRIQUE"
RP_NAME = "HANGAR_PARAMETRIQUE_PLAN"
NONE_LABEL = "(aucun)"

SETTINGS_DIR = os.path.join(os.environ.get('APPDATA', os.path.expanduser('~')), 'HangarParametrique')
SETTINGS_FILE = os.path.join(SETTINGS_DIR, 'parametres.json')

# --------------------------------------------------------------------------
# Paramètres numériques affichés dans la fenêtre : (clé, libellé, défaut)
# --------------------------------------------------------------------------
DIM_FIELDS = [
    ('longueur',   u"Longueur (m)",                40.0),
    ('largeur',    u"Largeur / portée (m)",        20.0),
    ('h_sabliere', u"Hauteur sablière (m)",         7.0),
    ('h_faitage',  u"Hauteur faîtage (m)",          9.0),
    ('entraxe',    u"Entraxe portiques (m)",        5.0),
    ('debord',     u"Débord de toiture (m)",        0.5),
]
DOOR_FIELDS = [
    ('porte_l',    u"Largeur porte (m)",            6.0),
    ('porte_h',    u"Hauteur porte (m)",            5.0),
]
POS_FIELDS = [
    ('origine_x',  u"Origine X (m)",                0.0),
    ('origine_y',  u"Origine Y (m)",                0.0),
]
DOOR_MODES = [u"Aucune", u"Pignon Ouest", u"Pignon Est", u"Les deux pignons"]


# --------------------------------------------------------------------------
# Utilitaires Revit
# --------------------------------------------------------------------------
def m2ft(v):
    return DB.UnitUtils.ConvertToInternalUnits(float(v), DB.UnitTypeId.Meters)


def ft2m(v):
    return DB.UnitUtils.ConvertFromInternalUnits(float(v), DB.UnitTypeId.Meters)


def elem_name(e):
    for bip in (DB.BuiltInParameter.ALL_MODEL_TYPE_NAME, DB.BuiltInParameter.SYMBOL_NAME_PARAM):
        try:
            p = e.get_Parameter(bip)
            if p is not None and p.AsString():
                return p.AsString()
        except Exception:
            pass
    try:
        return e.Name
    except Exception:
        return DB.Element.Name.__get__(e)


def level_name(l):
    try:
        return l.Name
    except Exception:
        return DB.Element.Name.__get__(l)


def collect_levels():
    lv = list(DB.FilteredElementCollector(doc).OfClass(DB.Level).ToElements())
    lv.sort(key=lambda l: l.ProjectElevation)
    return lv


def collect_wall_types():
    res = [w for w in DB.FilteredElementCollector(doc).OfClass(DB.WallType).ToElements()
           if w.Kind == DB.WallKind.Basic]
    res.sort(key=elem_name)
    return res


def collect_floor_types():
    res = []
    for f in DB.FilteredElementCollector(doc).OfClass(DB.FloorType).ToElements():
        try:
            if f.IsFoundationSlab:
                continue
        except Exception:
            pass
        res.append(f)
    res.sort(key=elem_name)
    return res


def collect_roof_types():
    res = list(DB.FilteredElementCollector(doc).OfClass(DB.RoofType).ToElements())
    res.sort(key=elem_name)
    return res


def collect_column_symbols():
    res = list(DB.FilteredElementCollector(doc)
               .OfCategory(DB.BuiltInCategory.OST_StructuralColumns)
               .OfClass(DB.FamilySymbol).ToElements())
    res.sort(key=lambda s: (s.FamilyName, elem_name(s)))
    return res


def symbol_label(s):
    return u"{0} : {1}".format(s.FamilyName, elem_name(s))


def tag_element(el):
    try:
        p = el.get_Parameter(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        if p is not None and not p.IsReadOnly:
            p.Set(TAG)
    except Exception:
        pass


def find_existing_ids():
    ids = []
    try:
        pid = DB.ElementId(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
        rule = DB.ParameterFilterRuleFactory.CreateEqualsRule(pid, TAG)
        flt = DB.ElementParameterFilter(rule)
        for e in DB.FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(flt):
            ids.append(e.Id)
    except Exception:
        for e in DB.FilteredElementCollector(doc).WhereElementIsNotElementType():
            try:
                p = e.get_Parameter(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
                if p is not None and p.AsString() == TAG:
                    ids.append(e.Id)
            except Exception:
                pass
    for rp in DB.FilteredElementCollector(doc).OfClass(DB.ReferencePlane).ToElements():
        try:
            if rp.Name == RP_NAME:
                ids.append(rp.Id)
        except Exception:
            pass
    return ids


def delete_existing():
    n = 0
    for eid in find_existing_ids():
        if doc.GetElement(eid) is None:
            continue  # déjà supprimé par dépendance
        try:
            doc.Delete(eid)
            n += 1
        except Exception:
            pass
    return n


def plan_view_for_refplane():
    v = None
    try:
        v = uidoc.ActiveView if uidoc is not None else doc.ActiveView
    except Exception:
        v = None
    if v is not None and not v.IsTemplate:
        return v
    for pv in DB.FilteredElementCollector(doc).OfClass(DB.ViewPlan).ToElements():
        if not pv.IsTemplate:
            return pv
    return None


def curve_list(points, closed=True):
    lst = List[DB.Curve]()
    n = len(points)
    rng = n if closed else n - 1
    for i in range(rng):
        lst.Add(DB.Line.CreateBound(points[i], points[(i + 1) % n]))
    return lst


# --------------------------------------------------------------------------
# Paramètres mémorisés
# --------------------------------------------------------------------------
def load_settings():
    try:
        with open(SETTINGS_FILE, 'r') as f:
            return json.load(f)
    except Exception:
        return {}


def save_settings(data):
    try:
        if not os.path.isdir(SETTINGS_DIR):
            os.makedirs(SETTINGS_DIR)
        with open(SETTINGS_FILE, 'w') as f:
            json.dump(data, f, indent=2)
    except Exception:
        pass


# --------------------------------------------------------------------------
# Lecture / validation des valeurs saisies
# --------------------------------------------------------------------------
def parse_num(txt):
    return float(str(txt).strip().replace(',', '.').replace(' ', ''))


def validate(v):
    """Retourne une liste de messages d'erreur (vide si tout est correct)."""
    err = []
    if v['longueur'] <= 0 or v['largeur'] <= 0:
        err.append(u"La longueur et la largeur doivent être > 0.")
    if v['longueur'] > 1000 or v['largeur'] > 500:
        err.append(u"Dimensions hors limites (longueur ≤ 1000 m, largeur ≤ 500 m).")
    if v['h_sabliere'] <= 0:
        err.append(u"La hauteur sablière doit être > 0.")
    if v['h_faitage'] < v['h_sabliere']:
        err.append(u"La hauteur au faîtage doit être ≥ la hauteur sablière.")
    if v['entraxe'] <= 0:
        err.append(u"L'entraxe des portiques doit être > 0.")
    if v['debord'] < 0:
        err.append(u"Le débord de toiture doit être ≥ 0.")
    if v['door_mode'] != 0:
        if v['porte_l'] <= 0 or v['porte_h'] <= 0:
            err.append(u"Les dimensions de porte doivent être > 0.")
        if v['porte_l'] > v['largeur'] - 0.4:
            err.append(u"La porte est trop large pour le pignon.")
        if v['porte_h'] > v['h_sabliere'] - 0.1:
            err.append(u"La porte doit rester sous la hauteur sablière.")
    return err


def frame_count(v):
    return max(1, int(round(v['longueur'] / v['entraxe'])))


# --------------------------------------------------------------------------
# Construction du hangar
# --------------------------------------------------------------------------
def attach_top(wall, target):
    """Attache le haut du mur à la toiture (API Revit 2024+)."""
    try:
        wall.AddAttachment(target.Id, DB.AttachmentLocation.Top)
        return True
    except Exception:
        return False


def build_hangar(v, level, wall_type, floor_type, roof_type, col_symbol):
    log = []
    x0, y0 = m2ft(v['origine_x']), m2ft(v['origine_y'])
    L, W = m2ft(v['longueur']), m2ft(v['largeur'])
    He, Hr = m2ft(v['h_sabliere']), m2ft(v['h_faitage'])
    ov = m2ft(v['debord'])
    has_ridge = (Hr - He) > 1e-3

    # Coins en plan (z = 0 provisoire ; les murs sont posés par niveau)
    def pt(x, y, z=0.0):
        return DB.XYZ(x, y, z)
    p00, p10 = pt(x0, y0), pt(x0 + L, y0)
    p11, p01 = pt(x0 + L, y0 + W), pt(x0, y0 + W)

    # ---- Murs : 4 murs rectangulaires posés sur le niveau -------------
    # Tracé horaire => face extérieure vers l'extérieur.
    # Pignons montés jusqu'au faîtage puis attachés à la toiture : Revit
    # découpe lui-même la pointe du pignon selon les pentes du toit.
    walls = {}
    specs = (('ouest', p00, p01, Hr), ('nord', p01, p11, He),
             ('est', p11, p10, Hr), ('sud', p10, p00, He))
    for key, a, b, h in specs:
        w = DB.Wall.Create(doc, DB.Line.CreateBound(a, b), wall_type.Id, level.Id, h, 0.0, False, False)
        tag_element(w)
        walls[key] = w
    doc.Regenerate()

    # Altitude réelle du niveau en coordonnées internes, lue sur un mur créé
    # (évite tout décalage point de base / origine interne).
    z0 = walls['sud'].get_BoundingBox(None).Min.Z
    log.append(u"Murs : 4 x " + elem_name(wall_type))

    # ---- Dalle --------------------------------------------------------
    if floor_type is not None:
        loop = DB.CurveLoop()
        for a, b in ((p00, p10), (p10, p11), (p11, p01), (p01, p00)):
            loop.Append(DB.Line.CreateBound(pt(a.X, a.Y, z0), pt(b.X, b.Y, z0)))
        loops = List[DB.CurveLoop]()
        loops.Add(loop)
        fl = DB.Floor.Create(doc, loops, floor_type.Id, level.Id)
        tag_element(fl)
        log.append(u"Dalle : " + elem_name(floor_type))

    # ---- Toiture par extrusion ---------------------------------------
    roof = None
    if roof_type is not None:
        view = plan_view_for_refplane()
        rp = doc.Create.NewReferencePlane(pt(x0, y0, z0), pt(x0, y0 + W, z0), DB.XYZ(0, 0, 1), view)
        try:
            rp.Name = RP_NAME
        except Exception:
            pass
        slope = (Hr - He) / (W / 2.0)
        prof = DB.CurveArray()
        a = pt(x0, y0 - ov, z0 + He - ov * slope)
        c = pt(x0, y0 + W + ov, z0 + He - ov * slope)
        if has_ridge:
            b = pt(x0, y0 + W / 2.0, z0 + Hr)
            prof.Append(DB.Line.CreateBound(a, b))
            prof.Append(DB.Line.CreateBound(b, c))
        else:
            prof.Append(DB.Line.CreateBound(a, c))
        # Sens d'extrusion selon la normale réelle du plan de référence
        if rp.Normal.X >= 0:
            s, e = -ov, L + ov
        else:
            s, e = -(L + ov), ov
        roof = doc.Create.NewExtrusionRoof(prof, rp, level, roof_type, s, e)
        tag_element(roof)
        doc.Regenerate()
        pente = math.degrees(math.atan(slope)) if has_ridge else 0.0
        log.append(u"Toiture : {0} (pente {1:.1f}°)".format(elem_name(roof_type), pente))

        failed = [k for k in ('ouest', 'est', 'nord', 'sud') if not attach_top(walls[k], roof)]
        if failed:
            log.append(u"ATTENTION : murs non attachés à la toiture : {0}. "
                       u"Sélectionnez-les puis « Attacher haut/base » sur le toit.".format(", ".join(failed)))
        else:
            log.append(u"Murs attachés à la toiture (pignons découpés aux pentes)")
    else:
        # Sans toiture : pignons arasés à la sablière
        for k in ('ouest', 'est'):
            p = walls[k].get_Parameter(DB.BuiltInParameter.WALL_USER_HEIGHT_PARAM)
            if p is not None and not p.IsReadOnly:
                p.Set(He)
        log.append(u"Sans toiture : pignons arasés à la hauteur sablière")

    # ---- Portes (ouvertures rectangulaires en pignon) -----------------
    dm = v['door_mode']
    if dm != 0:
        dw, dh = m2ft(v['porte_l']), m2ft(v['porte_h'])
        yc = y0 + W / 2.0
        targets = []
        if dm in (1, 3):
            targets.append(('ouest', x0))
        if dm in (2, 3):
            targets.append(('est', x0 + L))
        for key, x in targets:
            try:
                doc.Create.NewOpening(walls[key], pt(x, yc - dw / 2.0, z0), pt(x, yc + dw / 2.0, z0 + dh))
                log.append(u"Porte pignon " + key)
            except Exception as ex:
                log.append(u"Porte pignon {0} non créée : {1}".format(key, ex))

    # ---- Poteaux de portiques ----------------------------------------
    if col_symbol is not None:
        if not col_symbol.IsActive:
            col_symbol.Activate()
            doc.Regenerate()
        n = frame_count(v)
        nb = 0
        for i in range(n + 1):
            x = x0 + L * i / float(n)
            for y in (y0, y0 + W):
                fi = doc.Create.NewFamilyInstance(DB.XYZ(x, y, z0), col_symbol, level, StructuralType.Column)
                try:
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_PARAM).Set(level.Id)
                    fi.get_Parameter(DB.BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM).Set(He)
                except Exception:
                    pass
                tag_element(fi)
                nb += 1
        log.append(u"Poteaux : {0} ({1} portiques)".format(nb, n + 1))

    return log


# --------------------------------------------------------------------------
# Interface graphique
# --------------------------------------------------------------------------
def show_dialog(levels, wall_types, floor_types, roof_types, col_symbols, saved, existing_count):
    state = {'action': None, 'values': None}
    boxes = {}

    form = WF.Form()
    form.Text = u"Hangar paramétrique"
    form.FormBorderStyle = WF.FormBorderStyle.FixedDialog
    form.MaximizeBox = False
    form.MinimizeBox = False
    form.StartPosition = WF.FormStartPosition.CenterScreen
    form.ClientSize = SD.Size(900, 610)
    form.TopMost = True
    form.Font = SD.Font("Segoe UI", 9.0)

    def add_label(parent, text, x, y, w=170):
        lb = WF.Label()
        lb.Text = text
        lb.Location = SD.Point(x, y + 3)
        lb.Size = SD.Size(w, 20)
        parent.Controls.Add(lb)
        return lb

    def add_box(parent, key, label, default, x, y):
        add_label(parent, label, x, y)
        tb = WF.TextBox()
        tb.Location = SD.Point(x + 175, y)
        tb.Size = SD.Size(70, 23)
        tb.TextAlign = WF.HorizontalAlignment.Right
        val = saved.get(key, default)
        tb.Text = (u"%g" % float(val)).replace('.', ',')
        parent.Controls.Add(tb)
        boxes[key] = tb
        return tb

    def add_combo(parent, label, items, saved_label, x, y, with_none=False, none_default=False):
        add_label(parent, label, x, y, 95)
        cb = WF.ComboBox()
        cb.DropDownStyle = WF.ComboBoxStyle.DropDownList
        cb.Location = SD.Point(x + 100, y)
        cb.Size = SD.Size(240, 23)
        labels = []
        if with_none:
            labels.append(NONE_LABEL)
        labels.extend(items)
        for s in labels:
            cb.Items.Add(s)
        idx = 0
        if saved_label in labels:
            idx = labels.index(saved_label)
        elif with_none and not none_default and len(labels) > 1:
            idx = 1
        if labels:
            cb.SelectedIndex = idx
        parent.Controls.Add(cb)
        return cb

    # --- Groupe dimensions -------------------------------------------
    g_dim = WF.GroupBox()
    g_dim.Text = u"Dimensions"
    g_dim.Location = SD.Point(12, 10)
    g_dim.Size = SD.Size(265, 200)
    form.Controls.Add(g_dim)
    y = 24
    for k, lbl, d in DIM_FIELDS:
        add_box(g_dim, k, lbl, d, 10, y)
        y += 28

    # --- Groupe portes ------------------------------------------------
    g_door = WF.GroupBox()
    g_door.Text = u"Portes de hangar"
    g_door.Location = SD.Point(12, 215)
    g_door.Size = SD.Size(265, 115)
    form.Controls.Add(g_door)
    add_label(g_door, u"Emplacement", 10, 24, 100)
    cb_door = WF.ComboBox()
    cb_door.DropDownStyle = WF.ComboBoxStyle.DropDownList
    cb_door.Location = SD.Point(115, 24)
    cb_door.Size = SD.Size(140, 23)
    for s in DOOR_MODES:
        cb_door.Items.Add(s)
    cb_door.SelectedIndex = int(saved.get('door_mode', 3))
    g_door.Controls.Add(cb_door)
    y = 54
    for k, lbl, d in DOOR_FIELDS:
        add_box(g_door, k, lbl, d, 10, y)
        y += 28

    # --- Groupe position ---------------------------------------------
    g_pos = WF.GroupBox()
    g_pos.Text = u"Position"
    g_pos.Location = SD.Point(12, 335)
    g_pos.Size = SD.Size(265, 88)
    form.Controls.Add(g_pos)
    y = 24
    for k, lbl, d in POS_FIELDS:
        add_box(g_pos, k, lbl, d, 10, y)
        y += 28

    # --- Groupe types Revit -------------------------------------------
    g_typ = WF.GroupBox()
    g_typ.Text = u"Types Revit"
    g_typ.Location = SD.Point(290, 10)
    g_typ.Size = SD.Size(598, 170)
    form.Controls.Add(g_typ)
    lvl_labels = [level_name(l) for l in levels]
    wt_labels = [elem_name(w) for w in wall_types]
    ft_labels = [elem_name(f) for f in floor_types]
    rt_labels = [elem_name(r) for r in roof_types]
    col_labels = [symbol_label(s) for s in col_symbols]
    cb_lvl = add_combo(g_typ, u"Niveau", lvl_labels, saved.get('niveau'), 10, 24)
    cb_wt = add_combo(g_typ, u"Murs", wt_labels, saved.get('type_mur'), 10, 52)
    cb_ft = add_combo(g_typ, u"Dalle", ft_labels, saved.get('type_dalle'), 10, 80, True)
    cb_rt = add_combo(g_typ, u"Toiture", rt_labels, saved.get('type_toit'), 10, 108, True)
    cb_col = add_combo(g_typ, u"Poteaux", col_labels, saved.get('type_poteau', NONE_LABEL), 10, 136, True, True)

    # --- Aperçu ---------------------------------------------------------
    g_prev = WF.GroupBox()
    g_prev.Text = u"Aperçu interactif : faites glisser les poignées  (coupe pignon  |  plan)"
    g_prev.Location = SD.Point(290, 185)
    g_prev.Size = SD.Size(598, 300)
    form.Controls.Add(g_prev)
    # PictureBox : double tampon natif, pas de scintillement pendant le glisser
    panel = WF.PictureBox()
    panel.Location = SD.Point(8, 20)
    panel.Size = SD.Size(582, 272)
    panel.BackColor = SD.Color.White
    panel.BorderStyle = WF.BorderStyle.FixedSingle
    g_prev.Controls.Add(panel)

    # --- Infos + état -------------------------------------------------
    lb_info = WF.Label()
    lb_info.Location = SD.Point(12, 492)
    lb_info.Size = SD.Size(876, 36)
    lb_info.ForeColor = SD.Color.FromArgb(40, 40, 40)
    form.Controls.Add(lb_info)

    lb_state = WF.Label()
    lb_state.Location = SD.Point(12, 530)
    lb_state.Size = SD.Size(876, 22)
    form.Controls.Add(lb_state)
    if existing_count:
        lb_state.Text = u"Un hangar existe déjà dans le modèle ({0} éléments) : il sera remplacé.".format(existing_count)
        lb_state.ForeColor = SD.Color.DarkOrange
    else:
        lb_state.Text = u"Aucun hangar dans le modèle : il sera créé."
        lb_state.ForeColor = SD.Color.DarkGreen

    # --- Boutons --------------------------------------------------------
    bt_ok = WF.Button()
    bt_ok.Text = u"Générer / Mettre à jour"
    bt_ok.Location = SD.Point(588, 565)
    bt_ok.Size = SD.Size(180, 32)
    form.Controls.Add(bt_ok)
    form.AcceptButton = bt_ok

    bt_cancel = WF.Button()
    bt_cancel.Text = u"Annuler"
    bt_cancel.Location = SD.Point(778, 565)
    bt_cancel.Size = SD.Size(110, 32)
    form.Controls.Add(bt_cancel)
    form.CancelButton = bt_cancel

    bt_del = WF.Button()
    bt_del.Text = u"Supprimer le hangar"
    bt_del.Location = SD.Point(12, 565)
    bt_del.Size = SD.Size(160, 32)
    bt_del.Enabled = existing_count > 0
    form.Controls.Add(bt_del)

    # --- Logique --------------------------------------------------------
    # Une exception non interceptée dans un gestionnaire d'événement .NET
    # fait planter Revit : chaque gestionnaire est donc protégé.
    def safe(fn):
        def wrapper(sender=None, args=None):
            try:
                fn(sender, args)
            except Exception as ex:
                try:
                    lb_info.ForeColor = SD.Color.Firebrick
                    lb_info.Text = u"Erreur interne : {0}".format(ex)
                except Exception:
                    pass
        return wrapper

    def polyline(g, pen, pts, closed=False):
        n = len(pts)
        for i in range(n if closed else n - 1):
            g.DrawLine(pen, pts[i], pts[(i + 1) % n])

    def text(g, s, font, brush, pt):
        try:
            g.DrawString(s, font, brush, pt.X, pt.Y)
        except Exception:
            pass

    def read_values():
        v = {}
        for k in list(boxes.keys()):
            v[k] = parse_num(boxes[k].Text)
        v['door_mode'] = int(cb_door.SelectedIndex)
        return v

    def refresh(sender=None, args=None):
        try:
            v = read_values()
            errs = validate(v)
        except Exception:
            v, errs = None, [u"Valeur numérique invalide."]
        if v is not None and not errs:
            n = frame_count(v)
            surf = v['longueur'] * v['largeur']
            vol = surf * (v['h_sabliere'] + (v['h_faitage'] - v['h_sabliere']) / 2.0)
            pente = math.degrees(math.atan((v['h_faitage'] - v['h_sabliere']) / (v['largeur'] / 2.0)))
            lb_info.ForeColor = SD.Color.FromArgb(40, 40, 40)
            lb_info.Text = (u"Surface au sol : {0:.1f} m²    Volume : {1:.0f} m³    Pente toiture : {2:.1f}°\n"
                            u"Portiques : {3} (entraxe réel {4:.2f} m)").format(
                surf, vol, pente, n + 1, v['longueur'] / n)
            bt_ok.Enabled = True
        else:
            lb_info.ForeColor = SD.Color.Firebrick
            lb_info.Text = u"\n".join(errs)
            bt_ok.Enabled = False
        panel.Invalidate()

    # ---------------- Aperçu interactif avec poignées ----------------
    HANDLE_R = 6
    SNAP = 0.05          # pas d'accrochage (m)
    HANDLE_INFO = {
        'h_faitage':  (u"Faîtage",        WF.Cursors.SizeNS),
        'h_sabliere': (u"Sablière",       WF.Cursors.SizeNS),
        'largeur':    (u"Largeur",        WF.Cursors.SizeWE),
        'debord':     (u"Débord",         WF.Cursors.SizeWE),
        'porte':      (u"Porte",          WF.Cursors.SizeAll),
        'longueur':   (u"Longueur",       WF.Cursors.SizeWE),
        'largeur_p':  (u"Largeur",        WF.Cursors.SizeNS),
        'entraxe':    (u"Entraxe",        WF.Cursors.SizeWE),
    }
    ui = {'drag': None, 'hover': None, 'lay': None, 'handles': []}

    def read_soft():
        """Valeurs lisibles pour dessiner, même si la saisie n'est pas encore valide."""
        try:
            v = read_values()
        except Exception:
            return None
        if v['longueur'] <= 0 or v['largeur'] <= 0 or v['h_sabliere'] <= 0 or v['entraxe'] <= 0:
            return None
        if v['h_faitage'] < v['h_sabliere']:
            v['h_faitage'] = v['h_sabliere']
        v['debord'] = max(0.0, v['debord'])
        return v

    def layout(v):
        pw, ph = float(panel.Width), float(panel.Height)
        half = pw / 2.0
        W, L, Hr, ov = v['largeur'], v['longueur'], v['h_faitage'], v['debord']
        lay = {'pw': pw, 'ph': ph, 'half': half}
        lay['s'] = min((half - 50.0) / (W + 2 * ov), (ph - 70.0) / Hr)
        lay['cx'] = half / 2.0
        lay['base'] = ph - 30.0
        lay['sp'] = min((half - 50.0) / L, (ph - 70.0) / W)
        lay['ox'] = half + (half - L * lay['sp']) / 2.0
        lay['oy'] = (ph - W * lay['sp']) / 2.0 - 5
        return lay

    def P(x, y):
        return SD.PointF(float(x), float(y))

    def S(lay, v, y, z):
        return P(lay['cx'] + (y - v['largeur'] / 2.0) * lay['s'], lay['base'] - z * lay['s'])

    def Q(lay, v, x, y):
        return P(lay['ox'] + x * lay['sp'], lay['oy'] + (v['largeur'] - y) * lay['sp'])

    def compute_handles(lay, v):
        W, L, He, Hr, ov = v['largeur'], v['longueur'], v['h_sabliere'], v['h_faitage'], v['debord']
        slope = (Hr - He) / (W / 2.0)
        hs = [
            ('h_faitage',  S(lay, v, W / 2.0, Hr)),
            ('h_sabliere', S(lay, v, W, He)),
            ('largeur',    S(lay, v, W, 0)),
            ('debord',     S(lay, v, W + ov, He - ov * slope)),
            ('longueur',   Q(lay, v, L, W / 2.0)),
            ('largeur_p',  Q(lay, v, L / 2.0, 0)),
            ('entraxe',    Q(lay, v, min(v['entraxe'], L), W)),
        ]
        if v['door_mode'] != 0:
            hs.append(('porte', S(lay, v, W / 2.0 + v['porte_l'] / 2.0, v['porte_h'])))
        return hs

    def hit(x, y):
        for key, pt in ui['handles']:
            if abs(pt.X - x) <= HANDLE_R + 2 and abs(pt.Y - y) <= HANDLE_R + 2:
                return key
        return None

    def fmt(val):
        return (u"%g" % round(val, 2)).replace('.', ',')

    def snap(val):
        return round(val / SNAP) * SNAP

    def set_box(key, val):
        txt = fmt(val)
        if boxes[key].Text != txt:
            boxes[key].Text = txt   # déclenche refresh() -> réaffichage

    def on_paint(sender, e):
        v = read_soft()
        if v is None:
            ui['handles'] = []
            return
        lay = ui['drag']['lay'] if ui['drag'] else layout(v)
        ui['lay'] = lay
        g = e.Graphics
        g.SmoothingMode = D2D.SmoothingMode.AntiAlias
        half, ph = lay['half'], lay['ph']
        font = SD.Font("Segoe UI", 8.0)
        font_b = SD.Font("Segoe UI", 8.5, SD.FontStyle.Bold)
        txt = SD.SolidBrush(SD.Color.DimGray)
        pen_wall = SD.Pen(SD.Color.FromArgb(60, 60, 60), 2.0)
        pen_roof = SD.Pen(SD.Color.FromArgb(190, 60, 50), 2.5)
        pen_door = SD.Pen(SD.Color.FromArgb(30, 110, 200), 1.5)
        pen_frame = SD.Pen(SD.Color.FromArgb(150, 150, 150), 1.0)
        pen_frame.DashStyle = D2D.DashStyle.Dash
        pen_sep = SD.Pen(SD.Color.Gainsboro, 1.0)

        W, L, He, Hr, ov = v['largeur'], v['longueur'], v['h_sabliere'], v['h_faitage'], v['debord']
        g.DrawLine(pen_sep, P(half, 5), P(half, ph - 5))

        # Coupe sur pignon
        base = lay['base']
        g.DrawLine(pen_frame, P(10, base), P(half - 10, base))
        polyline(g, pen_wall, [S(lay, v, 0, He), S(lay, v, 0, 0), S(lay, v, W, 0), S(lay, v, W, He)])
        slope = (Hr - He) / (W / 2.0)
        polyline(g, pen_roof, [S(lay, v, -ov, He - ov * slope), S(lay, v, W / 2.0, Hr),
                               S(lay, v, W + ov, He - ov * slope)])
        if v['door_mode'] != 0:
            dl, dh = v['porte_l'], v['porte_h']
            polyline(g, pen_door, [S(lay, v, W / 2.0 - dl / 2.0, 0), S(lay, v, W / 2.0 - dl / 2.0, dh),
                                   S(lay, v, W / 2.0 + dl / 2.0, dh), S(lay, v, W / 2.0 + dl / 2.0, 0)])
        text(g, u"Portée {0} m".format(fmt(W)), font, txt, P(lay['cx'] - 30, base + 6))
        top = S(lay, v, W / 2.0, Hr)
        text(g, u"{0} m".format(fmt(Hr)), font, txt, P(top.X + 10, top.Y - 16))
        eave = S(lay, v, 0, He)
        text(g, u"{0} m".format(fmt(He)), font, txt, P(4, eave.Y - 7))

        # Plan
        n = frame_count(v)
        for i in range(n + 1):
            x = L * i / float(n)
            g.DrawLine(pen_frame, Q(lay, v, x, 0), Q(lay, v, x, W))
        polyline(g, pen_wall, [Q(lay, v, 0, 0), Q(lay, v, L, 0), Q(lay, v, L, W), Q(lay, v, 0, W)], closed=True)
        if v['door_mode'] != 0:
            dl = v['porte_l']
            if v['door_mode'] in (1, 3):
                g.DrawLine(pen_door, Q(lay, v, 0, W / 2.0 - dl / 2.0), Q(lay, v, 0, W / 2.0 + dl / 2.0))
            if v['door_mode'] in (2, 3):
                g.DrawLine(pen_door, Q(lay, v, L, W / 2.0 - dl / 2.0), Q(lay, v, L, W / 2.0 + dl / 2.0))
        sw = Q(lay, v, 0, 0)
        text(g, u"Longueur {0} m".format(fmt(L)), font, txt, P(sw.X, sw.Y + 14))
        mid = Q(lay, v, 0, W / 2.0)
        text(g, u"O", font, txt, P(mid.X - 14, mid.Y - 7))
        text(g, u"E", font, txt, P(Q(lay, v, L, 0).X + 10, mid.Y - 7))

        # Poignées
        ui['handles'] = compute_handles(lay, v)
        active = ui['drag']['key'] if ui['drag'] else ui['hover']
        for key, pt in ui['handles']:
            on = (key == active)
            fill = SD.SolidBrush(SD.Color.FromArgb(255, 140, 0) if on else SD.Color.FromArgb(0, 120, 215))
            r = HANDLE_R + (2 if on else 0)
            g.FillRectangle(fill, SD.RectangleF(float(pt.X - r), float(pt.Y - r), float(2 * r), float(2 * r)))
            polyline(g, SD.Pens.White, [P(pt.X - r, pt.Y - r), P(pt.X + r, pt.Y - r),
                                         P(pt.X + r, pt.Y + r), P(pt.X - r, pt.Y + r)], closed=True)
        if active:
            for key, pt in ui['handles']:
                if key == active:
                    label = HANDLE_INFO[key][0]
                    if key == 'porte':
                        val = u"{0} x {1} m".format(fmt(v['porte_l']), fmt(v['porte_h']))
                    else:
                        k = 'largeur' if key == 'largeur_p' else key
                        val = u"{0} m".format(fmt(v[k]))
                    text(g, u"{0} : {1}".format(label, val), font_b,
                         SD.SolidBrush(SD.Color.FromArgb(200, 100, 0)), P(pt.X + 10, pt.Y + 6))

    def on_mouse_down(sender, e):
        key = hit(e.X, e.Y)
        if key is None or ui['lay'] is None:
            return
        v = read_soft()
        if v is None:
            return
        # Échelle figée pendant le glisser : la poignée suit le curseur
        ui['drag'] = {'key': key, 'x0': e.X, 'y0': e.Y, 'v0': dict(v), 'lay': dict(ui['lay'])}
        panel.Capture = True

    def on_mouse_move(sender, e):
        d = ui['drag']
        if d is None:
            key = hit(e.X, e.Y)
            if key != ui['hover']:
                ui['hover'] = key
                panel.Cursor = HANDLE_INFO[key][1] if key else WF.Cursors.Default
                panel.Invalidate()
            return
        v0, lay = d['v0'], d['lay']
        dx, dy = float(e.X - d['x0']), float(e.Y - d['y0'])
        s, sp = lay['s'], lay['sp']
        key = d['key']
        if key == 'h_faitage':
            set_box('h_faitage', max(v0['h_sabliere'], snap(v0['h_faitage'] - dy / s)))
        elif key == 'h_sabliere':
            he = min(v0['h_faitage'], max(0.5, snap(v0['h_sabliere'] - dy / s)))
            set_box('h_sabliere', he)
        elif key == 'largeur':
            set_box('largeur', max(1.0, snap(v0['largeur'] + 2.0 * dx / s)))
        elif key == 'largeur_p':
            set_box('largeur', max(1.0, snap(v0['largeur'] + dy / sp)))
        elif key == 'debord':
            set_box('debord', max(0.0, snap(v0['debord'] + dx / s)))
        elif key == 'longueur':
            set_box('longueur', max(1.0, snap(v0['longueur'] + dx / sp)))
        elif key == 'entraxe':
            set_box('entraxe', min(v0['longueur'], max(1.0, snap(v0['entraxe'] + dx / sp))))
        elif key == 'porte':
            dl = min(v0['largeur'] - 0.4, max(0.5, snap(v0['porte_l'] + 2.0 * dx / s)))
            dh = min(v0['h_sabliere'] - 0.1, max(0.5, snap(v0['porte_h'] - dy / s)))
            set_box('porte_l', dl)
            set_box('porte_h', dh)
        panel.Invalidate()

    def on_mouse_up(sender, e):
        if ui['drag'] is not None:
            ui['drag'] = None
            panel.Capture = False
            panel.Invalidate()   # recadrage automatique à la nouvelle taille

    def on_ok(sender, args):
        try:
            v = read_values()
        except Exception:
            WF.MessageBox.Show(u"Valeur numérique invalide.", u"Hangar paramétrique")
            return
        errs = validate(v)
        if errs:
            WF.MessageBox.Show(u"\n".join(errs), u"Hangar paramétrique")
            return
        v['niveau'] = str(cb_lvl.SelectedItem)
        v['type_mur'] = str(cb_wt.SelectedItem)
        v['type_dalle'] = str(cb_ft.SelectedItem)
        v['type_toit'] = str(cb_rt.SelectedItem)
        v['type_poteau'] = str(cb_col.SelectedItem)
        v['idx'] = (cb_lvl.SelectedIndex, cb_wt.SelectedIndex, cb_ft.SelectedIndex,
                    cb_rt.SelectedIndex, cb_col.SelectedIndex)
        state['values'] = v
        state['action'] = 'build'
        form.DialogResult = WF.DialogResult.OK
        form.Close()

    def on_delete(sender, args):
        r = WF.MessageBox.Show(u"Supprimer le hangar paramétrique du modèle ?", u"Hangar paramétrique",
                               WF.MessageBoxButtons.YesNo, WF.MessageBoxIcon.Question)
        if r == WF.DialogResult.Yes:
            state['action'] = 'delete'
            form.DialogResult = WF.DialogResult.OK
            form.Close()

    def on_cancel(sender, args):
        form.DialogResult = WF.DialogResult.Cancel
        form.Close()

    h_refresh = safe(refresh)
    for tb in boxes.values():
        tb.TextChanged += h_refresh
    cb_door.SelectedIndexChanged += h_refresh
    panel.Paint += safe(on_paint)
    panel.MouseDown += safe(on_mouse_down)
    panel.MouseMove += safe(on_mouse_move)
    panel.MouseUp += safe(on_mouse_up)
    bt_ok.Click += safe(on_ok)
    bt_del.Click += safe(on_delete)
    bt_cancel.Click += safe(on_cancel)

    h_refresh()
    form.ShowDialog()
    form.Dispose()
    return state


# --------------------------------------------------------------------------
# Programme principal
# --------------------------------------------------------------------------
def main():
    levels = collect_levels()
    wall_types = collect_wall_types()
    if not levels:
        return u"ERREUR : aucun niveau dans le projet."
    if not wall_types:
        return u"ERREUR : aucun type de mur de base dans le projet."
    floor_types = collect_floor_types()
    roof_types = collect_roof_types()
    col_symbols = collect_column_symbols()

    saved = load_settings()
    existing = len(find_existing_ids())

    st = show_dialog(levels, wall_types, floor_types, roof_types, col_symbols, saved, existing)

    if st['action'] is None:
        return u"Annulé par l'utilisateur. Aucun changement."

    if st['action'] == 'delete':
        TransactionManager.Instance.EnsureInTransaction(doc)
        n = delete_existing()
        TransactionManager.Instance.TransactionTaskDone()
        return u"Hangar supprimé ({0} éléments).".format(n)

    v = st['values']
    i_lvl, i_wt, i_ft, i_rt, i_col = v.pop('idx')
    level = levels[i_lvl]
    wall_type = wall_types[i_wt]
    floor_type = floor_types[i_ft - 1] if i_ft > 0 else None
    roof_type = roof_types[i_rt - 1] if i_rt > 0 else None
    col_symbol = col_symbols[i_col - 1] if i_col > 0 else None

    # Sous-transaction : en cas d'erreur, rien n'est laissé à moitié construit
    TransactionManager.Instance.EnsureInTransaction(doc)
    sub = DB.SubTransaction(doc)
    sub.Start()
    try:
        n_del = delete_existing()
        log = build_hangar(v, level, wall_type, floor_type, roof_type, col_symbol)
        sub.Commit()
    except Exception:
        sub.RollBack()
        TransactionManager.Instance.TransactionTaskDone()
        raise
    TransactionManager.Instance.TransactionTaskDone()

    save_settings(v)

    head = u"Hangar {0:g} x {1:g} m - sablière {2:g} m / faîtage {3:g} m - niveau {4}".format(
        v['longueur'], v['largeur'], v['h_sabliere'], v['h_faitage'], v['niveau'])
    if n_del:
        head += u" (ancien hangar remplacé : {0} éléments)".format(n_del)
    return u"\n".join([head] + [u" - " + l for l in log])


try:
    OUT = main()
except Exception as e:
    OUT = u"ERREUR : " + str(e) + u"\n" + traceback.format_exc()
