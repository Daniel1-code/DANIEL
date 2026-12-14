# Hangar paramétrique – Revit 2026 / Dynamo Player

Le hangar se pilote depuis une petite fenêtre de saisie. **On n'ouvre jamais le graphe Dynamo.**

## Installation

1. Copier `HangarParametrique.dyn` dans un dossier (par exemple `Documents\Dynamo\Player`).
2. Dans Revit 2026 : **Gérer → Dynamo Player** → icône dossier → choisir ce dossier.

## Utilisation

1. Ouvrir une vue en plan (le plan de référence de la toiture y est créé).
2. Dans Dynamo Player, cliquer sur ▶ **Hangar paramétrique**.
3. La fenêtre s'ouvre avec les dernières valeurs utilisées :

| Groupe | Paramètres |
|---|---|
| Dimensions | longueur, largeur (portée), hauteur à la sablière, hauteur au faîtage, entraxe des portiques, débord de toiture |
| Portes | emplacement (aucune / pignon Ouest / pignon Est / les deux), largeur, hauteur |
| Position | origine X / Y (coin Sud-Ouest) |
| Types Revit | niveau, type de mur, dalle, toiture, famille de poteau structurel (facultatif) |

L'aperçu (coupe sur le pignon et plan) ainsi que la surface, le volume et la pente se mettent à jour pendant la saisie.
Les valeurs incohérentes bloquent le bouton (par exemple un faîtage plus bas que la sablière, ou une porte plus large que le pignon).

4. **Générer / Mettre à jour** : l'ancien hangar est supprimé puis reconstruit avec les nouvelles cotes.
   **Supprimer le hangar** : retire le hangar du modèle. **Annuler** : ne change rien.

Pour modifier le hangar, il suffit de relancer le script depuis Dynamo Player.

## Ce qui est créé

- une dalle (facultative) ;
- deux longs pans à la hauteur de la sablière ;
- deux pignons dont le profil suit les deux pentes ;
- une toiture par extrusion à deux versants avec débord (facultative) ;
- des ouvertures de porte dans les pignons ;
- des poteaux structurels à chaque portique, sur les deux longs pans (facultatifs).

Chaque élément porte le commentaire `HANGAR_PARAMETRIQUE`, ce qui permet au script de les retrouver au lancement suivant.
**Ne pas utiliser ce commentaire sur d'autres éléments**, sinon ils seraient supprimés à la mise à jour.
Les dernières valeurs saisies sont enregistrées dans `%APPDATA%\HangarParametrique\parametres.json`.
Toute la génération se fait dans une seule sous-transaction : en cas d'erreur, rien n'est laissé à moitié construit.

## Modifier le script

Le code source est `hangar_parametrique.py`. Après modification, regénérer le `.dyn` avec la commande suivante :

```bash
python build_dyn.py
```

Le nœud Python utilise le moteur **CPython3**. Si Dynamo propose PythonNet3, le code est compatible avec les deux moteurs.
