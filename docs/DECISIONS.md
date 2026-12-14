# Architecture Decisions

## Profiling API request and response

The `/profile` endpoint accepts `POST` JSON with a local `file_path` and an optional
`options` object:

```json
{
  "file_path": "engine/tests/data/generated.csv",
  "options": {
    "columns": null,
    "include_masks": false
  }
}
```

The response exposes `rows`, `column_count`, `table`, `column_profiles`, `file`,
and `options`. The `table` contains the Profiling screen fields:
`column`, `type`, `missing`, `issue`, and `suggested_fix`.

Outlier masks are excluded by default because lists for every row add substantial
response size. They are included as boolean lists only when
`options.include_masks` is `true`.

## Quality score weights

The `/profile` response includes a deterministic `quality_score` from 0 to 100.
The score combines missing values, duplicates, IQR outliers, and format issues
using configurable weights. The default weights are 27, 25, 24, and 24,
respectively. Administrators can override them through the
`QUALITY_SCORE_WEIGHTS` environment variable or the quality-weight constants in
`engine/app/config.py`.
## Cleaning step request format

Each cleaning operation is represented as one JSON object with a strategy name,
target column, and a params object:

```json
{
  "strategy": "fill_constant",
  "column": "category",
  "params": {
    "value": "unknown"
  }
}
```

The strategy name is resolved through the cleaning registry. `params` is `{}` when
the strategy needs no options. The initial missing-value strategies are
`fill_median`, `fill_mean`, `fill_mode`, `fill_constant`, and `drop_rows`.
Median and mean require numeric columns; mode and constant can fill categorical
or numeric columns; drop rows removes rows missing the selected column. Each
strategy receives a DataFrame, column name, and params mapping and returns a
modified copy without mutating its input.

The outlier and duplicate strategies are `cap_iqr` and `remove_duplicates`.
`cap_iqr` requires a numeric column and uses the same 1.5-IQR bounds as profiling.
`remove_duplicates` accepts `{"keep":"first"}` or `{"keep":"last"}` and uses
the selected column (or `params.subset`) to identify duplicates; a null column
means whole-row duplicates. `apply_strategy_with_report` returns the cleaned
DataFrame, changed count, unit (`cells` or `rows`), and a human-readable message.

Date formatting uses the `standardize_dates` strategy and writes dates as
`YYYY-MM-DD`. Numeric dates with an ambiguous day and month are interpreted
day-first, so `03/04/2025` becomes `2025-04-03`. Unparseable non-empty date
values become missing and are included in the strategy report's `invalid_count`.
The `normalize_case` strategy trims and collapses whitespace and converts text to
uppercase, so category variants such as `casablanca` and ` CASABLANCA ` match.

Cleaning replays the active step list from a newly loaded raw file on each run;
it never reuses a previous cleaned result. Preview sampling uses a fixed random
seed (default `42`) and returns the sampled row index, before/after values for
affected columns, and the step change logs.

The `/clean/preview` and `/clean/apply` endpoints accept only input paths that
resolve inside the repository's `storage/` directory. Apply writes a unique CSV
under `storage/cleaned/` and returns its path, before/after row counts, cleaning
logs, and the score recomputed from the output data. The default weights were
calibrated against the included cleaning API sample: its raw score is about 63
and its cleaned score is about 92; actual scores depend on the input data and
the selected active steps.

## Décisions front-end (Amine)

