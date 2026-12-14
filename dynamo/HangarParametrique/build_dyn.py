# -*- coding: utf-8 -*-
"""Régénère HangarParametrique.dyn à partir de hangar_parametrique.py.

Usage : python build_dyn.py
"""
import json
import os
import uuid

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "hangar_parametrique.py")
DST = os.path.join(HERE, "HangarParametrique.dyn")

# Identifiants fixes : le fichier reste stable d'une génération à l'autre
GRAPH_ID = str(uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/graph"))
NODE_ID = uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/python").hex
OUT_ID = uuid.uuid5(uuid.NAMESPACE_URL, "hangar-parametrique/python/out").hex

with open(SRC, encoding="utf-8") as f:
    code = f.read()

graph = {
    "Uuid": GRAPH_ID,
    "IsCustomNode": False,
    "Description": "Hangar paramétrique : fenêtre de saisie des dimensions, "
                   "génération / mise à jour du hangar dans Revit. "
                   "À lancer depuis Dynamo Player.",
    "Name": "Hangar paramétrique",
    "ElementResolver": {"ResolutionMap": {}},
    "Inputs": [],
    "Outputs": [],
    "Nodes": [
        {
            "ConcreteType": "PythonNodeModels.PythonNode, PythonNodeModels",
            "Code": code,
            "Engine": "CPython3",
            "EngineName": "CPython3",
            "VariableInputPorts": True,
            "Id": NODE_ID,
            "NodeType": "PythonScriptNode",
            "Inputs": [],
            "Outputs": [
                {
                    "Id": OUT_ID,
                    "Name": "OUT",
                    "Description": "Compte rendu de génération",
                    "UsingDefaultValue": False,
                    "Level": 2,
                    "UseLevels": False,
                    "KeepListStructure": False,
                }
            ],
            "Replication": "Disabled",
            "Description": "Interface + génération du hangar paramétrique",
        }
    ],
    "Connectors": [],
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
        "NodeViews": [
            {
                "Id": NODE_ID,
                "Name": "Hangar paramétrique (interface)",
                "IsSetAsInput": False,
                "IsSetAsOutput": True,
                "Excluded": False,
                "ShowGeometry": True,
                "X": 250.0,
                "Y": 100.0,
            }
        ],
        "Annotations": [],
        "X": -100.0,
        "Y": -50.0,
        "Zoom": 1.0,
    },
}

with open(DST, "w", encoding="utf-8") as f:
    json.dump(graph, f, indent=2, ensure_ascii=False)
print("Écrit :", DST)
