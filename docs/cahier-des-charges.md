# Cahier des charges — DataToDecision

**Data Analysis & Decision Support Platform**
Projet académique — EMSI Casablanca — 4IIR · Équipe : Yasser, Oualid, Amine · Application Web

| Version | Date | Auteur | Modifications |
|---|---|---|---|
| 1.0 | Nov. 2026 | Équipe | Version initiale (PDF) |
| 1.1 | 10/12/2026 | Amine | Mise à jour : répartition réelle (§6), statuts et rôles de mapping complétés (§3), contrat front-end (§4.5), points ouverts (§13). Les changements sont signalés par **[v1.1]**. |

---

## 1. Présentation générale

### 1.1 Contexte

Les entreprises exportent leurs données (ventes, commandes, clients, produits…) en CSV ou Excel.
Ces fichiers contiennent des valeurs manquantes, des doublons, des dates de formats différents,
des nombres incorrects, des valeurs aberrantes et des catégories incohérentes, ce qui les rend
difficiles à exploiter et peut conduire à de mauvaises décisions.

### 1.2 Problématique

Comment transformer automatiquement un fichier brut, incomplet et désorganisé en informations
fiables, en indicateurs de performance et en recommandations utiles à la décision, sans compétences
avancées en Data Science ?

### 1.3 Solution

Une application Web où l'utilisateur importe un fichier, mesure sa qualité, le corrige (avec
annulation possible), puis visualise des KPI, des graphiques et des recommandations, en six étapes :

1. **Datasets** — importer et gérer les fichiers ;
2. **Profiling** — détecter les problèmes et mesurer la qualité ;
3. **Cleaning** — nettoyer avec possibilité d'annulation ;
4. **Mapping** — associer les colonnes à des rôles métier ;
5. **Dashboard** — afficher les indicateurs et graphiques ;
6. **Insights** — générer des recommandations basées sur des règles métier.

### 1.4 Objectifs spécifiques

Importer CSV et Excel · préserver les fichiers originaux · identifier les problèmes de qualité ·
calculer un score sur 100 · proposer des corrections · permettre l'annulation · générer des KPI ·
produire des graphiques dynamiques · détecter les situations à surveiller · fournir des
recommandations avec preuves chiffrées · générer des rapports PDF et Excel.

## 2. Acteurs

| Acteur | Droits |
|---|---|
| **Administrateur** | Gère les utilisateurs et les rôles, active/désactive les règles, modifie les seuils, supervise tous les datasets. |
| **Analyste** | Importe, consulte le profiling, nettoie, annule, configure le mapping, construit le dashboard, consulte les insights, exporte. |
| **Décideur** | Lecture seule : dashboards, KPI, insights, exports. Ne modifie ni les données ni le nettoyage. |

**[v1.1]** Noms techniques des rôles : `Admin`, `Analyste`, `Decideur`. L'inscription donne le rôle Analyste.

## 3. Modules fonctionnels

### Module 1 — Authentification (ASP.NET Core Identity)

Inscription, connexion, déconnexion, gestion des rôles et des comptes, protection des pages selon
les autorisations. **Un utilisateur n'accède qu'à ses propres datasets**, sauf l'administrateur.

### Module 2 — Gestion des datasets

Import par glisser-déposer ou bouton · vérification du format et de la taille (**50 Mo max**) ·
enregistrement du fichier original · création du dataset en base · liste · suppression du dataset
et de ses fichiers dérivés · affichage du statut.

Informations affichées : nom, lignes, colonnes, score de qualité, date d'import, statut, actions.

Statuts **[v1.1]** : `Uploaded` (en file), `Profiling`, `NeedsCleaning`, `Cleaning` (rejeu en
cours), `Cleaned`, `Failed` (avec message).

**Règle fondamentale : le fichier original n'est jamais modifié.** Les traitements portent sur une copie.

### Module 3 — Profiling (Python, FastAPI, pandas, NumPy)

- **Types** : Date, Number, Category, Text ; correction manuelle possible.
- **Valeurs manquantes** : pourcentage par colonne.
- **Doublons** : lignes identiques.
- **Valeurs aberrantes** : méthode IQR — limites Q1 − 1,5 × IQR et Q3 + 1,5 × IQR.
- **Formats** : dates multiples, casse incohérente, nombres en texte, catégories mal orthographiées.
- **Score de qualité** sur [0, 100], formule de référence :
  `100 − 40 × manquants normalisés − 20 × doublons − 20 × outliers − 20 × formats`,
  pondérations configurables (ex. 62/100 avant, 91/100 après nettoyage).
