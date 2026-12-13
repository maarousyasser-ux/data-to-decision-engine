# Plan de test fonctionnel — DataToDecision

Responsable : Amine (A9) · Version 1.0 · Décembre 2026

## 1. Objectif et périmètre

Vérifier, du point de vue de l'utilisateur, que le parcours complet fonctionne
(connexion → import → profiling → nettoyage → mapping → dashboard → insights → rapport),
que les rôles sont respectés, que les erreurs sont compréhensibles et que l'interface reste
utilisable sur petit écran et sur les navigateurs cibles.

Hors périmètre : tests unitaires pytest (Yasser) et xUnit (Oualid), qui sont référencés mais pas
rejoués ici.

## 2. Environnement

| Élément | Valeur |
|---|---|
| Déploiement | `docker compose up` (web + engine + base + volume `storage/`) |
| Comptes de test | `admin@d2d.local` (Admin), `analyste@d2d.local` (Analyste), `decideur@d2d.local` (Décideur), `analyste2@d2d.local` (Analyste, pour l'isolation) — créés par `DbSeeder` |
| Navigateurs | Chrome (dernière), Edge (dernière), Firefox (dernière), Safari iOS / Chrome Android |
| Résolutions | 1920×1080, 1366×768, 768×1024 (tablette), 390×844 (mobile) |

## 3. Jeux de données

| Fichier | Contenu | Usage |
|---|---|---|
| `ventes_ok.csv` | 1 000 lignes propres (Date, Product_Category, Region, Quantity, Unit_Price, Order_Id, Returned) | Parcours nominal |
| `ventes_48k.csv` | 48 000 lignes générées par `engine/tests/generate_test_data.py` : doublons, dates mixtes, valeurs manquantes, outliers | Performance, nettoyage |
| `ventes_50mo.csv` | ≈ 49 Mo | Limite de taille acceptée |
| `trop_gros.csv` | ≈ 60 Mo | Rejet > 50 Mo |
| `ventes.xlsx` | Même contenu que `ventes_ok.csv` au format Excel | Support XLSX |
| `vide.csv` | 0 octet | Fichier vide |
| `sans_entete.csv` | Données sans ligne d'en-tête | Erreur de lecture |
| `image.png` renommé `image.csv` | Faux CSV (type MIME incorrect) | Validation MIME |
| `rapport.pdf` | Extension non autorisée | Validation extension |
| `point_virgule.csv` | Séparateur `;`, encodage Windows-1252, décimales à virgule | Détection séparateur / encodage |
| `sans_date.csv` | Aucune colonne de date | Mapping incomplet |

## 4. Scénarios

Légende priorité : **P1** obligatoire (CDC §12), **P2** important.

### 4.1 Authentification et rôles

| ID | Prio | Scénario | Étapes | Résultat attendu |
|---|---|---|---|---|
| AUTH-01 | P1 | Inscription valide | Register, remplir les 4 champs, valider | Compte créé avec le rôle Analyste, redirection vers My Datasets |
| AUTH-02 | P1 | Validation client | Register avec email invalide, mot de passe de 5 caractères, confirmation différente | Messages sous chaque champ **avant** envoi, aucun appel serveur |
| AUTH-03 | P1 | Email déjà utilisé | Register avec un email existant | Message lisible en haut du formulaire |
| AUTH-04 | P1 | Connexion | Login avec bons identifiants | Redirection vers My Datasets, nom affiché en haut à droite |
| AUTH-05 | P1 | Mauvais mot de passe | Login avec mauvais mot de passe | « Invalid email or password », pas d'indication sur l'existence du compte |
| AUTH-06 | P1 | Page protégée | Ouvrir `/Datasets` déconnecté | Redirection vers Login avec `returnUrl`, retour sur la page après connexion |
| AUTH-07 | P1 | Déconnexion | Sign out | Retour à Login ; le bouton Précédent ne réaffiche pas de données |
| AUTH-08 | P1 | Rôle Décideur | Se connecter en Décideur | Pas de zone d'upload, pas de Delete, pas de Cleaning/Mapping dans la sidebar ; `/Cleaning/Workspace/{id}` en direct → 403 |
| AUTH-09 | P1 | Isolation | Analyste 2 ouvre `/Profiling/Report/{id}` d'un dataset de l'Analyste 1 | 403 ou 404, aucune donnée affichée |
| AUTH-10 | P2 | Admin | Admin : changer le rôle d'un utilisateur, désactiver un compte | Rôle modifié ; le compte désactivé ne peut plus se connecter |
| AUTH-11 | P2 | Afficher le mot de passe | Bouton Show | Le mot de passe devient lisible, le bouton passe à Hide |

### 4.2 Import (My Datasets)

| ID | Prio | Scénario | Étapes | Résultat attendu |
|---|---|---|---|---|
| UP-01 | P1 | Glisser-déposer CSV | Déposer `ventes_ok.csv` sur la zone | Zone surlignée au survol, barre de progression, redirection vers Profiling |
| UP-02 | P1 | Bouton Choose file XLSX | Choisir `ventes.xlsx` | Import OK, même résultat qu'en CSV |
| UP-03 | P1 | Extension refusée | Choisir `rapport.pdf` | Message « not supported… Choose a .csv or .xlsx file » **sans envoi** |
| UP-04 | P1 | Taille > 50 Mo | Choisir `trop_gros.csv` | Message avec la taille du fichier et la limite, sans envoi |
| UP-05 | P1 | Faux CSV | Choisir `image.csv` | Refus serveur (MIME), message lisible sous la zone |
| UP-06 | P1 | Fichier vide | Choisir `vide.csv` | « The file is empty. » |
| UP-07 | P1 | Fichier original intact | Après nettoyage complet, comparer le hash SHA-256 du fichier `storage/raw/<guid>` avec l'original | Hash identique |
| UP-08 | P1 | Liste | Après plusieurs imports | Colonnes nom, lignes, colonnes, score (barre colorée), statut, date, actions |
| UP-09 | P1 | Statut en direct | Importer `ventes_48k.csv` et rester sur la liste | Badge « Profiling… » animé, puis passage à « Needs cleaning » sans action de l'utilisateur |
| UP-10 | P1 | Suppression | Delete sur un dataset | Confirmation ; dataset, fichiers nettoyés et rapports supprimés |
| UP-11 | P2 | Deux fichiers déposés | Déposer 2 fichiers à la fois | « Drop one file at a time. » |
| UP-12 | P2 | Coupure réseau | Couper le réseau pendant l'envoi | Message « Network error… », pas de dataset fantôme |
| UP-13 | P2 | Session expirée | Laisser expirer la session puis importer | Message invitant à se reconnecter |

### 4.3 Profiling

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| PR-01 | P1 | Rapport de `ventes_48k.csv` | 5 cartes (score, manquants, doublons, outliers, formats) + tableau colonne / type / manquants / problème / correctif |
| PR-02 | P1 | Performance | Profiling de 50 000 lignes < 30 s (chronométrer de l'upload au rapport) |
| PR-03 | P1 | Types détectés | Date, Number, Category, Text cohérents avec le fichier |
| PR-04 | P1 | Correction manuelle d'un type | Changer « Quantity » en Text dans la liste → profil recalculé, nouveau type affiché |
| PR-05 | P1 | Échec de lecture | `sans_entete.csv` → statut Failed, message compréhensible, bouton retour |
| PR-06 | P2 | Séparateur / encodage | `point_virgule.csv` → colonnes et accents corrects |
| PR-07 | P1 | Start cleaning | Le bouton ouvre l'écran Cleaning du même dataset |

### 4.4 Cleaning

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| CL-01 | P1 | Filtre des correctifs | Colonne Date sélectionnée → les correctifs « median/mean/IQR » sont grisés |
| CL-02 | P1 | Correctif suggéré | La liste se pré-remplit avec le correctif proposé par le profiling |
| CL-03 | P1 | Aperçu avant/après | Preview → deux tableaux, cellules modifiées en vert, lignes supprimées barrées en rouge, nombre de lignes affectées |
| CL-04 | P1 | Constante | `fill_constant` sans valeur → « Enter the replacement value » ; avec valeur → étape ajoutée |
| CL-05 | P1 | Journal | Chaque étape a un numéro, la colonne, l'action, les paramètres, les lignes affectées, la date |
| CL-06 | P1 | Undo | Undo sur l'étape 2 → étape barrée « undone », compteur actif décrémenté |
| CL-07 | P1 | Apply all steps | Confirmation → « Applying… » → fichier nettoyé, score recalculé (ex. 62 → 91), statut Cleaned |
| CL-08 | P1 | Reproductibilité | Appliquer deux fois les mêmes étapes → fichiers nettoyés identiques (hash) |
| CL-09 | P1 | Doublons | `dedupe_keep_first` → la liste Colonne est désactivée, nombre de doublons du profil = lignes affectées |
| CL-10 | P2 | Aucun step actif | Le bouton Apply all steps est désactivé |
| CL-11 | P2 | Moteur Python arrêté | Arrêter le conteneur `engine` puis Preview | Message « Preview failed: … » lisible, aucune page d'erreur brute |

### 4.5 Mapping

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| MA-01 | P1 | Suggestions | Rôles pré-remplis (Order_Date → Date, Unit_Price → Amount…), exemples de valeurs visibles |
| MA-02 | P1 | Rôles obligatoires | Mettre Date sur Ignore → message « Assign the Date role… », Build dashboard désactivé |
| MA-03 | P1 | Rôle en double | Deux colonnes en Amount → message, bouton désactivé |
| MA-04 | P1 | Encart « What the dashboard will compute » | Retirer la colonne Return → « Return rate — Needs a Return column » |
| MA-05 | P1 | Build dashboard | Ouvre le dashboard |
| MA-06 | P2 | Réutilisation | Importer un 2ᵉ fichier de même structure → bandeau « its mapping has been reused » |
| MA-07 | P1 | Fichier sans date | `sans_date.csv` → impossible de construire le dashboard, message clair |
| MA-08 | P1 | Validation serveur | Désactiver JS, envoyer sans Date → la page revient avec le message d'erreur |

### 4.6 Dashboard

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| DB-01 | P1 | KPI | 4 cartes avec variation (vert = favorable, rouge = défavorable ; une hausse du taux de retour est rouge) |
| DB-02 | P1 | KPI non calculable | Sans colonne Return → carte « N/A » + raison |
| DB-03 | P1 | Courbe mensuelle | Courbe du revenu + période précédente en pointillés, infobulle au survol |
| DB-04 | P1 | Barres par catégorie | Triées par revenu décroissant ; classement avec « best » / « lowest » |
| DB-05 | P1 | Filtres | Période, catégorie, région → KPI et graphiques mis à jour ; Reset efface les filtres |
| DB-06 | P1 | Valeurs exactes | Comparer revenu total et nombre de commandes avec un calcul Excel sur `ventes_ok.csv` |
| DB-07 | P1 | Performance | Chargement < 3 s (onglet Réseau) |
| DB-08 | P2 | Vue tableau | « Show as table » affiche les valeurs de la courbe |
| DB-09 | P2 | Hors ligne CDN | Bloquer jsdelivr → message « Charts could not be loaded », KPI toujours visibles |

### 4.7 Insights

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| IN-01 | P1 | Compteurs | High / Medium / Info / Done cohérents avec la liste |
| IN-02 | P1 | Filtres | All / High / Medium / Info / Done filtrent sans rechargement ; l'URL garde le filtre |
| IN-03 | P1 | Contenu | Chaque insight : titre, priorité, preuve chiffrée, action recommandée |
| IN-04 | P1 | Mark as done | L'insight passe en Done, compteurs mis à jour sans rechargement, persistant après F5 |
| IN-05 | P1 | Règles (≥ 4 sur 5) | Avec `ventes_48k.csv` : au moins 4 règles se déclenchent avec des chiffres vérifiables |
| IN-06 | P2 | Seuils Admin | Admin passe la concentration de 35 % à 50 % → l'insight disparaît à la génération suivante |
| IN-07 | P2 | Règle désactivée | Admin désactive « Seasonal peak » → plus d'insight Info correspondant |

### 4.8 Rapports et exports

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| RE-01 | P2 | Export report (dashboard) | PDF contenant infos dataset, score initial/final, KPI, graphiques, insights, journal de nettoyage |
| RE-02 | P2 | Export CSV / Excel | Fichier nettoyé téléchargé, s'ouvre dans Excel avec les bons types |
| RE-03 | P2 | Historique | Chaque génération apparaît dans History (format, date, auteur, taille) |
| RE-04 | P1 | Accès | Télécharger le rapport d'un autre utilisateur via l'URL → 403/404 |

### 4.9 Ergonomie, compatibilité, accessibilité

| ID | Prio | Scénario | Résultat attendu |
|---|---|---|---|
| UX-01 | P1 | Mobile 390 px | Sidebar repliée derrière le bouton ☰, aucun défilement horizontal de la page, tableaux défilables |
| UX-02 | P1 | Clavier | Tout le parcours réalisable au clavier ; « Skip to content » au premier Tab ; focus visible |
| UX-03 | P1 | Messages d'erreur | Aucune trace technique (stack trace, SQL) visible par l'utilisateur |
| UX-04 | P2 | Contraste | Lighthouse Accessibilité ≥ 90 sur chaque écran |
| UX-05 | P2 | Navigateurs | Parcours nominal OK sur Chrome, Edge, Firefox, Safari iOS |
| UX-06 | P2 | Double clic | Double-clic sur Apply all steps / Generate → une seule exécution (bouton désactivé) |

## 5. Suivi des anomalies

Chaque anomalie devient une **GitHub Issue** avec le modèle suivant et le label de sévérité :

```
Titre : [Écran] Résumé court
Scénario : CL-06
Environnement : Chrome 131 / Windows 11 / docker compose (commit abc123)
Étapes : 1. … 2. … 3. …
Attendu : …
Obtenu : … (capture jointe)
Sévérité : bloquante | majeure | mineure
Assigné à : Yasser (moteur) | Oualid (back-end) | Amine (front-end)
```

Une anomalie est fermée seulement après re-test du scénario par Amine.

## 6. Critères de sortie

- 100 % des scénarios **P1** exécutés, aucun en échec bloquant ou majeur.
- ≥ 90 % des scénarios **P2** réussis.
- Toutes les anomalies bloquantes et majeures fermées après re-test.
- Rapport de tests (`rapport-de-tests.md`) rempli et relu.
