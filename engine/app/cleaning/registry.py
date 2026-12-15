from dataclasses import dataclass
from collections.abc import Callable, Mapping
from typing import Any

import pandas as pd

from engine.app.services.profiler import detect_outliers_iqr


CleaningStrategy = Callable[[pd.DataFrame, str | None, Mapping[str, Any]], pd.DataFrame]

STRATEGIES: dict[str, CleaningStrategy] = {}
_DUPLICATE_STRATEGIES = {"remove_duplicates", "drop_duplicates"}
_IQR_STRATEGIES = {"cap_iqr", "cap_outliers"}
_DROP_OUTLIER_STRATEGIES = {"drop_outliers"}
_DATE_STRATEGIES = {"standardize_date", "standardize_dates"}
_TEXT_STRATEGIES = {"normalize_case", "normalize_text", "trim_whitespace"}


@dataclass(frozen=True)
class StrategyReport:
    dataframe: pd.DataFrame
    changed_count: int
    changed_unit: str
    message: str
    invalid_count: int = 0


def register_strategy(name: str) -> Callable[[CleaningStrategy], CleaningStrategy]:
    if not name or not name.strip():
        raise ValueError("Strategy name must not be empty")

    def decorator(strategy: CleaningStrategy) -> CleaningStrategy:
        if name in STRATEGIES:
            raise ValueError(f"Cleaning strategy already registered: {name}")
        STRATEGIES[name] = strategy
        return strategy

    return decorator


def get_strategy(name: str) -> CleaningStrategy:
    try:
        return STRATEGIES[name]
    except KeyError as exc:
        raise ValueError(f"Unknown cleaning strategy: {name}") from exc


def apply_strategy(
    df: pd.DataFrame,
    strategy: str,
    column: str | None = None,
    params: Mapping[str, Any] | None = None,
) -> pd.DataFrame:
    return get_strategy(strategy)(df, column, params or {})


def apply_strategy_with_report(
    df: pd.DataFrame,
    strategy: str,
    column: str | None = None,
    params: Mapping[str, Any] | None = None,
) -> StrategyReport:
    options = params or {}
    cleaned = apply_strategy(df, strategy, column, options)
    invalid_count = 0

    if strategy in _DUPLICATE_STRATEGIES:
        changed_count = len(df) - len(cleaned)
        changed_unit = "rows"
        message = f"Remove {changed_count} duplicate rows"
    elif strategy in _DROP_OUTLIER_STRATEGIES:
        if column is None:
            raise ValueError(f"{strategy} requires a column")
        changed_count = len(df) - len(cleaned)
        changed_unit = "rows"
        message = f"Drop {changed_count} outlier rows"
    elif strategy in _IQR_STRATEGIES:
        if column is None:
            raise ValueError(f"{strategy} requires a column")
        changed_count = int(detect_outliers_iqr(df[column]).sum())
        changed_unit = "cells"
        message = f"Cap {changed_count} outlier cells at IQR bounds"
    elif strategy in _DATE_STRATEGIES | _TEXT_STRATEGIES:
        if column is None:
            raise ValueError(f"{strategy} requires a column")
        before_missing = df[column].isna()
        after_missing = cleaned[column].isna()
        same_value = (
            df[column].astype("string")
            .eq(cleaned[column].astype("string"))
            .fillna(False)
        )
        changed_mask = before_missing.ne(after_missing) | (
            ~before_missing & ~after_missing & ~same_value
        )
        changed_count = int(changed_mask.sum())
        changed_unit = "cells"
        if strategy in _DATE_STRATEGIES:
            invalid_count = int((df[column].notna() & cleaned[column].isna()).sum())
            message = (
                f"Standardize {changed_count} date cells; "
                f"set {invalid_count} unparseable values to missing"
            )
        else:
            message = f"Normalize {changed_count} text cells"
    else:
        changed_unit = "rows" if strategy == "drop_rows" else "cells"
        if strategy == "drop_rows":
            changed_count = len(df) - len(cleaned)
            message = f"Remove {changed_count} rows with missing values"
        elif column is None:
            changed_count = 0
            message = f"{strategy} changed {changed_count} cells"
        else:
            changed_count = int((df[column].isna() & cleaned[column].notna()).sum())
            message = f"Fill {changed_count} missing cells using {strategy}"

    return StrategyReport(
        dataframe=cleaned,
        changed_count=changed_count,
        changed_unit=changed_unit,
        message=message,
        invalid_count=invalid_count,
    )