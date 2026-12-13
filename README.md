# DataToDecision — Data-to-Decision Engine

Plateforme Web qui transforme un fichier CSV/Excel brut en indicateurs fiables et en
recommandations chiffrées, en six étapes : **Datasets → Profiling → Cleaning → Mapping → Dashboard → Insights**.

Projet EMSI Casablanca · 4IIR · ASP.NET Core MVC + Python FastAPI · 2026.

| | |
|---|---|
| ![Dashboard](docs/manuel/captures/06-dashboard.png) | ![Cleaning](docs/manuel/captures/04-cleaning.png) |

## Architecture

```
Navigateur ──► ASP.NET Core MVC (web/) ──REST/JSON──► FastAPI (engine/)
                     │                                     │
                     ▼                                     ▼
              Base de données  ◄── métadonnées      storage/ (raw, cleaned, reports)
```

- `web/` — application ASP.NET Core MVC : interface Razor, Identity, EF Core, tâches de fond, rapports.
- `engine/` — moteur Python : profiling, score qualité, nettoyage et rejeu, KPI, insights.
- `storage/` — fichiers partagés ; `raw/` n'est jamais modifié.
- `docs/` — cahier des charges, contrats, décisions, UML, manuel, plan de test.

## Démarrage

### En local (développement, sans Python)

Prérequis : SDK .NET 10 et SQL Server LocalDB (installé avec Visual Studio).

```bash
cd web/src/DataToDecision.Web
dotnet run
```

- La base `DataToDecision` est créée et migrée automatiquement sur `(localdb)\MSSQLLocalDB`.
- En Development, le moteur intégré (`Engine:Mode = Fake`) remplace le service Python.
- Comptes créés au premier démarrage (Development uniquement) :

| Email | Mot de passe | Rôle |
|---|---|---|
| `admin@d2d.local` | `Admin1234` | Admin |
| `analyste@d2d.local` | `Demo1234` | Analyste |
| `analyste2@d2d.local` | `Demo1234` | Analyste |
| `decideur@d2d.local` | `Demo1234` | Décideur |

Pour utiliser le vrai moteur Python : lancer `engine/` sur le port 8000 et passer
`Engine__Mode=Http` (variable d'environnement) ou modifier `appsettings.Development.json`.

### Avec Docker

```bash
cp .env.example .env        # puis renseigner les secrets
docker compose up --build   # web sur http://localhost:8080
```

`web`, `engine`, `db` (SQL Server 2022) et un volume `storage` partagé entre `web` et `engine`.
Le moteur n'est pas exposé hors du réseau Docker. Sans moteur Python :
`ENGINE_MODE=Fake docker compose up --build web db`.

### Tests

```bash
cd web
dotnet test                 # 37 tests xUnit (stockage, client du moteur, contrôleur Datasets, nettoyage, mapping)
```

### Migrations

```bash
cd web/src/DataToDecision.Web
dotnet ef migrations add <Nom> --output-dir Data/Migrations
```

## Équipe

| Membre | Responsabilité |
|---|---|
| Yasser | Moteur de données Python et KPI (`engine/`) |
| Oualid | Back-end ASP.NET, base de données, intégration, Docker |
| Amine | Front-end (Views, `wwwroot`, ViewModels), tests fonctionnels, documentation (`docs/`) |

## Documentation

| Document | Contenu |
|---|---|
| [docs/cahier-des-charges.md](docs/cahier-des-charges.md) | Cahier des charges v1.1 |
| [docs/DECISIONS.md](docs/DECISIONS.md) | Journal des décisions d'équipe |
| [docs/front-end-contract.md](docs/front-end-contract.md) | Routes, ViewModels et JSON attendus par les écrans |
| [docs/api-contract/openapi.yaml](docs/api-contract/openapi.yaml) | Contrat de l'API du moteur Python |
| [docs/uml/](docs/uml/) | Cas d'utilisation, classes, séquences (PlantUML) |
| [docs/manuel/manuel-utilisateur.md](docs/manuel/manuel-utilisateur.md) | Manuel utilisateur illustré |
| [docs/tests/plan-de-test.md](docs/tests/plan-de-test.md) | 76 scénarios de test fonctionnel |
| [docs/tests/rapport-de-tests.md](docs/tests/rapport-de-tests.md) | Rapport de la campagne de tests |

Les diagrammes `.puml` s'ouvrent avec l'extension PlantUML de VS Code ou sur https://www.plantuml.com/plantuml.

## Front-end

- Charte : barre latérale sombre, accent indigo `#4f46e5`, police Inter, badges High/Medium/Info,
  Bootstrap 5.3 personnalisé dans `wwwroot/css/site.css`.
- Partiels partagés : `_Layout`, `_AuthLayout`, `_Sidebar`, `_KpiCard`, `_StatusBadge`.
- Scripts (JavaScript natif) : `site.js` (fetch + antiforgery, polling des statuts, confirmations),
  `upload.js`, `cleaning.js`, `mapping.js`, `dashboard.js` (Chart.js 4), `insights.js`.
