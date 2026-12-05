# DanCI Studio

Ensemble de 10 extensions Revit (2025, 2026, 2027) pour l'Afrique centrale, l'Afrique de l'Ouest
et le Sahel. Chaque extension a sa licence ; un pack ouvre les 10.

> DanCI Studio est une **aide à la vérification, pas une certification**. Les règles officielles
> ne sont jamais inventées : elles sont saisies et validées par l'utilisateur pour son pays.

* Organisation du package (base commune, licences, pays, langues, monnaies, règles) :
  [docs/ORGANISATION.md](docs/ORGANISATION.md)
* Extension 06 Change Tracker : [docs/CHANGE-TRACKER.md](docs/CHANGE-TRACKER.md)
* Extension 01 BIM Doctor : [docs/BIM-DOCTOR.md](docs/BIM-DOCTOR.md)
* Extension 03 BIM Planning : [docs/BIM-PLANNING.md](docs/BIM-PLANNING.md)

## État

| N° | Extension | Version | État |
|---|---|---|---|
| 06 | Change Tracker | 0.3.1 | compilée 2025/2026/2027, tests automatiques OK, **pas encore essayée dans Revit** |
| 01 | BIM Doctor | 0.3.1 | compilée 2025/2026/2027, tests automatiques OK, **pas encore essayée dans Revit** |
| 03 | BIM Planning | 0.3.1 | compilée 2025/2026/2027, tests automatiques OK, **pas encore essayée dans Revit ni avec de vrais fichiers P6 / MS Project** |
| autres | — | — | voir ORGANISATION.md § 5 |

**0.3.1** : correction des boutons grisés en permanence dans Revit (Diagnostic, Instantané, Comparer,
Réglages, Licence, À propos), constatée dans Revit sur la 0.2.0. Cause : la classe qui dit à Revit
« ce bouton est disponible » était dans la DLL commune ; Revit la cherche dans la DLL de l'extension.

## Compiler

Prérequis : SDK .NET 8 et .NET 10 (voir `global.json`). Le Studio utilise les projets du BOQ
(`../boq/src`) : les deux dossiers doivent être présents.

```powershell
.\build-all.ps1            # 2025, 2026, 2027 + tests + zips dans artifacts\
```

Une seule version : `dotnet build DanCI.Studio.sln -c R2026`, puis
`dotnet test tests/DanCI.Studio.Tests -c R2026`.

## Installer

Un zip par extension ; dans chaque zip : `Installer.cmd` (Revit fermé). **Le BOQ et toutes les
extensions du Studio doivent être de la même livraison**, sinon l'installateur et l'extension le
signalent.
