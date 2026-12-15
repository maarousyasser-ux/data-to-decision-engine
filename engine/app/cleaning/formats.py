from collections.abc import Mapping
from datetime import datetime
from typing import Any

import pandas as pd

from engine.app.cleaning.registry import register_strategy
from engine.app.services.profiler import fix_text


_DATE_FORMATS = (
    "%Y-%m-%d",
    "%Y/%m/%d",
    "%d/%m/%Y",
    "%m/%d/%Y",
    "%d-%m-%Y",
    "%m-%d-%Y",
    "%d %b %Y",
    "%d %B %Y",
    "%b %d, %Y",
    "%B %d, %Y",
)


def _parse_date(value: Any) -> pd.Timestamp | pd.NaT:
    if pd.isna(value):
        return pd.NaT
    if isinstance(value, str):
        text = value.strip()
        if not text:
            return pd.NaT
        for date_format in _DATE_FORMATS:
            try:
                return pd.Timestamp(datetime.strptime(text, date_format))
            except ValueError:
                continue
        return pd.to_datetime(text, errors="coerce", dayfirst=True)
    return pd.to_datetime(value, errors="coerce", dayfirst=True)


def _validate_column(df: pd.DataFrame, column: str | None) -> str:
    if column is None or column not in df.columns:
        raise ValueError(f"Column not found: {column}")
    return column


@register_strategy("standardize_date")
@register_strategy("standardize_dates")
def standardize_dates(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Convert parseable dates to YYYY-MM-DD and mark invalid dates as missing."""
    name = _validate_column(df, column)
    parsed = df[name].map(_parse_date)
    standardized = parsed.map(
        lambda value: pd.NA if pd.isna(value) else value.strftime("%Y-%m-%d")
    ).astype("string")

    result = df.copy()
    result[name] = standardized
    return result


@register_strategy("normalize_text")
@register_strategy("normalize_case")
def normalize_case(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Trim and collapse whitespace, then normalize string values to uppercase."""
    name = _validate_column(df, column)
    result = df.copy()
    result[name] = result[name].map(lambda value: fix_text(value, case="upper"))
    return result


@register_strategy("trim_whitespace")
def trim_whitespace(
    df: pd.DataFrame, column: str | None, params: Mapping[str, Any]
) -> pd.DataFrame:
    """Trim leading and trailing whitespace without changing text case."""
    name = _validate_column(df, column)
    result = df.copy()
    result[name] = result[name].map(
        lambda value: value.strip() if isinstance(value, str) else value
    )
    return result