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