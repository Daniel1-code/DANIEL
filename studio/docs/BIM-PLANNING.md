# 03 BIM Planning — fiche de l'extension

**But :** relier un planning de chantier existant à la maquette Revit et montrer, **dans les vues
Revit**, l'état du chantier à une date choisie (4D).

Version **0.3.1** — compilée pour Revit 2025, 2026 et 2027 et testée **hors de Revit** (tests
automatiques de l'import, du rattachement, des états 4D, du fichier de projet et des rapports).
**Pas encore essayée dans Revit**, et **pas encore essayée avec de vrais fichiers P6 ou MS Project** :
voir § 6.

> **Choix retenu : 03 n'apporte que ce que DanCI BOQ n'a pas.** Le métré, le planning calculé depuis
> le métré, le Gantt, la courbe en S, le « Studio 4D » et les situations (5D) **restent dans DanCI
> BOQ**. BIM Planning ajoute : l'import d'un planning Primavera P6 / MS Project / CSV, le
> rattachement des éléments Revit aux activités (y compris par phase Revit) et les couleurs 4D dans
> les vues Revit.

---

## 1. Utilisation

1. Onglet **DanCI** > panneau **BIM Planning** > **Planning 4D**. La maquette est lue (fenêtre de
   progression, annulable). **Rien n'est modifié.**
2. **Importer un planning…** :
   * **Primavera P6** : fichier `.xer` (Fichier > Exporter > Primavera PM - (XER)) ;
   * **MS Project** : fichier `.xml` (Enregistrer sous > XML). P6 sait aussi exporter ce format ;
   * **CSV** (Excel « CSV séparateur point-virgule ») : colonnes `Code`, `Début`, `Fin` obligatoires ;
     `Libellé`, `Lot`, `Début réel`, `Fin réelle`, `Avancement` facultatives (noms anglais acceptés :
     `Activity ID`, `Activity Name`, `Start`, `Finish`, `% Complete`…). Dates `jj/mm/aaaa` ou
     `aaaa-mm-jj` ; le format américain `mm/jj` n'est **jamais deviné**.
   * Les remarques de l'import s'affichent en haut (codes en double, activités sans dates, fin avant
     début, dates illisibles). Le format `.mpp` n'est pas lu : l'enregistrer en `.xml`.
3. **Rattacher** les éléments aux activités : choisir une activité dans la liste, puis ajouter une ou
   plusieurs règles :
   * **niveau + catégorie** (ex. « Niveau 1 » + « Poteaux porteurs ») ;
   * **phase de création** Revit (ex. « Phase 2 ») ;
   * **paramètre = valeur** (ex. paramètre partagé « Code tâche » = `A1010`) — le plus fiable ;
   * **à la main** : « Rattacher la sélection Revit » / « Détacher la sélection ».
   Un élément peut dépendre de plusieurs activités (gros œuvre puis finitions).
4. **Date** : calendrier, curseur, boutons ◀ ▶ par jour, semaine ou mois. **Mode** :
   * **Prévu** : selon les dates du planning ;
   * **Réel** : selon les débuts et fins réels et l'avancement saisis dans le planning, **jusqu'à la
     date d'avancement** du planning (au-delà, le réel n'est pas connu : rien n'est inventé).
5. **Colorer la vue** : vert = terminé, orange = en cours, rouge = en retard (mode réel), bleu clair
   transparent = pas commencé. Change seulement l'affichage de la vue active, en une opération :
   **Ctrl+Z** ou **Effacer les couleurs** pour revenir. Avec ◀ ▶, la vue est recolorée à chaque pas.
6. **Sélectionner l'activité** / **Sélectionner les non rattachés** dans Revit ; **Rapport Excel**
   (5 feuilles : Synthèse, Tâches, Éléments rattachés, Non rattachés, Contrôles) ; **CSV** (élément →
   activités).
7. Tout est enregistré à côté de la maquette : `<maquette>_DanCI_planning4d.json` (planning importé,
   règles, date et mode). Un nouveau planning importé **garde les règles** ; celles dont l'activité a
   disparu sont signalées (« orphelines ») sans être effacées.

## 2. Contrôles affichés

* éléments rattachés à **aucune** activité (et pourcentage rattaché) ;
* éléments rattachés à **plusieurs** activités (à vérifier) ;
* activités **sans élément** (jalons exclus) ;
* règles **orphelines** (activité absente du nouveau planning) ;
* éléments rattachés à la main **supprimés** de la maquette ;
* en mode réel : date choisie **après la date d'avancement**.

## 3. Ce qui est lu

* **XER** : tables `PROJECT` (nom court, date d'avancement `last_recalc_date`), `PROJWBS`
  (organigramme, sans le nœud racine), `TASK` (code, nom, dates cibles sinon au plus tôt, dates
  réelles, % physique). Les activités « niveau d'effort » et « récapitulatif WBS » sont ignorées ;
  les jalons sont gardés (jamais comptés « sans élément »). Fichier en UTF-8 ou Windows-1252.
* **MS Project XML** : titre, date d'état, tâches (les tâches récapitulatives servent de chemin
  d'organigramme), code = WBS de la tâche (ou UID si le WBS est vide ou en double).
* **Maquette** : éléments de modèle ayant une géométrie (hors pièces, surfaces, caméras, lignes
  d'esquisse) ; niveau, catégorie, phase de création, et les paramètres utilisés dans les règles
  (occurrence, sinon type).

## 4. Limites connues

* L'import XER et MS Project XML a été écrit d'après la structure publiée de ces formats et testé
  avec des fichiers **écrits à la main**, pas encore avec des exports réels de P6 ou MS Project :
  **à vérifier en premier** (§ 6).
* **Pas d'export vers P6 depuis BIM Planning** : l'export MS Project XML (que P6 importe) existe déjà
  dans DanCI BOQ (planning calculé depuis le métré). Le renvoi des codes d'activité vers la maquette
  (remplir un paramètre « Code tâche ») est prévu (§ 7).
* Les **maquettes liées** ne sont pas lues ; les éléments des liens ne sont pas colorés.
* Une vue dont le **gabarit** bloque les remplacements graphiques ne peut pas être colorée : l'outil
  le dit.
* Les couleurs restent dans la vue tant qu'on ne les efface pas (elles sont enregistrées avec la
  maquette, comme toute modification graphique d'une vue).
* Pas de coûts dans BIM Planning (5D) : c'est le rôle de DanCI BOQ.

## 5. Base commune

Troisième extension sur `DanCI.Studio.RevitCommon` (licence, réglages, style, boutons communs).
Le texte traduisible des remarques (`LocalText`) a été déplacé dans `DanCI.Studio.Common` pour servir
à BIM Doctor et à BIM Planning. **Même livraison pour toutes les extensions et le BOQ** (0.3.1 pour le
Studio, BOQ 0.132.0).

## 6. À vérifier dans Revit (protocole)

Dans chaque version de Revit (2025, 2026, 2027) :

1. Le panneau **BIM Planning** apparaît dans l'onglet **DanCI** à côté des autres ; essai de 15 jours
   propre à BIM Planning ; une clé « Pack complet » est acceptée, une clé BIM Doctor refusée.
2. Importer **un vrai `.xer` de P6** et **un vrai `.xml` de MS Project** d'un de vos chantiers :
   comparer le nombre d'activités, les codes, les dates et l'organigramme avec P6 / MS Project.
3. Importer un CSV enregistré depuis Excel français (point-virgule, dates jj/mm/aaaa).
4. Règles : niveau + catégorie, phase, paramètre, sélection manuelle → le nombre d'éléments par
   activité est juste ; « Sélectionner l'activité » montre les bons éléments.
5. Colorer un plan, une coupe, une vue 3D ; ◀ ▶ semaine par semaine ; Ctrl+Z ; « Effacer les
   couleurs ». Essayer une vue avec gabarit.
6. Fermer et rouvrir la maquette : planning, règles, date et mode sont retrouvés.
7. Réimporter un planning modifié (une activité supprimée) : règle orpheline signalée.
8. Rapport Excel en français puis en anglais.
9. Temps de lecture et de coloration sur la plus grosse maquette disponible.

Noter les résultats et les écarts : ils décident du passage en 1.0.

## 7. Suite prévue pour cette extension

* Écrire le code d'activité dans un paramètre des éléments (pour les nomenclatures Revit).
* Lien avec les phases Revit dans l'autre sens (créer ou proposer des phases depuis le planning).
* Vidéo / suite d'images de la 4D (une image par semaine).
* Lecture des maquettes liées.
