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
using configurable weights. The default weights are 30, 25, 20, and 25,
respectively. Administrators can override them through the
`QUALITY_SCORE_WEIGHTS` environment variable or `QUALITY_WEIGHTS` configuration.