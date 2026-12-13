from collections.abc import Mapping
from typing import Any

import pandas as pd

from engine.app.cleaning.registry import register_strategy


def _validate_column(df: pd.DataFrame, column: str | None) -> None:
    if column is None or column not in df.columns:
        raise ValueError(f"Column not found: {column}")


def _non_missing_values(df: pd.DataFrame, column: str) -> pd.Series:
    values = df[column].dropna()
    if values.empty:
        raise ValueError(f"Cannot infer a fill value: column '{column}' has no values")
    return values


def _numeric_values(df: pd.DataFrame, column: str | None) -> pd.Series:
    _validate_column(df, column)
    if column is None:
        raise ValueError("A column is required")
    if not pd.api.types.is_numeric_dtype(df[column].dtype):
        raise TypeError(f"Strategy requires a numeric column: {column}")
    return _non_missing_values(df, column)


@register_strategy("fill_median")
def fill_median(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Fill missing numeric values with that column's median."""
    values = _numeric_values(df, column)
    result = df.copy()
    result[column] = result[column].fillna(values.median())
    return result


@register_strategy("fill_mean")
def fill_mean(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Fill missing numeric values with that column's mean."""
    values = _numeric_values(df, column)
    result = df.copy()
    result[column] = result[column].fillna(values.mean())
    return result


@register_strategy("fill_mode")
def fill_mode(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Fill missing values with the first mode (ties are deterministic)."""
    _validate_column(df, column)
    if column is None:
        raise ValueError("A column is required")
    values = _non_missing_values(df, column)
    modes = values.mode(dropna=True)
    result = df.copy()
    result[column] = result[column].fillna(modes.iloc[0])
    return result


@register_strategy("fill_constant")
def fill_constant(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Fill missing values with the scalar provided as params['value']."""
    _validate_column(df, column)
    if column is None:
        raise ValueError("A column is required")
    if "value" not in params:
        raise ValueError("fill_constant requires params['value']")
    value = params["value"]
    if not pd.api.types.is_scalar(value) or pd.isna(value):
        raise ValueError("params['value'] must be a non-null scalar")

    result = df.copy()
    result[column] = result[column].fillna(value)
    return result


@register_strategy("drop_rows")
def drop_rows(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Drop rows where the selected column is missing."""
    _validate_column(df, column)
    if column is None:
        raise ValueError("A column is required")
    return df.dropna(subset=[column]).copy()