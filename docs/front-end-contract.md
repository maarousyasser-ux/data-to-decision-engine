# Contrat front-end ↔ contrôleurs (Amine → Oualid)

Ce document liste **ce que les vues Razor et les scripts `wwwroot/js` attendent des contrôleurs**.
Chaque vue reçoit un ViewModel de `Models/ViewModels/` ; les noms d'actions et de paramètres
ci-dessous sont ceux utilisés par les `asp-controller` / `asp-action` et par les appels `fetch`.

Règles communes :

- Toutes les actions `POST` sont protégées par `[ValidateAntiForgeryToken]`.
  - Formulaires : le jeton est injecté automatiquement par les tag helpers.
  - Appels JS (`fetch`/XHR) : le jeton est envoyé dans l'en-tête **`RequestVerificationToken`**
    (lu dans `#af-token`, rendu par `_Layout.cshtml`). Aucune configuration supplémentaire n'est
    nécessaire : c'est le nom d'en-tête par défaut d'ASP.NET Core.
- Messages flash : `TempData["Success"]` et `TempData["Error"]` sont affichés par `_Layout`.
- Erreurs JSON : renvoyer `{ "error": "message lisible" }` avec un code 4xx/5xx ; les scripts
  affichent ce message tel quel à l'utilisateur.
- Les rôles Identity s'appellent exactement `Admin`, `Analyste`, `Decideur` (constantes `AppRoles`).
  La sidebar masque Cleaning/Mapping au `Decideur` et la section Administration aux non-Admin.
- Les vues liées à un dataset placent `ViewData["DatasetId"]` (int) et `ViewData["DatasetName"]`
  elles-mêmes à partir du modèle : rien à faire côté contrôleur.
- Statuts de dataset : `Uploaded`, `Profiling`, `NeedsCleaning`, `Cleaning`, `Cleaned`, `Failed`
  (constantes `DatasetStatuses`).

