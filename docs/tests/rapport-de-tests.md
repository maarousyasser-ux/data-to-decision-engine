# Rapport de tests fonctionnels — DataToDecision

Responsable : Amine · À remplir pendant le sprint 8 (QA complète).
Scénarios détaillés : [plan-de-test.md](plan-de-test.md).

## 1. Campagne

| Élément | Valeur |
|---|---|
| Date(s) d'exécution | |
| Commit testé | |
| Environnement | docker compose · navigateurs : |
| Testeur(s) | |

## 2. Synthèse

| Module | Scénarios | Réussis | Échecs | Non exécutés |
|---|---|---|---|---|
| Authentification et rôles (AUTH) | 11 | | | |
| Import (UP) | 13 | | | |
| Profiling (PR) | 7 | | | |
| Cleaning (CL) | 11 | | | |
| Mapping (MA) | 8 | | | |
| Dashboard (DB) | 9 | | | |
| Insights (IN) | 7 | | | |
| Rapports (RE) | 4 | | | |
| Ergonomie / compatibilité (UX) | 6 | | | |
| **Total** | **76** | | | |

## 3. Mesures de performance

| Mesure | Cible (CDC §9) | Mesuré | OK ? |
|---|---|---|---|
| Profiling de 50 000 lignes | < 30 s | | |
| Chargement du dashboard | < 3 s | | |
| Upload d'un fichier de 49 Mo | — | | |

## 4. Compatibilité navigateurs

| Navigateur / appareil | Parcours nominal | Remarques |
|---|---|---|
| Chrome (Windows) | | |
| Edge (Windows) | | |
| Firefox (Windows) | | |
| Safari (iOS) | | |
| Chrome (Android) | | |

## 5. Résultats détaillés

| ID | Résultat (OK / KO / NE) | Issue GitHub | Commentaire |
|---|---|---|---|
| AUTH-01 | | | |
| … | | | |

## 6. Anomalies

| Issue | Titre | Sévérité | Assignée à | Statut | Re-testée le |
|---|---|---|---|---|---|
| | | | | | |

## 7. Vérifications déjà faites côté front-end (sprint 1–7)

Rendu de chaque écran avec des données fictives (contrôleurs de démonstration, hors dépôt) :

| Vérification | Résultat |
|---|---|
| Compilation des vues Razor et des ViewModels (`dotnet build`, .NET 10) | OK — 0 erreur, 0 avertissement |
| Rendu HTTP 200 sans exception des 16 pages (Home, Login, Register, Datasets, Profiling ×3 états, Cleaning, Mapping, Dashboard avec filtre, Insights ×2, Reports, Admin Users/Rules, Error) | OK |
| `POST /Cleaning/Preview` avec en-tête `RequestVerificationToken` → 200 JSON ; sans jeton → 400 | OK |
| Captures desktop (1400 px) et petit écran (512 px) : sidebar repliable, KPI en grille, graphiques redimensionnés | OK |

## 8. Conclusion

Critères de sortie atteints : ☐ oui ☐ non — justification :
