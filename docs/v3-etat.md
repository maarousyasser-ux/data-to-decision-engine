# Cahier des charges V3 — état des exigences Dev 1 (Oualid) et Dev 3 (Amine)

## Réalisé
| Exigences | Contenu |
|---|---|
| RF-01, 04A à 13A | Inscription, vérification d'email, mot de passe oublié, profil, verrouillage et limitation, administration des comptes, audit |
| RF-02, 03 | Rôles, propriété, partage explicite vers un Décideur |
| RF-04 à 11A | Import, liste, détails, renommage, relance, suppression |
| RF-16 à 18A | Profiling avec statistiques et correction du type |
| RF-23 à 28A, 34A, 35A | Mapping (UnitPrice, ReturnStatus), KPI indisponibles, comparaison, formules |
| RF-40 à 47 | PDF avec graphiques (ou tableaux), exports protégés, historique et versions |
| RF-48, 49, 51 à 53 | Encodage, séparateur, feuille, ligne d'en-tête, aperçu |
| RF-54 à 57, 62, 63 | Versions, résultats obsolètes, recalcul, règles « Non évaluée », dataset d'exemple |
| RF-64, 65 | Un seul traitement actif, identifiant de corrélation |

## Pas réalisé
| Exigence | Raison |
|---|---|
| RF-14A, RF-15A (invitations, 2FA) | Extensions |
| RF-58 à 61 (fusion de catégories, définition du doublon) | Dépendent du moteur Python (Dev 2) |
| RF-50 (virgule décimale, symboles monétaires, dates ambiguës) | Dev 2 |
| Endpoints `/inspect`, `/analyze`, `/insights` | Dev 2 ; des remplaçants en C# sont utilisés |

## À vérifier
- Exécution sur un vrai PostgreSQL (les tests utilisent une base en mémoire).
- `docker compose up` et le pipeline GitHub Actions.
- Rendu visuel et JavaScript des écrans dans un navigateur.
- Performance sur 50 000 lignes.
