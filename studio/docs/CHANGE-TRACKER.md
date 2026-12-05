# 06 Change Tracker — fiche de l'extension

**But :** comparer deux versions d'une maquette Revit et chiffrer l'écart avec les prix du BOQ.

Version **0.2.0** (0.1.0 + passage sur la base Revit commune du Studio, sans changement de
fonctionnement) — compilée pour Revit 2025, 2026 et 2027 et testée **hors de Revit** (tests
automatiques du calcul, de la comparaison, du chiffrage et des exports). **Pas encore essayée dans
Revit** : voir § 5.

---

## 1. Utilisation

1. **Instantané** (à chaque indice, avant d'envoyer des plans) : libellé (« Indice B — DCE »),
   avec ou sans le métré du BOQ. Le fichier `.dancisnap` est enregistré à côté de la maquette, dans
   `<maquette>_DanCI_instantanes`. La maquette n'est pas modifiée.
2. **Comparer** : A = un instantané ; B = la maquette ouverte (état actuel) ou un autre instantané.
   Cocher « Chiffrer l'écart » pour le coût.
3. Résultats : nombre d'éléments modifiés, ajoutés, supprimés, inchangés ; écart chiffré ;
   liste filtrable (type de changement, catégorie, recherche) ; détail « avant → après ».
4. Actions : **Sélectionner dans Revit**, **Colorer dans la vue** (vert = ajouté, orange = modifié ;
   Ctrl+Z ou « Effacer les couleurs »), **Rapport Excel** (5 feuilles), **CSV**.

## 2. Ce qui est comparé

* Éléments reconnus par leur **identifiant Revit stable** (UniqueId).
* Pour chaque élément : famille, type, niveau, sous-projet, position (tolérance 1 mm), rotation,
  encombrement, et tous ses paramètres (valeurs affichées par Revit).
* Les **types** sont suivis aussi : changer l'épaisseur d'un type de mur apparaît comme « type
  modifié ».
* Réglages modifiables dans `config/change_tracker.json` : tolérances, paramètres ignorés
  (« Modifié par »…), paramètres comptés comme dimensions, catégories ignorées.

## 3. Coût de l'écart

* Le moteur du BOQ calcule le devis de A et celui de B **avec les mêmes prix** : l'écart vient
  uniquement de la maquette.
* Prix utilisés, dans l'ordre : la bibliothèque choisie dans la fenêtre ; sinon celle de
  l'entreprise (réglée dans le BOQ) ; sinon celle de l'installation (**vide** : rien n'est chiffré).
* Un article sans prix n'est **jamais** chiffré : il est compté à part (« articles modifiés sans
  prix, hors total »).
* L'écart par élément est une **estimation** (part de l'élément dans chaque article) ; le total par
  article fait foi.
* Monnaie : celle des prix du BOQ. Si elle diffère de la monnaie du projet, un avertissement
  s'affiche ; aucun montant n'est converti.

## 4. Limites connues (à ne pas ignorer)

* **Deux maquettes sans lien** (maquette refaite, copiée par « Nouveau projet », export IFC
  réimporté) n'ont pas les mêmes identifiants : tout apparaîtrait supprimé puis ajouté. L'outil le
  détecte (moins de 20 % d'éléments communs) et l'écrit en tête du rapport.
* Les **maquettes liées** ne sont pas lues (seule l'instance du lien l'est).
* Le métré utilise les **règles d'extraction par défaut du BOQ** ; les réglages du métré propres à
  un projet BOQ ne sont pas repris.
* Les **monnaies du BOQ** sont aujourd'hui USD et CDF seulement : pour chiffrer en XAF, XOF, NGN,
  GHS…, il faut d'abord étendre les monnaies du BOQ (tâche à planifier, voir § 6).
* Le **PDF** du rapport n'est pas encore fait (Excel et CSV oui).
* Les comparaisons de paramètres portent sur les valeurs **affichées** (unités du projet) : un
  changement plus petit que la précision d'affichage n'est pas vu.

## 5. À vérifier dans Revit (protocole)

Sur une maquette réelle, dans chaque version de Revit (2025, 2026, 2027) :

1. Le panneau **Change Tracker** apparaît dans l'onglet **DanCI**, à côté de **Métré & BOQ**.
2. Licence : essai de 15 jours affiché ; une clé Change Tracker active ; une clé BOQ est refusée.
3. Instantané A sans modification, puis comparer avec « maquette ouverte » → **0 différence**.
4. Déplacer un mur, changer le type d'une porte, supprimer un poteau, ajouter une dalle, changer
   l'épaisseur d'un type de mur → les 5 changements apparaissent, avec le bon détail.
5. Chiffrage avec une bibliothèque de prix renseignée : comparer l'écart affiché à la différence
   des deux devis du BOQ (même portée « modèle entier »).
6. Sélection et couleurs dans un plan, une coupe, une vue 3D ; « Effacer les couleurs ».
7. Rapport Excel : 5 feuilles lisibles, en français puis en anglais (Réglages > Langue).
8. Temps de lecture sur la plus grosse maquette disponible (avec et sans métré).

Noter les résultats et les écarts : ils décident du passage en 1.0.

## 6. Suite prévue pour cette extension

* PDF du rapport (avec les composants PDF du BOQ).
* Monnaies XAF, XOF, NGN, GHS, GNF… dans le BOQ (pour chiffrer dans la monnaie du projet).
* Option « reprendre les réglages du métré du projet BOQ ».
* Lecture des maquettes liées.
