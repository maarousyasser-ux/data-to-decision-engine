from collections.abc import Mapping
from typing import Any

import pandas as pd

from engine.app.cleaning.registry import register_strategy
from engine.app.services.profiler import iqr_outlier_bounds


@register_strategy("cap_outliers")
@register_strategy("cap_iqr")
def cap_outliers(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Clip numeric outliers to the profiler's 1.5-IQR bounds."""
    if column is None or column not in df.columns:
        raise ValueError(f"Column not found: {column}")
    if not pd.api.types.is_numeric_dtype(df[column].dtype):
        raise TypeError(f"Strategy requires a numeric column: {column}")

    lower, upper = iqr_outlier_bounds(df[column])
    result = df.copy()
    if lower is not None and upper is not None:
        result[column] = result[column].clip(lower=lower, upper=upper)
    return result


@register_strategy("drop_outliers")
def drop_outliers(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Drop rows whose selected numeric column is outside IQR bounds."""
    if column is None or column not in df.columns:
        raise ValueError(f"Column not found: {column}")
    if not pd.api.types.is_numeric_dtype(df[column].dtype):
        raise TypeError(f"Strategy requires a numeric column: {column}")

    lower, upper = iqr_outlier_bounds(df[column])
    if lower is None or upper is None:
        return df.copy()
    return df.loc[df[column].isna() | df[column].between(lower, upper)].copy()