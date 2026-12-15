# Installation et exploitation

## Prérequis
- SDK .NET 8 (ou un SDK plus récent avec le runtime ASP.NET Core 8).
- PostgreSQL 16 (installé, ou `docker compose up -d db`).
- Python 3.11 pour le moteur (facultatif en développement).

## Configuration
| Variable | Rôle |
|---|---|
| `ConnectionStrings__Default` | Connexion PostgreSQL. Valeur de développement : base `datatodecision`, utilisateur `d2d`, mot de passe `d2d_dev_password`. |
| `Storage__RootPath` | Dossier des fichiers (raw, cleaned, reports, temp), hors du dossier public. |
| `Engine__Mode` | `Http` (moteur FastAPI; mode requis). |
| `Engine__BaseUrl`, `Engine__ApiKey` | Adresse et secret du moteur. |
| `Seed__AdminEmail`, `Seed__AdminPassword` | Premier administrateur (12 caractères minimum). |
| `Email__SmtpHost`, `Email__UserName`, `Email__Password` | Envoi des e-mails. Vide : fichiers dans `storage/temp/mail`. |
| `Security__AuthPostsPerMinute` | Limite des formulaires de compte par adresse (20 par défaut). |

Avec PostgreSQL installé sur la machine, créer l'utilisateur et la base :

```sql
CREATE USER d2d WITH PASSWORD 'd2d_dev_password' CREATEDB;
CREATE DATABASE datatodecision OWNER d2d;
```

## Lancement
```bash
# moteur (depuis la racine du dépôt)
pip install -r engine/requirements.txt
uvicorn engine.app.main:app --host 127.0.0.1 --port 8000

# application web
cd web/src/DataToDecision.Web
Engine__Mode=Http dotnet run
```

Pour démarrer l'application complète avec Docker (web, moteur et PostgreSQL),
configurer `.env` à partir de `.env.example`, puis lancer `docker compose up --build`.
L'application web attend que PostgreSQL et le moteur FastAPI soient prêts avant
de démarrer.

## Dépannage
- *Failed to connect to 127.0.0.1:5432* : PostgreSQL n'est pas démarré.
- *Aucun e-mail reçu* : regarder `storage/temp/mail`.
- *Traitement en échec* : page Administration → Processing jobs (erreur et identifiant de corrélation, repris dans les journaux).

## Conservation et suppression
Les fichiers d'un dataset (brut, copie préparée, nettoyé, rapports) sont supprimés avec lui.
Le journal d'audit est conservé ; il ne contient ni mot de passe ni ligne de données.
