# Manuel utilisateur — DataToDecision

DataToDecision transforme un fichier CSV ou Excel brut en indicateurs fiables et en recommandations,
en six étapes guidées : **Datasets → Profiling → Cleaning → Mapping → Dashboard → Insights**.

> Les captures ont été réalisées avec des données de démonstration. Les chiffres affichés
> dépendent de votre fichier.

## Sommaire

1. [Rôles et accès](#1-rôles-et-accès)
2. [Se connecter](#2-se-connecter)
3. [Importer un fichier (My Datasets)](#3-importer-un-fichier-my-datasets)
4. [Lire le rapport de qualité (Profiling)](#4-lire-le-rapport-de-qualité-profiling)
5. [Nettoyer les données (Cleaning)](#5-nettoyer-les-données-cleaning)
6. [Associer les colonnes (Mapping)](#6-associer-les-colonnes-mapping)
7. [Lire le dashboard](#7-lire-le-dashboard)
8. [Traiter les insights](#8-traiter-les-insights)
9. [Exporter un rapport](#9-exporter-un-rapport)
10. [Administration](#10-administration)
11. [Questions fréquentes et messages d'erreur](#11-questions-fréquentes-et-messages-derreur)

---

## 1. Rôles et accès

| Rôle | Ce qu'il peut faire |
|---|---|
| **Analyste** | Importer, profiler, nettoyer, faire le mapping, consulter dashboards et insights, exporter. Rôle attribué à l'inscription. |
| **Décideur** | Lecture seule : datasets, profils, dashboards, KPI, insights, exports. Pas d'import, de nettoyage ni de mapping (ces menus sont masqués). |
| **Admin** | Tout ce que fait l'analyste, sur tous les datasets, plus la gestion des utilisateurs et des règles. |

Chaque utilisateur ne voit que **ses propres** datasets ; seul l'administrateur voit ceux de tout le monde.

## 2. Se connecter

![Page de connexion](captures/01-login.png)

1. Ouvrez l'application et cliquez sur **Create one** si vous n'avez pas de compte.
2. Renseignez nom complet, email et mot de passe (8 caractères minimum), puis **Create account**.
   Les erreurs (email invalide, mots de passe différents…) s'affichent sous le champ concerné.
3. Ensuite, connectez-vous avec **Sign in**. Le bouton **Show** affiche le mot de passe saisi.
4. Pour quitter, utilisez **Sign out** en bas de la barre latérale.

La barre latérale suit les étapes du parcours. Les étapes 2 à 5 deviennent cliquables dès qu'un
dataset est ouvert ; son nom apparaît sous **Current dataset**. Sur téléphone, la barre latérale
s'ouvre avec le bouton ☰ en haut à gauche.

## 3. Importer un fichier (My Datasets)

![Écran My Datasets](captures/02-datasets.png)

1. Glissez votre fichier dans la zone en pointillés, ou cliquez sur **Choose file**.
2. Formats acceptés : **.csv** et **.xlsx**, **50 Mo maximum**, avec une ligne d'en-tête.
3. Une barre de progression suit l'envoi, puis l'analyse démarre automatiquement.

Le tableau liste vos datasets : nom, nombre de lignes et de colonnes, **score de qualité** (barre
rouge < 60, orange < 80, verte ≥ 80), statut, date d'import et actions.

| Statut | Signification | Action proposée |
|---|---|---|
| Queued / Profiling… | Analyse en cours (la page se met à jour seule) | View progress |
| Needs cleaning | Analyse terminée, des problèmes ont été trouvés | View profile |
| Cleaning… | Les étapes de nettoyage sont en cours d'application | View progress |
| Cleaned | Fichier nettoyé disponible | Dashboard |
| Failed | Le fichier n'a pas pu être lu ; la raison est affichée | Details |

**Delete** supprime le dataset et tous ses fichiers dérivés (fichier nettoyé, rapports), après confirmation.

> Votre fichier d'origine n'est **jamais modifié** : tous les traitements sont faits sur une copie.

## 4. Lire le rapport de qualité (Profiling)

![Rapport de qualité](captures/03-profiling.png)

Les cinq cartes résument la qualité du fichier :

- **Quality score /100** : note globale. Elle baisse avec les valeurs manquantes, les doublons,
  les valeurs aberrantes et les problèmes de format.
- **Missing values** : nombre de cellules vides et pourcentage du total.
- **Duplicate rows** : lignes strictement identiques.
- **Outliers** : valeurs numériques hors des limites Q1 − 1,5·IQR et Q3 + 1,5·IQR.
- **Format issues** : dates sous plusieurs formats, casse incohérente, nombres stockés en texte.

Le tableau **Columns** donne, pour chaque colonne, le type détecté, le pourcentage de valeurs
manquantes, le problème principal et le **correctif suggéré**.

**Type mal détecté ?** Choisissez le bon type (Date, Number, Category, Text) dans la liste de la
colonne : le profil est recalculé.

Cliquez sur **Start cleaning →** pour passer au nettoyage.

## 5. Nettoyer les données (Cleaning)

![Espace de nettoyage](captures/04-cleaning.png)

1. **Column** : choisissez la colonne à corriger. Le correctif suggéré par le profiling est présélectionné.
2. **Choose a fix** : seuls les correctifs adaptés au type de la colonne sont proposés.

   | Problème | Correctifs |
   |---|---|
   | Valeurs manquantes | médiane, moyenne, mode, constante (saisir la valeur), suppression des lignes |
   | Valeurs aberrantes | plafonnement aux limites IQR, suppression des lignes |
   | Doublons | garder la première ou la dernière occurrence (s'applique à toute la ligne : pas de colonne) |
   | Formats | dates au format AAAA-MM-JJ, casse harmonisée, espaces supprimés |

3. **Preview** affiche un échantillon **avant / après** : cellules modifiées en vert, lignes supprimées
   barrées en rouge, et le nombre de lignes concernées dans tout le fichier.
4. **Add step** ajoute la correction au **Cleaning log** (journal numéroté).
5. **Undo** annule une étape : elle reste visible, barrée, avec la mention *undone*.
6. **Apply all steps** relit le fichier d'origine, rejoue les étapes actives dans l'ordre, produit
   le fichier nettoyé et recalcule le score. L'indicateur en haut à droite montre le gain
   (par exemple **62 → 91**).

Quand le bandeau **Cleaned file ready** apparaît, cliquez sur **Continue to column mapping →**.
Vous pouvez revenir plus tard ajouter ou annuler des étapes et appliquer à nouveau.

## 6. Associer les colonnes (Mapping)

![Mapping des colonnes](captures/05-mapping.png)

Indiquez le rôle métier de chaque colonne. Des exemples de valeurs aident à reconnaître les colonnes.

| Rôle | Exemple | Sert à |
|---|---|---|
| **Date** \* | Order_Date | évolution mensuelle, comparaison des périodes, filtre période |
| **Amount** \* | Unit_Price | revenu, panier moyen |
| Quantity | Quantity | revenu = quantité × montant |
| Category | Product_Category | revenu par catégorie, classement, filtre catégorie |
| Region | Region | filtre région |
| OrderId | Order_Id | nombre de commandes distinctes |
| Return | Returned | taux de retour |
| Ignore | — | colonne non utilisée |

\* obligatoire. Un rôle (hors Ignore) ne peut être attribué qu'à une seule colonne.

L'encart **What the dashboard will compute** se met à jour à chaque changement : ✓ pour les
indicateurs calculables, sinon la colonne manquante. **Build dashboard →** reste désactivé tant que
Date et Amount ne sont pas attribués.

Le mapping est mémorisé : un nouveau fichier avec les mêmes colonnes le reprend automatiquement
(un bandeau bleu vous le signale).

## 7. Lire le dashboard

![Dashboard de décision](captures/06-dashboard.png)

- **Filtres** (en haut) : période (From / To), catégorie, région → **Apply** ; **Reset** les efface.
- **4 KPI** : revenu total, nombre de commandes, panier moyen, taux de retour, chacun avec sa
  variation par rapport à la période précédente. Vert = évolution favorable, rouge = défavorable
  (une hausse du taux de retour est donc rouge). **N/A** signifie que la colonne nécessaire n'a
  pas été associée au mapping.
- **Monthly revenue** : courbe du revenu mensuel ; la période précédente est en pointillés gris.
  Survolez un mois pour voir les valeurs exactes, ou ouvrez **Show as table**.
- **Revenue by category** et **Category ranking** : catégories classées de la meilleure (*best*)
  à la plus faible (*lowest*), avec leur part du revenu.
- **Key insights** : les trois recommandations les plus importantes. **See all** ouvre l'écran Insights.
- **Export report** génère le rapport PDF du dataset.

Sur téléphone, les cartes et graphiques s'empilent :

![Dashboard sur mobile](captures/10-mobile-dashboard.png)

## 8. Traiter les insights

![Insights](captures/07-insights.png)

Chaque insight contient une **priorité** (High, Medium, Info), un titre, la **preuve chiffrée** qui
l'a déclenché et une **action recommandée**.

| Règle | Priorité | Déclenchée quand… |
|---|---|---|
| Hausse des retours | High | le taux de retour augmente au moins 3 mois de suite |
| Pics de prix | High | des transactions dépassent la borne haute IQR |
| Concentration du revenu | Medium | une catégorie dépasse 35 % du revenu |
| Baisse du panier moyen | Medium | le panier moyen baisse sur un an |
| Pic saisonnier | Info | un mois dépasse 1,5 × la moyenne mensuelle |

- Les compteurs en haut donnent le nombre d'insights ouverts par priorité et le nombre traités.
- Les boutons **All / High / Medium / Info / Done** filtrent la liste instantanément.
- **✓ Mark as done** marque l'insight comme traité (il passe dans *Done*).

## 9. Exporter un rapport

![Rapports](captures/08-reports.png)

1. Choisissez un dataset nettoyé et un format :
   - **PDF report** : informations du dataset, score avant/après nettoyage, KPI, graphiques,
     insights et journal de nettoyage ;
   - **CSV** ou **Excel** : le fichier nettoyé.
2. Cliquez sur **Generate**. Le fichier apparaît dans **History**, d'où vous pouvez le télécharger à nouveau.

## 10. Administration

Réservé au rôle Admin (section **Administration** de la barre latérale).

- **Users** : changer le rôle d'un utilisateur dans la liste (enregistré immédiatement),
  désactiver ou réactiver un compte. Vous ne pouvez pas modifier votre propre compte.
- **Rules & thresholds** : activer/désactiver chaque règle d'insight et modifier son seuil.
  Les changements s'appliquent à la prochaine génération des insights.

![Règles et seuils](captures/09-admin-regles.png)

## 11. Questions fréquentes et messages d'erreur

| Message / situation | Cause | Que faire |
|---|---|---|
| « … is not supported. Choose a .csv or .xlsx file. » | Mauvaise extension | Exportez le fichier en CSV ou XLSX |
| « The file is X MB. The maximum size is 50 MB. » | Fichier trop gros | Découpez le fichier ou retirez les colonnes inutiles |
| « The file is empty. » | Fichier de 0 octet | Vérifiez l'export d'origine |
| Statut **Failed** « No header row found » | Pas de ligne d'en-tête | Ajoutez une première ligne avec les noms de colonnes |
| « Assign the Date role to one column. » | Mapping incomplet | Associez une colonne au rôle Date (et Amount) |
| Une carte KPI affiche **N/A** | Colonne non associée | Revenez au Mapping et associez la colonne indiquée |
| « Charts could not be loaded » | Pas d'accès à Internet (bibliothèque de graphiques) | Les KPI restent visibles ; utilisez **Show as table** |
| « Your session has expired… » | Session expirée | Reconnectez-vous ; votre travail enregistré est conservé |
| « Preview failed: … » | Le service d'analyse ne répond pas | Réessayez dans un instant ; prévenez l'administrateur si cela persiste |

**Puis-je retrouver mon fichier d'origine après nettoyage ?** Oui : il n'est jamais modifié.
Annuler toutes les étapes et appliquer à nouveau redonne un fichier identique à l'original.

**Le score n'atteint pas 100, est-ce grave ?** Non. Un score ≥ 80 indique des données exploitables ;
certaines valeurs aberrantes peuvent être réelles (ventes exceptionnelles) et méritent d'être conservées.

## Nouveautés V3

**Compte.** À l'inscription, saisir prénom, nom, e-mail et un mot de passe d'au moins 12 caractères, puis ouvrir le
lien de vérification reçu. « Forgot password? » envoie un lien de réinitialisation valable 2 heures.
La page *Profile & security* permet de modifier le nom, l'adresse et le mot de passe.

**Import.** Après le dépôt d'un fichier, l'écran *Check the import* montre les 20 premières lignes. Corriger
l'encodage, le séparateur, la feuille Excel ou la ligne d'en-tête, puis cliquer sur *Validate import*.
*Load a sample dataset* crée un jeu de ventes fictif.

**Partage.** Dans la page d'un dataset (clic sur son nom), choisir un Décideur, avec ou sans droit d'export.

**Résultats obsolètes.** Après un Undo ou un changement de nettoyage, un bandeau apparaît : cliquer sur
*Recalculate*. Les anciens rapports restent téléchargeables avec la mention *old version*.

**Rapport.** Exporter depuis le Dashboard pour inclure les graphiques ; depuis la page Reports, le PDF contient des tableaux.

**Administrateur.** *Users* (recherche et filtres), *Rules & thresholds*, *Processing jobs*, *Audit log*.
