# -*- coding: utf-8 -*-
"""Régénère les deux graphes à partir de hangar_parametrique.py :

- HangarParametrique.dyn        : un seul nœud Python qui ouvre la fenêtre ;
- HangarParametrique_Player.dyn : le même nœud, alimenté par des curseurs et
  des interrupteurs marqués « entrée », réglables directement dans Dynamo Player.

Usage : python build_dyn.py
"""
import ast
import json
import os
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "hangar_parametrique.py")

with open(SRC, encoding="utf-8") as f:
    code = f.read()

# Amorce du nœud Python : exécute le script et rapporte TOUTE erreur (même
# hors du script : import, compilation…) dans la sortie et dans
# %APPDATA%\\HangarParametrique, au lieu d'un simple avertissement Dynamo.
BOOT = u'''# Hangar paramétrique - amorce (le script complet est dans _SRC ;
# source lisible : hangar_parametrique.py, regénérer avec build_dyn.py)
import os, io, datetime, traceback
_DIR = os.path.join(os.environ.get('APPDATA', os.path.expanduser('~')), 'HangarParametrique')


def _log(nom, texte):
    try:
        if not os.path.isdir(_DIR):
            os.makedirs(_DIR)
        with io.open(os.path.join(_DIR, nom), 'w', encoding='utf-8') as f_:
            f_.write(datetime.datetime.now().strftime("%%Y-%%m-%%d %%H:%%M:%%S") + u"\\n" + texte)
    except Exception:
        pass


try:
    _n_in = len(IN)
except Exception:
    _n_in = 0
_log('demarrage.txt', u"Script démarré - %%d entrées reçues" %% _n_in)
OUT = u"ERREUR : le script s'est arrêté sans compte rendu"
_SRC = %s
try:
    exec(compile(_SRC, 'hangar_parametrique.py', 'exec'), globals())
except BaseException:
    OUT = u"ERREUR (amorce) : " + traceback.format_exc()
    _log('dernier_lancement.txt', OUT)
''' % repr(code)


def player_inputs():
    """Relit la liste PLAYER_INPUTS du script (sans l'exécuter)."""
    for node in ast.parse(code).body:
        if isinstance(node, ast.Assign) and any(
                getattr(t, "id", None) == "PLAYER_INPUTS" for t in node.targets):
            return ast.literal_eval(node.value)
    raise RuntimeError("PLAYER_INPUTS introuvable")


def uid(*parts):
    return uuid.uuid5(uuid.NAMESPACE_URL, "/".join(("hangar-parametrique",) + parts)).hex


def port(pid, name, desc):
    return {"Id": pid, "Name": name, "Description": desc, "UsingDefaultValue": False,
            "Level": 2, "UseLevels": False, "KeepListStructure": False}


def fmt(x):
    return ("%g" % x) if not isinstance(x, bool) else ("true" if x else "false")


