# -*- coding: utf-8 -*-
"""Genere dynamo/MiniBarrage_H8_L30.dyn a partir de dynamo/src/mini_barrage.py.

    python dynamo/build_mini_barrage_dyn.py
"""
import json
import os
import uuid

ICI = os.path.dirname(os.path.abspath(__file__))
SOURCE = os.path.join(ICI, 'src', 'mini_barrage.py')
SORTIE = os.path.join(ICI, 'MiniBarrage_H8_L30.dyn')

# Graines fixes : le fichier genere ne change que si le script change.
_ns = uuid.UUID('6b1e3c1a-5d0e-4c8e-9a51-2f6a0d1b7c11')


def gid(nom, tirets=True):
    u = uuid.uuid5(_ns, nom)
    return str(u) if tirets else u.hex


ENTREES = [
    ('Hauteur barrage H (m)', 8.0),
    ('Longueur de crete L (m)', 30.0),
    ('Largeur de crete b (m)', 3.0),
    ('Largeur evacuateur (m)', 6.0),
    ('Abaissement du seuil (m)', 1.5),
    ('Debit turbine Q (m3/s)', 1.0),
    ('Cote de fondation Z0 (m)', 0.0),
]


def port(pid, nom, desc):
    return {
        'Id': pid, 'Name': nom, 'Description': desc, 'UsingDefaultValue': False,
        'Level': 2, 'UseLevels': False, 'KeepListStructure': False,
    }


def construire():
    with open(SOURCE, encoding='utf-8') as f:
        code = f.read().strip()

    py_id = gid('python', False)
    noeuds, vues, liens = [], [], []

    py_entrees = []
    for i, (nom, val) in enumerate(ENTREES):
        nid = gid('num%d' % i, False)
        out_id = gid('num%d-out' % i, False)
        in_id = gid('py-in%d' % i, False)
        noeuds.append({
            'ConcreteType': 'CoreNodeModels.Input.DoubleInput, CoreNodeModels',
            'NumberType': 'Double',
            'Id': nid,
            'NodeType': 'NumberInputNode',
            'Inputs': [],
            'Outputs': [port(out_id, '', 'Double')],
            'Replication': 'Disabled',
            'Description': 'Creates a number',
            'InputValue': val,
        })
        vues.append({
            'Name': nom, 'ShowGeometry': True, 'Id': nid, 'IsSetAsInput': True,
            'IsSetAsOutput': False, 'Excluded': False, 'X': 0.0, 'Y': 40.0 + i * 120.0,
        })
        py_entrees.append(port(in_id, 'IN[%d]' % i, nom))
        liens.append({'Start': out_id, 'End': in_id, 'Id': gid('lien%d' % i, False), 'IsHidden': 'False'})

    noeuds.append({
        'ConcreteType': 'PythonNodeModels.PythonNode, PythonNodeModels',
        'Code': code,
        'Engine': 'CPython3',
        'EngineName': 'CPython3',
        'VariableInputPorts': True,
        'Id': py_id,
        'NodeType': 'PythonScriptNode',
        'Inputs': py_entrees,
        'Outputs': [port(gid('py-out', False), 'OUT', 'Result of the python script')],
        'Replication': 'Disabled',
        'Description': 'Runs an embedded Python script.',
    })
    vues.append({
        'Name': 'Mini-barrage - modelisation + stabilite', 'ShowGeometry': True, 'Id': py_id,
        'IsSetAsInput': False, 'IsSetAsOutput': True, 'Excluded': False, 'X': 420.0, 'Y': 300.0,
    })

    return {
        'Uuid': gid('graphe'),
        'IsCustomNode': False,
        'Description': "Mini-barrage hydroelectrique poids beton (avant-projet) : modelisation "
                       "DirectShape dans Revit 2026 et verification de stabilite.",
        'Name': 'MiniBarrage_H8_L30',
        'ElementResolver': {'ResolutionMap': {}},
        'Inputs': [],
        'Outputs': [],
        'Nodes': noeuds,
        'Connectors': liens,
        'Dependencies': [],
        'NodeLibraryDependencies': [],
        'EnableLaceByDefault': False,
        'Thumbnail': '',
        'GraphDocumentationURL': None,
        'ExtensionWorkspaceData': [],
        'Author': '',
        'Linting': {'activeLinter': 'None', 'activeLinterId': '7b75fb44-43fd-4631-a878-29f4d5d8399a',
                    'warningCount': 0, 'errorCount': 0},
        'Bindings': [],
        'View': {
            'Dynamo': {
                'ScaleFactor': 1.0, 'HasRunWithoutCrash': False, 'IsVisibleInDynamoLibrary': True,
                'Version': '3.3.0.6316', 'RunType': 'Manual', 'RunPeriod': '1000',
            },
            'Camera': {
                'Name': '_Background Preview', 'EyeX': -17.0, 'EyeY': 24.0, 'EyeZ': 50.0,
                'LookX': 12.0, 'LookY': -13.0, 'LookZ': -58.0, 'UpX': 0.0, 'UpY': 1.0, 'UpZ': 0.0,
            },
            'ConnectorPins': [],
            'NodeViews': vues,
            'Annotations': [{
                'Id': gid('note'),
                'Title': 'Mini-barrage - parametres',
                'DescriptionText': 'Modifier les valeurs puis Executer. Reexecuter remplace le '
                                   'modele precedent. Avant-projet a faire valider.',
                'IsExpanded': True, 'WidthAdjustment': 0.0, 'HeightAdjustment': 0.0,
                'Nodes': [gid('num%d' % i, False) for i in range(len(ENTREES))],
                'HasNestedGroups': False, 'Left': -10.0, 'Top': -40.0,
                'Width': 260.0, 'Height': 920.0, 'FontSize': 24.0, 'GroupStyleId': '00000000-0000-0000-0000-000000000000',
                'InitialTop': 40.0, 'InitialHeight': 145.0, 'TextblockHeight': 70.0, 'Background': '#FFB5B5B5',
            }],
            'X': 0.0, 'Y': 0.0, 'Zoom': 0.8,
        },
    }


if __name__ == '__main__':
    with open(SORTIE, 'w', encoding='utf-8') as f:
        json.dump(construire(), f, indent=2, ensure_ascii=False)
    print('Ecrit : ' + SORTIE)
