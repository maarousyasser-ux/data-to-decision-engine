# Soutenance — plan du support et scénario de démonstration

## Diapositives (10 à 12 minutes)
1. Problème : des fichiers bruts aux décisions.
2. Solution : les six étapes.
3. Architecture : ASP.NET Core, FastAPI, PostgreSQL, stockage.
4. Répartition du travail (Dev 1, 2, 3).
5. Qualité des données : score, nettoyage rejouable, Undo.
6. Du mapping aux KPI ; KPI indisponible plutôt qu'inventé.
7. Insights fondés sur des preuves ; règles « Non évaluée ».
8. Sécurité : rôles, propriété, partage, audit.
9. Démonstration.
10. Limites et évolutions.

## Démonstration
| # | Action | À montrer |
|---|---|---|
| 1 | Connexion `analyste@d2d.local` | Message générique si le mot de passe est faux |
| 2 | Importer un CSV à point-virgule | Détection et aperçu |
| 3 | Profiling | Score, statistiques, correction d'un type |
| 4 | Cleaning : ajouter des étapes, aperçu, Apply all | Score avant/après, journal |
| 5 | Mapping | Calculs prévus |
| 6 | Dashboard, filtre, comparaison | Formules en info-bulle |
| 7 | Undo une étape | Bandeau obsolète, Recalculate |
| 8 | Export PDF depuis le dashboard | Graphiques et journal dans le rapport |
| 9 | Partager avec `decideur@d2d.local` | Lecture seule |
| 10 | Connexion admin | Jobs et journal d'audit |

Préparer à l'avance : base démarrée, un fichier de démonstration, une copie PDF d'un rapport en secours.