- **Résultat** : score, manquants, doublons, outliers, problèmes de format, correctif suggéré par
  colonne, bouton **Start cleaning**.

### Module 4 — Cleaning

| Problème | Stratégies |
|---|---|
| Valeurs manquantes | moyenne, médiane, mode, constante, suppression de la ligne |
| Outliers | plafonnement aux limites IQR, suppression, conservation |
| Doublons | garder la première, garder la dernière occurrence |
| Formats | dates en AAAA-MM-JJ, normalisation de la casse, harmonisation |

- **Journal** : numéro d'ordre, colonne, action, paramètres, lignes affectées, date, statut actif/annulé.
- **Aperçu avant/après** sur un échantillon.
- **Undo** : le système relit le fichier brut et rejoue uniquement les étapes actives, dans l'ordre.
- **Apply all steps** : relit le brut, applique les étapes actives, génère le fichier nettoyé,
  recalcule le score, met à jour le statut.

### Module 5 — Mapping des colonnes

Rôles du CDC : Date, Amount, Quantity, Category, Ignore.
**[v1.1]** Rôles ajoutés (proposition D5) : **Region** (filtre région), **OrderId** (commandes
distinctes), **Return** (taux de retour), nécessaires aux KPI et filtres du module 6.

Fonctions : afficher les colonnes et des exemples, proposer un rôle, modification manuelle,
enregistrement, réutilisation pour un dataset de même structure.
**Date** et **Amount** sont obligatoires avant de construire le dashboard ; un rôle (hors Ignore)
n'est attribué qu'une fois.

### Module 6 — Dashboard (Razor, Bootstrap, Chart.js)

- **KPI** : revenu total, nombre de commandes, panier moyen, taux de retour, chacun avec sa
  variation vs la période précédente, calculés seulement si les colonnes nécessaires existent.
- **Graphiques** : revenu mensuel, revenu par catégorie, classement des catégories, comparaison des périodes.
- **Filtres** : période, catégorie, région.
- **Résumé des insights** importants et bouton **Export report**.

### Module 7 — Insights

Chaque insight : titre, priorité, preuve chiffrée, recommandation, statut Open/Done.

| # | Règle | Condition | Priorité | Recommandation |
|---|---|---|---|---|
| 1 | Hausse des retours | taux de retour en hausse ≥ 3 mois consécutifs | High | analyser les produits/catégories concernés |
| 2 | Pics de prix | transactions > borne haute IQR | High | vérifier les transactions |
| 3 | Concentration du revenu | une catégorie > 35 % du revenu | Medium | surveiller la dépendance |
| 4 | Baisse du panier moyen | variation annuelle négative | Medium | analyser les causes |
| 5 | Pic saisonnier | revenu mensuel > 1,5 × moyenne mensuelle | Info | identifier les facteurs |

L'utilisateur filtre par priorité, voit les compteurs High/Medium/Info, marque un insight comme traité.
L'administrateur modifie les seuils et désactive des règles.

### Module 8 — Rapports et exports

Rapport PDF (infos dataset, score initial et final, KPI, graphiques, insights, journal de
nettoyage) · export du dataset nettoyé en CSV et Excel · historique des rapports.

## 4. Architecture technique

### 4.1 Services

- **Application Web ASP.NET Core MVC** : interface, authentification, utilisateurs, datasets,
  persistance, autorisations, orchestration (tâches de fond), affichage.
- **Moteur Python FastAPI** : profiling, anomalies, score, nettoyage, rejeu, KPI, insights.
- **Base de données** : utilisateurs, datasets, profils, étapes, mappings, KPI, insights, rapports
  (choix du SGBD : voir §13).
- **Stockage de fichiers partagé** `storage/` : `raw/` (originaux, lecture seule), `cleaned/`,
  `reports/`, `temp/`.

### 4.2 Communication

REST/JSON entre ASP.NET et Python. L'API transmet des **références de fichiers sécurisées**, jamais
des chemins fournis par l'utilisateur. Les traitements longs passent par une tâche de fond dont le
statut est conservé en base. Le moteur n'est accessible que sur le réseau interne (clé d'API interne).

### 4.3 Endpoints Python

| Méthode | Endpoint | Fonction |
|---|---|---|
| GET | `/health` | Vérifier le service |
| POST | `/profile` | Analyser la qualité |
| POST | `/clean/preview` | Prévisualiser le nettoyage |
| POST | `/clean/apply` | Appliquer les corrections |
| POST | `/analyze` | Calculer les KPI |
| POST | `/insights` | Générer les recommandations |

