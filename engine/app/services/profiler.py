import re
from collections.abc import Iterable
from typing import Any

import pandas as pd

from engine.app.core.type_detection import (
    coerce_numeric,
    detect_column_type,
    detect_mixed_date_formats,
    is_mixed_date_column,
)


def detect_outliers_iqr(series: pd.Series) -> pd.Series:
    """Return a boolean mask identifying IQR outliers in a numeric Series."""
    numeric = coerce_numeric(series)
    q1 = numeric.quantile(0.25)
    q3 = numeric.quantile(0.75)
    if pd.isna(q1) or pd.isna(q3):
        return pd.Series(False, index=series.index, dtype=bool)

    iqr = q3 - q1
    lower = q1 - 1.5 * iqr
    upper = q3 + 1.5 * iqr
    return numeric.notna() & ((numeric < lower) | (numeric > upper))


# Short and descriptive aliases used by callers and older integrations.
detect_iqr_outliers = detect_outliers_iqr
find_iqr_outliers = detect_outliers_iqr


def iqr_outlier_count(series: pd.Series) -> int:
    return int(detect_outliers_iqr(series).sum())


def iqr_outlier_bounds(series: pd.Series) -> tuple[float | None, float | None]:
    numeric = coerce_numeric(series).dropna()
    if numeric.empty:
        return None, None

    q1 = numeric.quantile(0.25)
    q3 = numeric.quantile(0.75)
    iqr = q3 - q1
    return float(q1 - 1.5 * iqr), float(q3 + 1.5 * iqr)


def has_mixed_date_formats(series: pd.Series) -> bool:
    return len(detect_mixed_date_formats(series)) > 1


def detect_case_differences(series: pd.Series) -> pd.Series:
    """Return a boolean mask for values that have a case-insensitive duplicate."""
    result = pd.Series(False, index=series.index, dtype=bool)
    text = series.dropna().astype(str).str.strip()
    if text.empty:
        return result

    normalized = text.str.casefold()
    conflicting_keys = {
        key
        for key, values in text.groupby(normalized)
        if values.str.casefold().nunique() == 1 and values.nunique() > 1
    }
    result.loc[text.index] = normalized.map(
        lambda key: key in conflicting_keys
    )
    return result


# Common alternate names.
find_case_differences = detect_case_differences
detect_case_variations = detect_case_differences


def case_difference_groups(series: pd.Series) -> dict[str, list[str]]:
    text = series.dropna().astype(str)
    groups: dict[str, list[str]] = {}
    for key, values in text.groupby(text.str.strip().str.casefold(), sort=True):
        distinct = pd.unique(values.str.strip())
        if len(distinct) > 1:
            groups[str(key)] = [str(value) for value in distinct]
    return groups


def fix_text(value: Any, case: str | None = None) -> Any:
    """Trim a scalar, collapse repeated whitespace, and optionally normalize case."""
    if pd.isna(value):
        return value
    if not isinstance(value, str):
        return value

    fixed = re.sub(r"\s+", " ", value.strip())
    if case:
        case_name = case.lower()
        if case_name in {"lower", "lowercase"}:
            fixed = fixed.lower()
        elif case_name in {"upper", "uppercase"}:
            fixed = fixed.upper()
        elif case_name in {"title", "titlecase"}:
            fixed = fixed.title()
    return fixed


def fix_texts(
    df: pd.DataFrame,
    columns: Iterable[str] | None = None,
    case: str | None = None,
) -> pd.DataFrame:
    """Return a copy with whitespace cleaned in selected text columns."""
    result = df.copy()
    selected = list(columns) if columns is not None else [
        name for name in result.columns
        if pd.api.types.is_object_dtype(result[name].dtype)
        or pd.api.types.is_string_dtype(result[name].dtype)
    ]

    for name in selected:
        if name in result.columns:
            result[name] = result[name].map(lambda value: fix_text(value, case))
    return result


fix_text_columns = fix_texts


def fix_text_column(series: pd.Series, case: str | None = None) -> pd.Series:
    return series.map(lambda value: fix_text(value, case))


