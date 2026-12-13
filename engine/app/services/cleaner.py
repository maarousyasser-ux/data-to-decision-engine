from collections.abc import Mapping, Sequence
from dataclasses import dataclass
from datetime import date, datetime
from typing import Any

import pandas as pd

from engine.app.cleaning import STRATEGIES
from engine.app.cleaning.registry import apply_strategy_with_report
from engine.app.core.file_io import read_file


@dataclass(frozen=True)
class CleaningResult:
    dataframe: pd.DataFrame
    logs: list[dict[str, Any]]
    rows_before: int


def _validate_step(step: Mapping[str, Any], index: int) -> tuple[str, str | None, Mapping[str, Any]]:
    strategy = step.get("strategy")
    column = step.get("column")
    params = step.get("params", {})

    if not isinstance(strategy, str) or strategy not in STRATEGIES:
        raise ValueError(f"Invalid cleaning strategy at step {index}: {strategy!r}")
    if column is not None and not isinstance(column, str):
        raise TypeError(f"Column for cleaning step {index} must be a string or null")
    if not isinstance(params, Mapping):
        raise TypeError(f"Params for cleaning step {index} must be an object")

    return strategy, column, params


def apply_steps(
    raw_dataframe: pd.DataFrame,
    active_steps: Sequence[Mapping[str, Any]],
) -> CleaningResult:
    """Replay active steps in order from a fresh copy of the supplied raw data."""
    result = raw_dataframe.copy(deep=True)
    logs: list[dict[str, Any]] = []

    for index, step in enumerate(active_steps):
        if not isinstance(step, Mapping):
            raise TypeError(f"Cleaning step {index} must be an object")
        strategy, column, params = _validate_step(step, index)
        report = apply_strategy_with_report(result, strategy, column, params)
        result = report.dataframe
        logs.append({
            "strategy": strategy,
            "column": column,
            "params": dict(params),
            "changed_count": report.changed_count,
            "changed_unit": report.changed_unit,
            "invalid_count": report.invalid_count,
            "message": report.message,
        })

    return CleaningResult(
        dataframe=result,
        logs=logs,
        rows_before=len(raw_dataframe),
    )


def clean_file(
    file_path: str,
    active_steps: Sequence[Mapping[str, Any]],
) -> CleaningResult:
    """Load the original file and replay only the currently active steps."""
    raw_dataframe, _ = read_file(file_path)
    return apply_steps(raw_dataframe, active_steps)


def _json_value(value: Any) -> Any:
    if value is None or value is pd.NA or value is pd.NaT:
        return None
    if isinstance(value, (pd.Timestamp, datetime, date)):
        return value.isoformat()
    if hasattr(value, "item"):
        value = value.item()
    if pd.isna(value):
        return None
    if isinstance(value, (str, int, float, bool)):
        return value
    return str(value)


def _affected_columns(
    raw_dataframe: pd.DataFrame,
    active_steps: Sequence[Mapping[str, Any]],
) -> list[str]:
    affected: list[str] = []
    row_operations = {"drop_rows", "drop_duplicates", "remove_duplicates"}

    for index, step in enumerate(active_steps):
        if not isinstance(step, Mapping):
            raise TypeError(f"Cleaning step {index} must be an object")
        strategy, column, params = _validate_step(step, index)

        if strategy in row_operations or column is None:
            candidates = params.get("subset") or list(raw_dataframe.columns)
            if isinstance(candidates, str):
                candidates = [candidates]
        else:
            candidates = [column]

        for name in candidates:
            if name in raw_dataframe.columns and name not in affected:
                affected.append(name)

    return affected


def preview_file(
    file_path: str,
    active_steps: Sequence[Mapping[str, Any]],
    sample_size: int = 3,
    seed: int = 42,
) -> dict[str, Any]:
    """Return a reproducible before/after sample for columns affected by steps."""
    if sample_size < 0:
        raise ValueError("sample_size must not be negative")

    raw_dataframe, _ = read_file(file_path)
    preview, _ = preview_dataframe(raw_dataframe, active_steps, sample_size, seed)
    return preview


def preview_dataframe(
    raw_dataframe: pd.DataFrame,
    active_steps: Sequence[Mapping[str, Any]],
    sample_size: int = 3,
    seed: int = 42,
) -> tuple[dict[str, Any], CleaningResult]:
    if sample_size < 0:
        raise ValueError("sample_size must not be negative")

    replay = apply_steps(raw_dataframe, active_steps)
    columns = _affected_columns(raw_dataframe, active_steps)
    sample = raw_dataframe.sample(
        n=min(sample_size, len(raw_dataframe)),
        random_state=seed,
    )

    rows: list[dict[str, Any]] = []
    for index, before_row in sample.iterrows():
        after_exists = index in replay.dataframe.index
        rows.append({
            "index": _json_value(index),
            "before": {
                name: _json_value(before_row[name])
                for name in columns
            },
            "after": (
                {
                    name: _json_value(replay.dataframe.at[index, name])
                    for name in columns
                }
                if after_exists
                else None
            ),
        })

    return (
        {
            "seed": seed,
            "sample_size": len(rows),
            "columns": columns,
            "rows": rows,
            "logs": replay.logs,
        },
        replay,
    )


replay_cleaning_steps = apply_steps
preview_cleaning = preview_file