# 01 BIM Doctor — fiche de l'extension

**But :** contrôler la santé d'une maquette Revit, donner une note sur 100, dire pour chaque point
pourquoi il compte et comment le corriger dans Revit, et suivre l'évolution d'un diagnostic à l'autre.

Version **0.3.0** (même fonctionnement que 0.2.0 ; livrée avec BIM Planning) — compilée pour Revit 2025, 2026 et 2027 et testée **hors de Revit** (tests
automatiques des contrôles, de la note, des seuils, de l'historique, des textes FR/EN et des
rapports). **Pas encore essayée dans Revit** : voir § 6.

> Les seuils sont des **propositions DanCI** (pratique courante des bureaux d'études), modifiables
> dans `config/bim_doctor.json`. Ce ne sont pas des normes. BIM Doctor est une aide au contrôle,
> pas une certification.

---

## 1. Utilisation

1. Onglet **DanCI** > panneau **BIM Doctor** > **Diagnostic**.
2. La maquette est lue (fenêtre de progression, annulable). **Rien n'est modifié.**
3. La fenêtre montre : la note sur 100 et le verdict, le nombre de points « à corriger », « à
   vérifier », « conformes », la note du diagnostic précédent, puis la liste des contrôles (les plus
   graves en premier).
4. Pour le contrôle choisi : la mesure, les seuils, **Pourquoi**, **Comment corriger**, le détail
   (types d'avertissements, fichiers DAO, pièces en double…).
5. Boutons :
   * **Sélectionner dans Revit** : sélectionne les éléments concernés et les montre ;
   * **Épingler** (contrôle « Niveaux, quadrillages et liens épinglés » seulement) : épingle les
     niveaux, quadrillages et liens non épinglés. **Seule action qui modifie la maquette** :
     une transaction, annulable par Ctrl+Z ;
   * **Rapport Excel** (5 feuilles : Synthèse, Contrôles, Éléments, Avertissements Revit,
     Historique) et **CSV**.
6. Chaque diagnostic est ajouté à l'historique, à côté de la maquette :
   `<maquette>_DanCI_bimdoctor\historique.json` (200 diagnostics au plus).

## 2. Les 17 contrôles

| Thème | Contrôle | Mesure | Vérifier ≥ | Corriger ≥ | Poids |
|---|---|---|---|---|---|
| Qualité | Avertissements Revit | avertissements pour 100 éléments | 1 | 5 | 15 |
| Qualité | Pièces | non placées + non fermées + numéros en double (même niveau) | 1 | 10 | 8 |
| Qualité | Niveaux en double | même altitude (au cm) ou même nom | 1 | 3 | 4 |
| Performance | Taille du fichier | Mo | 200 | 400 | 5 |
| Performance | Fichiers DAO importés | imports non liés | 1 | 5 | 10 |
| Performance | Éléments purgeables | API Revit « éléments non utilisés » | 100 | 500 | 5 |
| Familles | Familles in situ | éléments in situ | 5 | 20 | 8 |
| Familles | Familles inutilisées | familles chargeables sans instance | 20 | 80 | 5 |
| Familles | Modèles génériques | % des éléments | 5 | 15 | 5 |
| Vues et feuilles | Vues hors feuilles | % des vues (hors gabarits, nomenclatures, légendes) | 40 | 70 | 6 |
| Vues et feuilles | Vues sans gabarit | % des plans, coupes, élévations | 50 | 80 | 4 |
| Organisation | Liens Revit | liens déchargés | 1 | 1 | 8 |
| Organisation | Épinglage | niveaux, quadrillages, liens non épinglés | 1 | 10 | 5 |
| Organisation | Groupes inutilisés | types de groupes sans instance | 5 | 20 | 3 |
| Organisation | Sous-projets | un seul sous-projet utilisé (maquette partagée) | 1 | — | 3 |
| Organisation | Informations du projet | champs manquants (nom, numéro, client, adresse) | 1 | 3 | 4 |
| Organisation | Conventions de nommage | noms non conformes | 1 | 20 | 5 |

**Note sur 100** : chaque contrôle noté rapporte son poids (conforme), la moitié (à vérifier) ou
rien (à corriger). Verdict : ≥ 85 « bonne santé », ≥ 60 « à soigner », sinon « à reprendre »
(réglables : `goodScore`, `fairScore`).

**Jamais deviné :** une information absente (maquette non enregistrée → taille inconnue ; pas de
pièces ; maquette non partagée ; version de Revit sans « éléments non utilisés ») donne
« Non disponible », hors note. Un contrôle désactivé ou une convention de nommage vide donne
« Non configuré », hors note.

## 3. Réglages de l'entreprise (`config/bim_doctor.json`)

* Pour chaque contrôle : `enabled`, `weight`, `warn`, `fail`.
* `projectInfoRequired` : informations du projet exigées.
* `projectInfoPlaceholders` : valeurs laissées par le gabarit Revit, comptées comme manquantes.
  Seules les valeurs du gabarit anglais sont livrées (« Project Name »…) : **ajoutez celles de votre
  gabarit** (DanCI ne les invente pas).
* `naming` : conventions de nommage (expressions régulières) pour les vues, feuilles, niveaux.
  **Vides à la livraison : aucune convention n'est imposée.** Exemple pour les feuilles :
  `^[A-Z]{2,4}-\d{3} - .+$`.
* Le fichier est dans le dossier d'installation (`DanCI.BimDoctor\config\`). Il est remplacé à
  chaque mise à jour : gardez une copie de vos réglages.

## 4. Limites connues

* **Familles inutilisées** : une famille est « utilisée » si un élément du projet (instance,
  étiquette, cartouche…) a l'un de ses types. Les familles de profils sont ignorées. Une famille
  utilisée seulement comme valeur d'un paramètre (ex. type de panneau de porte) peut apparaître
  inutilisée : **vérifier la liste avant de purger**.
* **Avertissements** : regroupés par texte (le texte vient de Revit, dans la langue de Revit).
* **Pièces non fermées** : une pièce placée de surface nulle (non fermée ou redondante).
* Les **maquettes liées** ne sont pas diagnostiquées (seul leur chargement l'est).
* Les **maquettes dans le cloud** (ACC) : pas de taille de fichier ni d'historique (pas de dossier
  local).
* La **charte de modélisation pour le métré** reste dans DanCI BOQ (Contrôle de la maquette) :
  BIM Doctor ne la duplique pas.

## 5. Base commune

BIM Doctor est la deuxième extension : la partie Revit commune a été sortie de Change Tracker dans
`DanCI.Studio.RevitCommon` (contexte de l'extension, licence, fenêtre des réglages, style, icônes,
boutons Réglages / Licence / À propos, vérification de la base partagée). Change Tracker l'utilise
aussi : **même livraison pour toutes les extensions** (l'installateur et l'extension le signalent).

## 6. À vérifier dans Revit (protocole)

Dans chaque version de Revit (2025, 2026, 2027) :

1. Le panneau **BIM Doctor** apparaît dans l'onglet **DanCI**, à côté de **Change Tracker** et de
   **Métré & BOQ** (les trois installés ensemble).
2. Licence : essai de 15 jours propre à BIM Doctor ; une clé Change Tracker est refusée ; une clé
   « Pack complet » est acceptée.
3. Sur une maquette de test : ajouter un DWG importé, une famille in situ, deux niveaux à la même
   altitude, une pièce non placée, désépingler un niveau → chaque point apparaît dans le bon contrôle.
4. **Sélectionner dans Revit** sur chaque contrôle qui a des éléments.
5. **Épingler** puis Ctrl+Z : la maquette revient à l'état d'avant.
6. Comparer le nombre d'avertissements à Gérer > Avertissements, et le nombre d'éléments purgeables
   à Gérer > Purger.
7. Relancer : la note précédente s'affiche ; `historique.json` existe à côté de la maquette.
8. Rapport Excel en français puis en anglais (Réglages > Langue).
9. Temps de lecture sur la plus grosse maquette disponible.

Noter les résultats et les écarts : ils décident du passage en 1.0.