def make_graph(variant):
    player = variant == "player"
    gid = str(uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/graph" + ("/player" if player else "")))
    node_id = uid("python")
    out_id = uid("python", "out")
    nodes, views, connectors, inputs_meta, py_inputs = [], [], [], [], []

    if player:
        for i, (key, label, default, lo, hi, step) in enumerate(player_inputs()):
            nid, oid, iid = uid("in", key), uid("in", key, "out"), uid("python", "in", key)
            name = u"%02d · %s" % (i + 1, label)
            if isinstance(step, str) and step.startswith("sel:"):
                # Liste déroulante Revit (types chargés dans le projet)
                cls = step.split(":", 1)[1]
                nodes.append({
                    "ConcreteType": "DSRevitNodesUI.%s, DSRevitNodesUI" % cls,
                    "SelectedIndex": 0,
                    "SelectedString": "",
                    "NodeType": "ExtensionNode",
                    "Id": nid, "Inputs": [],
                    "Outputs": [port(oid, cls, "Élément choisi")],
                    "Replication": "Disabled",
                    "Description": "Liste déroulante Revit",
                })
                inputs_meta.append({"Id": nid, "Name": name, "Type": "selection",
                                    "Type2": "dropdownSelection", "Value": "",
                                    "Description": label, "SelectedIndex": 0})
            elif step == "text":
                # Saisie de texte libre dans Dynamo Player
                nodes.append({
                    "ConcreteType": "CoreNodeModels.Input.StringInput, CoreNodeModels",
                    "InputValue": "",
                    "NodeType": "StringInputNode",
                    "Id": nid, "Inputs": [],
                    "Outputs": [port(oid, "", "String")],
                    "Replication": "Disabled",
                    "Description": "Creates a string",
                })
                inputs_meta.append({"Id": nid, "Name": name, "Type": "string", "Type2": "string",
                                    "Value": "", "Description": label, "SelectedIndex": 0})
            elif step == "file":
                # Chemin de fichier : bouton « Parcourir » dans Dynamo Player
                nodes.append({
                    "ConcreteType": "CoreNodeModels.Input.Filename, CoreNodeModels",
                    "HintPath": "",
                    "InputValue": "",
                    "NodeType": "ExtensionNode",
                    "Id": nid, "Inputs": [],
                    "Outputs": [port(oid, "", "Filename")],
                    "Replication": "Disabled",
                    "Description": "Allows you to select a file on the system and returns its file path",
                })
                inputs_meta.append({"Id": nid, "Name": name, "Type": "string", "Type2": "string",
                                    "Value": "", "Description": label, "SelectedIndex": 0})
            elif step is None:
                nodes.append({
                    "ConcreteType": "CoreNodeModels.Input.BoolSelector, CoreNodeModels",
                    "NodeType": "BooleanInputNode",
                    "InputValue": bool(default),
                    "Id": nid, "Inputs": [],
                    "Outputs": [port(oid, "", "Boolean")],
                    "Replication": "Disabled",
                    "Description": "Enables selection between True and False",
                })
                inputs_meta.append({"Id": nid, "Name": name, "Type": "boolean", "Type2": "boolean",
                                    "Value": fmt(bool(default)), "Description": label,
                                    "SelectedIndex": 0})
            else:
                nodes.append({
                    "ConcreteType": "CoreNodeModels.Input.DoubleSlider, CoreNodeModels",
                    "NumberType": "Double",
                    "MaximumValue": float(hi), "MinimumValue": float(lo), "StepValue": float(step),
                    "InputValue": float(default),
                    "NodeType": "NumberInputNode",
                    "Id": nid, "Inputs": [],
                    "Outputs": [port(oid, "", "Double")],
                    "Replication": "Disabled",
                    "Description": "Produces numeric values",
                })
                inputs_meta.append({"Id": nid, "Name": name, "Type": "number", "Type2": "number",
                                    "Value": fmt(float(default)),
                                    "MaximumValue": float(hi), "MinimumValue": float(lo),
                                    "StepValue": float(step), "NumberType": "Double",
                                    "Description": label, "SelectedIndex": 0})
            views.append({"Id": nid, "Name": name, "IsSetAsInput": True, "IsSetAsOutput": False,
                          "Excluded": False, "ShowGeometry": True,
                          "X": 0.0, "Y": 100.0 * i})
            py_inputs.append(port(iid, "IN[%d]" % i, "Input #%d" % i))
            connectors.append({"Start": oid, "End": iid, "Id": uid("wire", key), "IsHidden": "False"})

    nodes.append({
        "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels",
        "Code": BOOT,
        "Engine": "CPython3",
        "EngineName": "CPython3",
        "VariableInputPorts": True,
        "Id": node_id,
        "NodeType": "PythonScriptNode",
        "Inputs": py_inputs,
        "Outputs": [port(out_id, "OUT", "Compte rendu de génération et géométrie pour l'aperçu 3D")],
        "Replication": "Disabled",
        "Description": "Génération du hangar paramétrique",
    })
    views.append({"Id": node_id,
                  "Name": "Hangar paramétrique (compte rendu)" if player else "Hangar paramétrique (interface)",
                  "IsSetAsInput": False, "IsSetAsOutput": True, "Excluded": False,
                  "ShowGeometry": True, "X": 600.0 if player else 250.0, "Y": 100.0})

    if player:
        desc = ("Hangar paramétrique piloté depuis Dynamo Player : chaque réglage est un curseur "
                "ou un interrupteur. Les types Revit et les familles sont ceux choisis lors du "
                "dernier passage par la fenêtre (HangarParametrique.dyn), sinon des profils par défaut.")
        name = "Hangar paramétrique (Player)"
    else:
        desc = ("Hangar paramétrique : fenêtre de saisie des dimensions, "
                "génération / mise à jour du hangar dans Revit. À lancer depuis Dynamo Player.")
        name = "Hangar paramétrique"

    return {
        "Uuid": gid,
        "IsCustomNode": False,
        "Description": desc,
        "Name": name,
        "ElementResolver": {"ResolutionMap": {}},
        "Inputs": inputs_meta,
        # Sortie déclarée : Dynamo Player affiche le compte rendu (et les
        # messages d'erreur) après chaque exécution
        "Outputs": [{
            "Id": node_id,
            "Name": "Hangar paramétrique (compte rendu)" if player else "Hangar paramétrique (interface)",
            "Type": "unknown",
            "InitialValue": "",
            "Description": "Compte rendu de génération (ou message d'erreur à lire)",
        }],
        "Nodes": nodes,
        "Connectors": connectors,
        "Dependencies": [],
        "NodeLibraryDependencies": [],
        "EnableLaceByDefault": True,
        "Thumbnail": "",
        "GraphDocumentationURL": None,
        "ExtensionWorkspaceData": [],
        "Author": "",
        "Linting": {
            "activeLinter": "None",
            "activeLinterId": "7b75fb44-43fd-4631-a878-29f4d5d8399a",
            "warningCount": 0,
            "errorCount": 0,
        },
        "Bindings": [],
        "View": {
            "Dynamo": {
                "ScaleFactor": 1.0,
                "HasRunWithoutCrash": True,
                "IsVisibleInDynamoLibrary": True,
                "Version": "3.4.1.7055",
                "RunType": "Manual",
                "RunPeriod": "1000",
            },
            "Camera": {
                "Name": "_Background Preview",
                "EyeX": -17.0, "EyeY": 24.0, "EyeZ": 50.0,
                "LookX": 12.0, "LookY": -13.0, "LookZ": -58.0,
                "UpX": 0.0, "UpY": 1.0, "UpZ": 0.0,
            },
            "ConnectorPins": [],
            "NodeViews": views,
            "Annotations": [],
            "X": -100.0,
            "Y": -50.0,
            "Zoom": 0.6 if player else 1.0,
        },
    }


DIAG_CODE = u"""# Diagnostic Hangar paramétrique : Python s'exécute-t-il dans ce Dynamo ?
import sys, os, io, datetime
lines = [u"PYTHON S'EXECUTE (" + ENGINE + u", Python " + sys.version.split()[0] + u")"]
try:
    import clr
    clr.AddReference('RevitServices')
    from RevitServices.Persistence import DocumentManager
    clr.AddReference('RevitAPI')
    import Autodesk.Revit.DB as DB
    doc = DocumentManager.Instance.CurrentDBDocument
    lines.append(u"Revit " + doc.Application.VersionNumber + u" - projet : " + doc.Title)
    lines.append(u"Niveaux : %d" % DB.FilteredElementCollector(doc).OfClass(DB.Level).GetElementCount())
    lines.append(u"Types d'ossature chargés : %d" % DB.FilteredElementCollector(doc).OfClass(DB.FamilySymbol)
                 .OfCategory(DB.BuiltInCategory.OST_StructuralFraming).GetElementCount())
    n = 0
    for e in DB.FilteredElementCollector(doc).WhereElementIsNotElementType().ToElements():
        try:
            p = e.get_Parameter(DB.BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)
            if p is not None and p.AsString() == "HANGAR_PARAMETRIQUE":
                n += 1
        except Exception:
            pass
    lines.append(u"Éléments du hangar déjà dans le modèle : %d" % n)
except Exception as ex:
    lines.append(u"Accès Revit : ERREUR " + str(ex))
d = os.path.join(os.environ.get('APPDATA', ''), 'HangarParametrique')
f = os.path.join(d, 'dernier_lancement.txt')
if os.path.isfile(f):
    lines.append(u"--- Dernière exécution du script hangar (dernier_lancement.txt) ---")
    lines += io.open(f, encoding='utf-8').read().splitlines()[:25]
else:
    lines.append(u"Aucun fichier dernier_lancement.txt : le script hangar (nouvelle version) ne s'est jamais terminé.")
try:
    if not os.path.isdir(d):
        os.makedirs(d)
    io.open(os.path.join(d, 'diagnostic_' + ENGINE + '.txt'), 'w', encoding='utf-8').write(
        datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S") + u"\\n" + u"\\n".join(lines))
except Exception:
    pass
OUT = u"\\n".join(lines)
"""


def make_diag():
    nodes, views = [], []
    for k, eng in enumerate(("CPython3", "PythonNet3")):
        nid = uid("diag", eng)
        nodes.append({
            "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels",
            "Code": u"ENGINE = u'%s'\n" % eng + DIAG_CODE,
            "Engine": eng, "EngineName": eng,
            "VariableInputPorts": True, "Id": nid, "NodeType": "PythonScriptNode",
            "Inputs": [], "Outputs": [port(uid("diag", eng, "out"), "OUT", "Résultat du diagnostic")],
            "Replication": "Disabled", "Description": "Diagnostic moteur " + eng,
        })
        views.append({"Id": nid, "Name": u"Diagnostic Python " + eng, "IsSetAsInput": False,
                      "IsSetAsOutput": True, "Excluded": False, "ShowGeometry": False,
                      "X": 0.0, "Y": 250.0 * k})
    g = make_graph("window")
    g["Uuid"] = str(uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/diagnostic"))
    g["Name"] = "Hangar paramétrique - diagnostic"
    g["Description"] = "Vérifie que Python s'exécute dans Dynamo (moteurs CPython3 et PythonNet3)."
    g["Inputs"], g["Connectors"], g["Nodes"] = [], [], nodes
    g["Outputs"] = [{"Id": n["Id"], "Name": v["Name"], "Type": "unknown", "InitialValue": "",
                     "Description": "Résultat"} for n, v in zip(nodes, views)]
    g["View"]["NodeViews"] = views
    return g


for variant, fname in (("window", "HangarParametrique.dyn"),
                       ("player", "HangarParametrique_Player.dyn")):
    dst = os.path.join(HERE, fname)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(make_graph(variant), f, indent=2, ensure_ascii=False)
    print("Écrit :", dst)
dst = os.path.join(HERE, "HangarParametrique_Diagnostic.dyn")
with open(dst, "w", encoding="utf-8") as f:
    json.dump(make_diag(), f, indent=2, ensure_ascii=False)
print("Écrit :", dst)

# Variantes Revit 2027 / Dynamo 4 : moteur PythonNet3 (CPython3 n'y existe plus)
for variant, fname in (("window", "HangarParametrique_2027.dyn"),
                       ("player", "HangarParametrique_Player_2027.dyn")):
    g27 = make_graph(variant)
    g27["Uuid"] = str(uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/2027/" + variant))
    g27["Name"] += " - Revit 2027"
    g27["View"]["Dynamo"]["Version"] = "4.0.0.0"
    for n in g27["Nodes"]:
        if "PythonNode" in n["ConcreteType"]:
            n["Engine"] = n["EngineName"] = "PythonNet3"
    dst = os.path.join(HERE, fname)
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(g27, f, indent=2, ensure_ascii=False)
    print("Écrit :", dst)