| # | Date | Auteur | Décision | Statut |
|---|---|---|---|---|
| D1 | 2026-12-10 | Amine | Langue de l'interface : **anglais** (libellés des maquettes : *Start cleaning*, *Choose a fix*, *Build dashboard*…). Documentation en français. | Proposée |
| D2 | 2026-12-10 | Amine | Identifiant de dataset côté vues : **`int`** (`DatasetId`). Le GUID ne sert qu'au nom du fichier sur disque. | Proposée |
| D3 | 2026-12-10 | Amine | Statuts de dataset : `Uploaded`, `Profiling`, `NeedsCleaning`, `Cleaning`, `Cleaned`, `Failed` (`DatasetStatuses`). Ajout de `Uploaded`, `Cleaning` et `Failed` aux trois statuts du CDC pour afficher la file d'attente, le rejeu en cours et les erreurs. | Proposée |
| D4 | 2026-12-10 | Amine | Rôles Identity : `Admin`, `Analyste`, `Decideur` (sans accent dans la clé, « Décideur » à l'affichage). Inscription = `Analyste` par défaut ; l'Admin attribue les rôles. | Proposée |
| D5 | 2026-12-10 | Amine | Rôles de mapping : ajout de **`Region`**, **`OrderId`** et **`Return`** aux cinq rôles du CDC. Sans eux, le filtre Région, le nombre de commandes distinctes et le taux de retour (exigés par le module 6) ne peuvent pas être calculés. Obligatoires : `Date` et `Amount`. Impact moteur : `/analyze` doit accepter ces rôles. | Proposée — à valider avec Yasser |
| D6 | 2026-12-10 | Amine | Clés des stratégies de nettoyage utilisées par l'écran Cleaning (voir `front-end-contract.md`). Doivent être identiques au registre `engine/app/cleaning/registry.py`. | Proposée — à valider avec Yasser |
| D7 | 2026-12-10 | Amine | Appels JS : jeton antiforgery dans l'en-tête `RequestVerificationToken` ; erreurs JSON au format `{ "error": "..." }`. | Proposée |
| D8 | 2026-12-10 | Amine | `wwwroot/lib/jquery` est vide dans le dépôt : jQuery 3.7.1 est chargé depuis `code.jquery.com` (avec SRI) uniquement pour la validation client des formulaires Account. Chart.js 4.4.1 depuis jsDelivr, police Inter depuis Google Fonts. Les autres scripts sont en JavaScript natif. | Proposée |


---

# Journal des décisions

Toute décision qui touche le contrat d'API, le modèle de données ou un fichier partagé est notée ici
(règle de collaboration n° 2). Statut : **Proposée** (à valider par les trois membres) ou **Validée**.

| # | Date | Auteur | Décision | Statut |
|---|---|---|---|---|
| D1 | 2026-12-10 | Amine | Langue de l'interface : **anglais** (libellés des maquettes : *Start cleaning*, *Choose a fix*, *Build dashboard*…). Documentation en français. | Proposée |
| D2 | 2026-12-10 | Amine | Identifiant de dataset côté vues : **`int`** (`DatasetId`). Le GUID ne sert qu'au nom du fichier sur disque. | Proposée |
| D3 | 2026-12-10 | Amine | Statuts de dataset : `Uploaded`, `Profiling`, `NeedsCleaning`, `Cleaning`, `Cleaned`, `Failed` (`DatasetStatuses`). Ajout de `Uploaded`, `Cleaning` et `Failed` aux trois statuts du CDC pour afficher la file d'attente, le rejeu en cours et les erreurs. | Proposée |
| D4 | 2026-12-10 | Amine | Rôles Identity : `Admin`, `Analyste`, `Decideur` (sans accent dans la clé, « Décideur » à l'affichage). Inscription = `Analyste` par défaut ; l'Admin attribue les rôles. | Proposée |
| D5 | 2026-12-10 | Amine | Rôles de mapping : ajout de **`Region`**, **`OrderId`** et **`Return`** aux cinq rôles du CDC. Sans eux, le filtre Région, le nombre de commandes distinctes et le taux de retour (exigés par le module 6) ne peuvent pas être calculés. Obligatoires : `Date` et `Amount`. Impact moteur : `/analyze` doit accepter ces rôles. | Proposée — à valider avec Yasser |
| D6 | 2026-12-10 | Amine | Clés des stratégies de nettoyage utilisées par l'écran Cleaning (voir `front-end-contract.md`). Doivent être identiques au registre `engine/app/cleaning/registry.py`. | Proposée — à valider avec Yasser |
| D7 | 2026-12-10 | Amine | Appels JS : jeton antiforgery dans l'en-tête `RequestVerificationToken` ; erreurs JSON au format `{ "error": "..." }`. | Proposée |
| D8 | 2026-12-10 | Amine | `wwwroot/lib/jquery` est vide dans le dépôt : jQuery 3.7.1 est chargé depuis `code.jquery.com` (avec SRI) uniquement pour la validation client des formulaires Account. Chart.js 4.4.1 depuis jsDelivr, police Inter depuis Google Fonts. Les autres scripts sont en JavaScript natif. | Proposée |
| D9 | 2026-12-10 | Amine / Oualid | Culture d'affichage : `UseRequestLocalization` avec `en-US` pour tout le monde (fait dans `Program.cs`). | Appliquée |
| D10 | 2026-12-10 | Oualid | Base de données : **SQL Server** (répartition des tâches ; LocalDB en développement, `mssql/server:2022` dans Docker). Le CDC v1.0 indiquait PostgreSQL : passer à Npgsql ne demanderait que de changer `UseSqlServer` et de régénérer la migration. | Proposée |
| D11 | 2026-12-10 | Oualid | Framework : **net10.0** (LTS, seul SDK installé) pour le web et les tests. | Proposée |
| D12 | 2026-12-10 | Oualid | Contrat du moteur rédigé à partir des DTO : `docs/api-contract/openapi.yaml` (camelCase, `fileRef` relatif à `storage/`, en-tête `X-API-Key`, erreurs `{ "error": "..." }`, `/clean/preview` = étapes actives + nouvelle étape). | Proposée — à valider avec Yasser |
| D13 | 2026-12-10 | Oualid | Visibilité : l'Analyste voit ses datasets ; l'Admin et le **Décideur** voient tous les datasets, le Décideur en lecture seule (sans cela il n'aurait rien à consulter). Un dataset d'un autre utilisateur répond **404** (ne révèle pas son existence). | Proposée |
| D14 | 2026-12-10 | Oualid | Moteur de développement C# (`Engine:Mode = Fake`, actif en Development) qui implémente le même contrat que FastAPI pour travailler et tester sans Python. Ce n'est pas l'implémentation de référence : algorithmes, formule du score et performances relèvent du moteur Python. | Proposée |
| D15 | 2026-12-10 | Oualid | Tâches longues : file en mémoire (`Channel`) + `BackgroundService`, 2 jobs en parallèle ; le statut est en base, donc les jobs interrompus par un redémarrage sont relancés au démarrage. Pas de Hangfire pour rester simple. | Proposée |
| D16 | 2026-12-10 | Oualid | Mots de passe : 8 caractères min., majuscule, minuscule, chiffre ; verrouillage 10 min après 5 échecs. Comptes de démonstration créés uniquement en Development (`Demo1234`). | Proposée |

## Web back-end against the current engine (13/12/2026)

- `PythonEngineClient` adapts the web DTOs to the JSON `engine/` accepts today (`file_path`, `strategy/column/params`). `engine/` is unchanged.
- `/analyze` and `/insights` are not implemented in `engine/` yet: they are computed in C# until they are.
- `drop_outliers` and `trim_whitespace` are not in the engine registry: the screen shows an error for them.
- The solution targets .NET 10 (LTS), matching the Dockerfile and the installed SDK.
- Run the real engine from the repository root: `uvicorn engine.app.main:app --host 127.0.0.1 --port 8000`, then start the web app with `Engine__Mode=Http`.
- Open points: `engine/Dockerfile` is empty, the engine does not check `X-API-Key`, and `/profile` accepts any path.

## Cahier des charges V3 (2026-12-14) — décisions à valider en équipe

| Sujet | Décision |
|---|---|
| Plateforme | .NET 8 et PostgreSQL (Npgsql). Les migrations SQL Server sont remplacées par une migration PostgreSQL : une ancienne base locale n'est pas reprise. |
| Mots de passe | 12 caractères minimum, sans règle de composition ; mots courants refusés. Remplace D16. |
| Import | La détection d'encodage, séparateur, feuille et en-tête est faite en C# en attendant `POST /inspect`. Le moteur lit une copie CSV UTF-8 normalisée ; le brut n'est pas modifié. |
| Mapping | Revenu = Amount, sinon Quantity × UnitPrice (auparavant Amount × Quantity). |
| Langue et formats | Interface en anglais ; affichage MAD, jj/mm/aaaa, nombres au format français. |
| Partage | Un Décideur ne voit que les datasets partagés ; l'export demande une permission distincte. |

