import re
from typing import Any

import pandas as pd


DATE_FORMATS = (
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


def date_formats(series: pd.Series) -> list[str]:
    """Return explicit date formats that successfully parse column values."""
    matches: set[str] = set()
    values = series.dropna()

    for fmt in DATE_FORMATS:
        try:
            parsed = pd.to_datetime(values, format=fmt, errors="coerce")
        except (TypeError, ValueError, OverflowError):
            continue
        if parsed.notna().sum() >= max(1, len(values) * 0.8):
            matches.add(fmt)

    return sorted(matches)


def detect_mixed_date_formats(series: pd.Series) -> list[str]:
    """Return the formats used when a date column is parsed in several formats."""
    explicit_formats = date_formats(series)
    if explicit_formats:
        return explicit_formats

    formats: set[str] = set()
    for value in series.dropna().astype(str):
        text = value.strip()
        if re.fullmatch(r"\d{4}-\d{1,2}-\d{1,2}(?:[T ].*)?", text):
            formats.add("%Y-%m-%d")
        elif re.fullmatch(r"\d{1,2}/\d{1,2}/\d{4}(?:[ T].*)?", text):
            first = int(text.split("/", 1)[0])
            formats.add("%d/%m/%Y" if first > 12 else "%m/%d/%Y")
        elif re.fullmatch(r"\d{1,2}-\d{1,2}-\d{4}(?:[ T].*)?", text):
            first = int(text.split("-", 1)[0])
            formats.add("%d-%m-%Y" if first > 12 else "%m-%d-%Y")
        elif re.fullmatch(r"[A-Za-z]{3,}\s+\d{1,2},?\s+\d{4}", text):
            formats.add("%B %d, %Y")
        elif re.fullmatch(r"\d{1,2}\s+[A-Za-z]{3,}\s+\d{4}", text):
            formats.add("%d %B %Y")
    return sorted(formats)


def is_mixed_date_column(series: pd.Series) -> bool:
    formats = date_formats(series)
    if len(formats) > 1:
        return True

    values = series.dropna().astype(str).str.strip()
    if values.empty:
        return False

    families: set[str] = set()
    for value in values:
        if re.fullmatch(r"\d{4}[-/]\d{1,2}[-/]\d{1,2}(?:[T ].*)?", value):
            families.add("iso")
        elif re.fullmatch(r"\d{1,2}/\d{1,2}/\d{4}(?:[ T].*)?", value):
            families.add("slash")
        elif re.fullmatch(r"\d{1,2}-\d{1,2}-\d{4}(?:[ T].*)?", value):
            families.add("dash")
        elif re.search(r"[A-Za-z]", value):
            families.add("named")
    return len(families) > 1


def detect_column_type(series: pd.Series) -> str:
    if pd.api.types.is_bool_dtype(series.dtype):
        return "Boolean"
    if pd.api.types.is_numeric_dtype(series.dtype):
        return "Number"
    if pd.api.types.is_datetime64_any_dtype(series.dtype):
        return "Date"

    non_missing = series.dropna()
    if non_missing.empty:
        return "Text"
    if is_mixed_date_column(non_missing) or date_formats(non_missing):
        return "Date"

    text = non_missing.astype(str)
    unique = text.nunique(dropna=True)
    if len(text) > 0 and (unique / len(text) <= 0.5 or unique <= 20):
        return "Category"
    return "Text"


def infer_column_type(series: pd.Series) -> str:
    return detect_column_type(series)


detect_type = detect_column_type


def detect_column_types(df: pd.DataFrame) -> dict[str, str]:
    return {str(column): detect_column_type(df[column]) for column in df.columns}


detect_types = detect_column_types


def profile_type(series: pd.Series) -> dict[str, Any]:
    column_type = detect_column_type(series)
    return {
        "type": column_type,
        "column_type": column_type,
        "date_formats": date_formats(series) if column_type == "Date" else [],
        "mixed_date_formats": is_mixed_date_column(series) if column_type == "Date" else False,
    }