## Account

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Account/Login?returnUrl=` | — | Vue `Login` avec `LoginViewModel` (layout `_AuthLayout`) |
| POST | `/Account/Login` | `LoginViewModel` | Redirect vers `ReturnUrl` ou `/Datasets` ; sinon `ModelState.AddModelError("", "Invalid email or password.")` et la vue |
| GET | `/Account/Register` | — | Vue `Register` avec `RegisterViewModel` |
| POST | `/Account/Register` | `RegisterViewModel` | Crée l'utilisateur avec le rôle `Analyste` ; erreurs Identity → `ModelState.AddModelError("", e.Description)` |
| POST | `/Account/Logout` | — | Redirect vers `/Account/Login` |

## Datasets

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Datasets` | — | `DatasetListViewModel` (`ShowOwner = true` pour l'Admin, `CanUpload = false` pour le Décideur) |
| POST | `/Datasets/Upload` | `multipart/form-data`, champ **`file`** | Si `Accept: application/json` : `200 { "id": 12, "redirectUrl": "/Profiling/Report/12" }` ou `400 { "error": "..." }`. Sinon (sans JS) : redirect. |
| GET | `/Datasets/Status/{id}` | — | `{ "status": "Profiling", "progress": 40 }` (`progress` 0–100 optionnel). Interrogé toutes les 3 s tant que le statut est `Uploaded`/`Profiling`/`Cleaning` ; la page se recharge dès qu'il change. |
| POST | `/Datasets/Delete/{id}` | — | Redirect vers `/Datasets` + `TempData["Success"]` |

## Profiling

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Profiling/Report/{id}` | — | `ProfilingViewModel`. Si le statut est occupé, la vue affiche la progression et interroge `/Datasets/Status/{id}`. `CanEdit = false` pour le Décideur. |
| POST | `/Profiling/SetType` | form `datasetId`, `columnName`, `type` (`Date`/`Number`/`Category`/`Text`) | Correction manuelle du type (CDC module 3.A) → relance du profiling → redirect vers `Report/{id}` |

## Cleaning

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Cleaning/Workspace/{id}` | — | `CleaningViewModel` (`Columns` avec `SuggestedStrategy` = clé de stratégie, `Steps` triés par `Order`, `ProjectedScore` = score après la dernière application/aperçu) |
| POST | `/Cleaning/Preview` | JSON `CleaningStepInputModel` `{ datasetId, columnName, action, value }` | JSON `CleaningPreviewViewModel` en camelCase : `{ columns, before, after, highlightColumn, affectedRows, projectedScore }`. `after[i] = null` = ligne supprimée. ~10 lignes suffisent, de préférence des lignes touchées par l'étape. |
| POST | `/Cleaning/AddStep` | form `DatasetId`, `ColumnName` (absent pour les doublons), `Action`, `Value` | Ajoute l'étape active → redirect vers `Workspace/{id}` |
| POST | `/Cleaning/Undo` | form `datasetId`, `stepId` | `IsActive = false` → redirect vers `Workspace/{id}` |
| POST | `/Cleaning/ApplyAll/{id}` | — | Lance `CleaningJob` (statut `Cleaning`) → redirect vers `Workspace/{id}` (la vue affiche la progression puis le bandeau « Cleaned file ready ») |

Clés d'actions utilisées par l'écran (`CleaningViewModel.DefaultStrategies()`) — à aligner sur le
registre du moteur (`engine/app/cleaning/registry.py`) :
`fill_median`, `fill_mean`, `fill_mode`, `fill_constant`, `drop_missing_rows`, `cap_iqr`,
`drop_outliers`, `dedupe_keep_first`, `dedupe_keep_last`, `standardize_dates`, `normalize_case`,
`trim_whitespace`.

## Mapping

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Mapping/Index/{id}` | — | `MappingViewModel` (≤ 4 `SampleValues` par colonne ; `SelectedRole` = mapping enregistré ou suggestion ; `ReusedFromDatasetName` si réutilisé) |
| POST | `/Mapping/Save` | form `MappingSaveModel` : `DatasetId`, `Columns[i].ColumnName`, `Columns[i].Role` | Valider côté serveur : `Date` et `Amount` présents, aucun rôle (hors `Ignore`) utilisé deux fois. OK → appel `/analyze` + `/insights` → redirect vers `/Dashboard/Index/{id}`. KO → vue avec `ErrorMessage`. |

## Dashboard

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Dashboard/Index/{id}?From=&To=&Category=&Region=` | `DashboardFilterViewModel` (query string, dates `yyyy-MM-dd`) | `DashboardViewModel`. `Kpis` dans l'ordre : revenu, commandes, panier moyen, taux de retour. Un KPI non calculable → `IsAvailable = false` + `UnavailableReason`. `CategoryRevenue` trié par revenu décroissant. `TopInsights` : 3 insights ouverts max, High d'abord. |

## Insights

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Insights/Index/{id?}?severity=` | — | `InsightsViewModel` (sans `id` : tous les datasets de l'utilisateur, `DatasetName` renseigné par insight) |
| POST | `/Insights/MarkDone/{id}` | — (en-tête antiforgery) | `200` (corps vide ou JSON). Sans JS : redirect vers la liste. |

## Reports

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Reports?datasetId=` | — | `ReportsViewModel` (`Datasets` = datasets `Cleaned` de l'utilisateur) |
| POST | `/Reports/Generate` | form `datasetId`, `format` (`PDF`/`CSV`/`XLSX`) | Génère, enregistre un `Report` → redirect vers `/Reports?datasetId=` + `TempData["Success"]` |
| GET | `/Reports/Download/{id}` | — | `FileResult` (vérifier la propriété du dataset) |

## Admin (rôle `Admin`)

| Méthode | Route | Modèle / corps | Réponse attendue |
|---|---|---|---|
| GET | `/Admin/Users` | — | `AdminUsersViewModel` (`CurrentUserId` = id de l'admin connecté) |
| POST | `/Admin/SetRole` | form `userId`, `role` | Redirect vers `Users` |
| POST | `/Admin/SetActive` | form `userId`, `active` (`true`/`false`) | Verrouille/déverrouille le compte (lockout) → redirect |
| GET | `/Admin/Rules` | — | `AdminRulesViewModel` (une ligne par `RuleSetting`) |
| POST | `/Admin/Rules` | form `Rules[i].Id`, `Rules[i].RuleKey`, `Rules[i].IsEnabled`, `Rules[i].Threshold` | Enregistre → redirect vers `Rules` + `TempData["Success"]` |

> La case « Enabled » envoie `true,false` quand elle est cochée et `false` sinon (même schéma que
> `asp-for` sur un booléen) : le model binder MVC prend la première valeur.