Contrat détaillé : `docs/api-contract/openapi.yaml`.

### 4.4 Technologies

ASP.NET Core MVC, C#, Entity Framework Core, ASP.NET Core Identity · Razor, Bootstrap 5, JavaScript,
Chart.js · Python 3.11, FastAPI, pandas, NumPy, openpyxl · QuestPDF ou ReportLab · xUnit, pytest ·
Git/GitHub · Docker Compose.

### 4.5 Contrat front-end [v1.1]

Les routes, paramètres et formats JSON attendus par les vues sont décrits dans
`docs/front-end-contract.md` ; les décisions associées dans `docs/DECISIONS.md`.

## 5. Modèle de données

| Entité | Attributs |
|---|---|
| AppUser | Id, Email, PasswordHash, FullName, Role, CreatedAt |
| Dataset | Id, UserId, Name, RawFilePath, CleanedFilePath, RowCount, ColumnCount, QualityScore, Status, UploadedAt |
| ColumnProfile | Id, DatasetId, ColumnName, DetectedType, MissingPct, IssueType, SuggestedFix |
| ProfileSummary | Id, DatasetId, MissingPct, DuplicateRows, OutlierCount, FormatIssues, QualityScore |
| CleaningStep | Id, DatasetId, Order, ColumnName, Action, Parameters, AffectedRows, IsActive (+ CreatedAt) |
| ColumnMapping | Id, DatasetId, ColumnName, Role |
| KpiSnapshot | Id, DatasetId, Revenue, Orders, AvgBasket, ReturnRate, Period |
| Insight | Id, DatasetId, Title, Severity, Evidence, Recommendation, Status, CreatedAt (+ RuleKey) |
| Report | Id, DatasetId, FilePath, GeneratedAt (+ Format) |
| RuleSetting | Id, RuleKey, Threshold, IsEnabled |

Relations : AppUser 1–N Dataset ; Dataset 1–1 ProfileSummary ; Dataset 1–N ColumnProfile,
CleaningStep, ColumnMapping, KpiSnapshot, Insight, Report. Diagramme : `docs/uml/02-classes.puml`.

## 6. Répartition du travail [v1.1]

La répartition de référence est le document *Répartition détaillée des tâches* :

| Membre | Rôle | Dossiers | Charge |
|---|---|---|---|
| **Yasser** | Moteur de données et KPI (Python, FastAPI, pandas, pytest) | `engine/`, contrat d'API | 35 % |
| **Oualid** | Back-end, base de données, intégration (ASP.NET Core, EF Core, Docker) | Controllers, Models/Entities, Models/Dto, Data, Services, BackgroundJobs, Options, Extensions, `web/tests`, `docker-compose.yml` | 35 % |
| **Amine** | Front-end, tests fonctionnels, documentation (Razor, CSS, JS, Chart.js) | Views, `wwwroot`, ViewModels (avec Oualid), `docs/`, `README.md` | 30 % |

Tâches communes : contrat d'API (Yasser), modèle de données (Oualid), maquettes et validation des
écrans (Amine), tests d'intégration (Oualid), revue de code croisée (tous), rapport final et
soutenance (Amine, chacun présente sa partie).

## 7. Règles de collaboration

- Branche `main` protégée, une branche par fonctionnalité, pull request relue par un autre membre.
- Aucun changement du contrat d'API sans l'accord des trois membres ; décisions dans `docs/DECISIONS.md`.
- Une tâche est terminée quand elle est testée, relue et documentée.
- Point de 15 minutes deux fois par semaine, revue de sprint et rétrospective.
- Blocage de plus d'une journée signalé immédiatement.
- Secrets dans les `.env` locaux ; seul `.env.example` est partagé.
- On travaille avec des données simulées tant que la partie dont on dépend n'est pas prête.

## 8. Planning (8 sprints)

| Sprint | Yasser | Oualid | Amine |
|---|---|---|---|
| 1 | Service FastAPI, contrat d'API, exemples JSON | Socle du projet, début base de données | Maquettes, charte, layout |
| 2 | Lecture des fichiers, types de colonnes | Identity, rôles, entités, migrations | Login, Register, début des vues |
| 3 | Profiling | Upload et gestion des datasets | Écran My Datasets |
| 4 | Score qualité, tests du profiler | Client Python, tâches de fond | Écran Profiling |
| 5 | Stratégies de nettoyage, aperçu, rejeu | Contrôleurs Cleaning et Mapping | Écrans Cleaning et Mapping |
| 6 | KPI et agrégats | Contrôleur Dashboard et filtres | Dashboard et graphiques |
| 7 | Moteur d'insights | Contrôleur Insights, seuils Admin | Écrans Insights, Reports, Admin |
| 8 | Tests de performance, Docker | Rapports PDF, Docker Compose, tests | QA complète, manuel, soutenance |