def profile_column(series: pd.Series) -> dict[str, Any]:
    missing = int(series.isna().sum())
    non_missing = int(series.notna().sum())
    column_type = detect_column_type(series)
    outliers = detect_outliers_iqr(series) if column_type == "Number" else None

    profile: dict[str, Any] = {
        "column": str(series.name),
        "type": column_type,
        "dtype": str(series.dtype),
        "missing": missing,
        "missing_count": missing,
        "missing_pct": (missing / len(series) * 100) if len(series) else 0.0,
        "non_missing": non_missing,
        "unique": int(series.nunique(dropna=True)),
        "unique_count": int(series.nunique(dropna=True)),
        "sample_values": [
            str(value) for value in series.dropna().head(3).tolist()
        ],
        "issue": None,
        "suggested_fix": None,
        "issues": [],
        "suggested_fixes": [],
    }

    issues: list[str] = []
    fixes: list[str] = []

    if missing:
        issues.append("Missing values")
        fixes.append("Fill with median")

    if column_type == "Number":
        numeric = coerce_numeric(series).dropna()
        lower, upper = iqr_outlier_bounds(series)
        profile.update({
            "min": float(numeric.min()) if not numeric.empty else None,
            "max": float(numeric.max()) if not numeric.empty else None,
            "mean": float(numeric.mean()) if not numeric.empty else None,
            "median": float(numeric.median()) if not numeric.empty else None,
            "outliers": int(outliers.sum()) if outliers is not None else 0,
            "outlier_count": int(outliers.sum()) if outliers is not None else 0,
            "outlier_mask": outliers,
            "q1": float(numeric.quantile(0.25)) if not numeric.empty else None,
            "q3": float(numeric.quantile(0.75)) if not numeric.empty else None,
            "lower_bound": lower,
            "upper_bound": upper,
            "iqr_bounds": {"lower": lower, "upper": upper},
        })
        if outliers is not None and bool(outliers.any()):
            issues.append("IQR outliers")
            fixes.append("Cap at IQR bounds")
    elif column_type == "Date":
        formats = detect_mixed_date_formats(series)
        mixed = is_mixed_date_column(series)
        profile.update({
            "date_formats": formats,
            "mixed_date_formats": formats if mixed else [],
            "has_mixed_formats": mixed,
        })
        if mixed:
            issues.append("Mixed date formats")
            fixes.append("Standardize to YYYY-MM-DD")
    elif column_type == "Category":
        differences = detect_case_differences(series)
        groups = case_difference_groups(series)
        profile.update({
            "case_differences": int(differences.sum()),
            "case_difference_count": int(differences.sum()),
            "case_difference_groups": groups,
        })
        if groups:
            issues.append("Case differences")
            fixes.append("Normalize text")
    else:
        text = series.dropna().astype(str)
        needs_trim = bool(text.map(lambda value: value != value.strip() or re.search(r"\s{2,}", value)).any())
        profile.update({
            "needs_text_cleanup": needs_trim,
        })
        if needs_trim:
            issues.append("Inconsistent text whitespace")
            fixes.append("Normalize text")

    profile["issues"] = issues
    profile["suggested_fixes"] = fixes
    profile["issue"] = "; ".join(issues) if issues else "None"
    profile["suggested_fix"] = "; ".join(fixes) if fixes else "None"

    return profile


def profile_dataframe(df: pd.DataFrame) -> dict[str, Any]:
    """Build a JSON-friendly profile while retaining outlier masks for API use."""
    column_profiles = [profile_column(df[name]) for name in df.columns]
    columns = {str(profile["column"]): profile for profile in column_profiles}
    duplicate_count = int(df.duplicated().sum())
    duplicate_percentage = duplicate_count / len(df) if len(df) else 0.0
    table = [
        {
            "column": profile["column"],
            "type": profile["type"],
            "missing": profile["missing"],
            "issue": profile["issue"],
            "suggested_fix": profile["suggested_fix"],
        }
        for profile in column_profiles
    ]
    return {
        "rows": len(df),
        "row_count": len(df),
        "columns": len(df.columns),
        "column_count": len(df.columns),
        "column_names": list(df.columns),
        "duplicate_count": duplicate_count,
        "duplicates_count": duplicate_count,
        "duplicate_pct": duplicate_percentage,
        "duplicates": duplicate_percentage,
        "column_profiles": columns,
        "column_profiles_list": column_profiles,
        "profiles": columns,
        "table": table,
        "profiling_table": table,
    }


profile = profile_dataframe


def get_profile_table(df: pd.DataFrame) -> list[dict[str, Any]]:
    return profile_dataframe(df)["table"]
