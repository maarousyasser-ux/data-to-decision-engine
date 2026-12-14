# Python data engine

The FastAPI service reads CSV/XLSX files, profiles data quality, replays cleaning
steps, calculates analytics, and evaluates business insight rules. It is the
analytics implementation used by the ASP.NET application when `Engine__Mode`
is `Http`.

## Run locally

From the repository root, install the pinned development dependencies and start
the service:

```powershell
python -m pip install -r engine/requirements-dev.txt
uvicorn engine.app.main:app --host 127.0.0.1 --port 8000
```

OpenAPI/Swagger is available at `http://127.0.0.1:8000/docs`. If `ENGINE_API_KEY`
is configured, send it in the `X-API-Key` header for API calls; `/health` remains
available for readiness checks.

## API

- `GET /health` — readiness check.
- `POST /profile` — profile a CSV or XLSX file and calculate its quality score.
- `POST /clean/preview` — replay proposed cleaning steps and return a sample.
- `POST /clean/apply` — replay steps from the raw file and save a cleaned CSV.
- `POST /analyze` — calculate KPIs, monthly revenue, category totals, and filter
  choices. Revenue uses the mapped `Amount` field or `Quantity × UnitPrice`.
- `POST /insights` — evaluate `returns_rising`, `price_spikes`,
  `revenue_concentration`, `basket_decline`, and `seasonal_peak`. Enabled rules
  that lack required fields or history return `NotEvaluated` with a reason.

Analysis mappings are objects from input column name to role, for example:

```json
{
  "Date": "Date",
  "Amount": "Amount",
  "Order ID": "OrderId",
  "Category": "Category",
  "Region": "Region",
  "ReturnStatus": "ReturnStatus"
}
```

When `OrderId` is not mapped, order count and average basket are available only
when the caller declares `one_row_per_order: true`. Return-rate deltas are in
percentage points; revenue, order-count, and average-basket deltas are percent
changes against the selected prior period.

The cleaning API restricts input and output paths to the configured `storage/`
directory. `STORAGE_DIR` defaults to the repository's `storage/` directory.
`QUALITY_SCORE_WEIGHTS` can override the default score weights with a JSON
object. See [`../docs/DECISIONS.md`](../docs/DECISIONS.md) and
[`../docs/api-contract/openapi.yaml`](../docs/api-contract/openapi.yaml) for
contract details.

## Reproducible test data

Generate the ignored 48,000-row sales fixture:

```powershell
python -m engine.scripts.generate_test_data
```

The generator uses seed `42` by default and prints the expected/observed counts.
The fixture contains exactly 132 duplicate rows, 3,840 missing quantity cells,
and 27 IQR price outliers, plus mixed date formats, region casing variants, a
Fashion return-rate increase, a November peak, a category revenue concentration,
and a year-over-year basket decline. The CSV is ignored by Git.

## Tests and coverage

```powershell
python -m pytest engine/tests -q
python -m pytest engine/tests --cov=engine.app --cov-report=term-missing
```

The suite includes file-format and error handling, type detection, profiling,
cleaning replay, API contracts, analytics, insight rules, and a 50,000-row
profiling performance check.

## Docker

From the repository root, copy `.env.example` to `.env`, set the shared
`ENGINE_API_KEY` and other required secrets, then run:

```powershell
docker compose up --build
```

The engine image is built from `engine/Dockerfile`, uses Python 3.11, and shares
the named `/app/storage` volume with the web container. The engine is exposed
only on the Compose network, not published to the host.
