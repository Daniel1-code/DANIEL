# DanCI Studio

Ensemble de 10 extensions Revit (2025, 2026, 2027) pour l'Afrique centrale, l'Afrique de l'Ouest
et le Sahel. Chaque extension a sa licence ; un pack ouvre les 10.

> DanCI Studio est une **aide à la vérification, pas une certification**. Les règles officielles
> ne sont jamais inventées : elles sont saisies et validées par l'utilisateur pour son pays.

* Organisation du package (base commune, licences, pays, langues, monnaies, règles) :
  [docs/ORGANISATION.md](docs/ORGANISATION.md)
* Extension 06 Change Tracker : [docs/CHANGE-TRACKER.md](docs/CHANGE-TRACKER.md)

## État

| N° | Extension | Version | État |
|---|---|---|---|
| 06 | Change Tracker | 0.1.0 | compilée 2025/2026/2027, tests automatiques OK, **pas encore essayée dans Revit** |
| 01 | BIM Doctor | — | prochaine |
| autres | — | — | voir ORGANISATION.md § 5 |

## Compiler

Prérequis : SDK .NET 8 et .NET 10 (voir `global.json`). Le Studio utilise les projets du BOQ
(`../boq/src`) : les deux dossiers doivent être présents.

```powershell
.\build-all.ps1            # 2025, 2026, 2027 + tests + zips dans artifacts\
```

Une seule version : `dotnet build DanCI.Studio.sln -c R2026`, puis
`dotnet test tests/DanCI.Studio.Tests -c R2026`.

## Installer

Dans le zip : `Installer.cmd` (Revit fermé). **Le BOQ doit être de la même livraison** (même version
de `DanCI.BOQ.Core.dll`), sinon l'installateur et l'extension le signalent.