## 9. Besoins non fonctionnels

- **Performance** : profiling de 50 000 lignes < 30 s ; dashboard < 3 s ; pagination des grands
  tableaux ; traitements longs asynchrones.
- **Sécurité** : authentification obligatoire, rôles, isolation des datasets, validation
  extension/MIME/taille, CSRF, mots de passe hachés, fichiers hors du dossier public, moteur Python
  sur réseau interne, secrets en variables d'environnement.
- **Fiabilité** : fichier original immuable, journal des opérations, nettoyage reproductible,
  annulation, journalisation des erreurs, gestion des pannes du service Python.
- **Ergonomie** : interface moderne, navigation claire, parcours guidé, messages d'erreur
  compréhensibles, responsive, contrastes suffisants et navigation clavier.

## 10. Stratégie de tests

- **pytest** (Yasser) : manquants, doublons, outliers, score, imputation, dédoublonnage, Undo et rejeu, KPI, règles.
- **xUnit** (Oualid) : authentification, autorisation, import, validation des fichiers, services, client Python, erreurs.
- **Tests fonctionnels** (Amine) : 76 scénarios dans `docs/tests/plan-de-test.md`, résultats dans
  `docs/tests/rapport-de-tests.md`, anomalies suivies en GitHub Issues.

Parcours d'intégration : connexion → import → profiling → rapport de qualité → nettoyage → Undo →
Apply → mapping → dashboard → insights → export.

### Critères d'acceptation

Un CSV ou Excel valide est importé · l'original reste intact · les anomalies sont détectées · le
score est calculé · les étapes sont annulables · le fichier nettoyé est correct · le mapping permet
de construire le dashboard sans modifier le code · les KPI sont corrects quand les colonnes existent ·
au moins quatre règles produisent des recommandations pertinentes · les rapports s'exportent · un
utilisateur ne peut pas accéder aux datasets d'un autre.

## 11. Livrables

Code ASP.NET Core MVC · code Python FastAPI · base de données et migrations · dépôt GitHub avec
historique · application fonctionnelle · jeux de données de démonstration · documentation technique ·
documentation des API · cahier de tests et résultats · dossier UML (`docs/uml/`) · manuel utilisateur
(`docs/manuel/`) · rapport final · présentation de soutenance.

## 12. Risques et priorités

| Risque | Réponse |
|---|---|
| Retard d'intégration C# / Python | Contrat d'API dès le sprint 1 |
| Fichiers volumineux | pandas, traitement par blocs si nécessaire |
| Détection de types incorrecte | Correction manuelle |
| Erreurs de nettoyage | Rejeu depuis le fichier brut |
| Retard du front-end | Données simulées au début |
| Dérive du périmètre | Priorités ci-dessous |

- **Priorité 1** : authentification, import, profiling, score, nettoyage, Undo, mapping, dashboard, règles d'insights.
- **Priorité 2** : export PDF, export CSV/XLSX, historique des rapports, traitements en arrière-plan.
- **Priorité 3** : ML, clustering, prévisions, détection d'anomalies par apprentissage, alertes, multi-tenant.

## 13. Points ouverts [v1.1]

| Point | Détail | Responsable |
|---|---|---|
| SGBD | SQL Server retenu (D10), PostgreSQL restant possible en changeant le provider EF Core. Valider en équipe. | Oualid |
| Framework cible | net10.0 retenu (D11). | Oualid |
| Rôles de mapping | Validation de Region / OrderId / Return côté moteur (`/analyze`). | Yasser |
| Clés de stratégies | Alignement des clés de nettoyage entre l'écran et le registre du moteur. | Yasser |
| Contrat du moteur | Brouillon `openapi.yaml` à valider et implémenter côté Python (D12). | Yasser |

## 14. Évolutions futures

Connexion directe à MySQL / SQL Server / PostgreSQL · prévision des ventes · détection d'anomalies
avec scikit-learn · analyse RH · alertes e-mail · planification des rapports · collaboration ·
multi-tenant · recommandations assistées par IA générative.
