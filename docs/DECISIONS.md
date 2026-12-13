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