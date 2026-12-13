from collections.abc import Mapping
from typing import Any

from engine.app.config import DEFAULT_QUALITY_WEIGHTS, get_quality_weights

MAX_QUALITY_SCORE = 100.0


COMPONENT_ALIASES = {
    "missing": ("missing", "missing_values", "missing_pct", "missing_penalty"),
    "duplicates": ("duplicates", "duplicate", "duplicate_pct", "duplicate_penalty"),
    "outliers": ("outliers", "outlier", "outlier_pct", "outlier_penalty"),
    "format": ("format", "formats", "format_issues", "format_pct", "format_penalty"),
}


def _clamp(value: float) -> float:
    return max(0.0, min(1.0, value))


def _ratio(value: Any) -> float:
    if value is None:
        return 0.0
    if isinstance(value, bool):
        return 1.0 if value else 0.0
    try:
        number = float(value)
    except (TypeError, ValueError):
        return 0.0
    if number > 1:
        number /= 100.0
    return _clamp(number)


def _find_value(source: Mapping[str, Any], names: tuple[str, ...]) -> Any:
    for name in names:
        if name in source:
            return source[name]
    return None


def _profile_penalties(profile: Mapping[str, Any]) -> dict[str, float]:
    rows = float(profile.get("rows", profile.get("row_count", 0)) or 0)
    column_profiles = profile.get("column_profiles")
    if not isinstance(column_profiles, Mapping):
        column_profiles = {
            str(item.get("column", index)): item
            for index, item in enumerate(profile.get("column_profiles_list", []))
            if isinstance(item, Mapping)
        }

    direct = profile.get("penalties")
    if isinstance(direct, Mapping):
        base = direct
    else:
        base = profile

    missing = _find_value(base, COMPONENT_ALIASES["missing"])
    if missing is None and column_profiles:
        missing_count = sum(
            int(item.get("missing_count", item.get("missing", 0)) or 0)
            for item in column_profiles.values()
            if isinstance(item, Mapping)
        )
        missing = missing_count / (rows * len(column_profiles)) if rows and column_profiles else 0

    duplicate_count = profile.get("duplicate_count")
    if duplicate_count is None:
        duplicate_count = profile.get("duplicates_count")
    if duplicate_count is not None:
        duplicates = float(duplicate_count) / rows if rows else float(duplicate_count)
    else:
        duplicates = _find_value(base, COMPONENT_ALIASES["duplicates"])

    outlier_count = None
    format_issue_count = 0
    if column_profiles:
        outlier_count = sum(
            int(item.get("outlier_count", item.get("outliers", 0)) or 0)
            for item in column_profiles.values()
            if isinstance(item, Mapping)
        )
        for item in column_profiles.values():
            if not isinstance(item, Mapping):
                continue
            if item.get("has_mixed_formats"):
                format_issue_count += 1
            format_issue_count += len(item.get("mixed_date_formats", []) or [])
            format_issue_count += int(item.get("case_difference_count", item.get("case_differences", 0)) or 0)
            if item.get("needs_text_cleanup"):
                format_issue_count += 1

    outliers = _find_value(base, COMPONENT_ALIASES["outliers"])
    if outliers is None and outlier_count is not None:
        outliers = outlier_count / rows if rows else outlier_count

    formats = _find_value(base, COMPONENT_ALIASES["format"])
    format_penalty = None
    if formats is None:
        if column_profiles:
            format_penalty = _clamp(format_issue_count / len(column_profiles))
        else:
            format_penalty = 0.0
    else:
        format_penalty = _ratio(formats)

    return {
        "missing": _ratio(missing),
        "duplicates": _ratio(duplicates),
        "outliers": _ratio(outliers),
        "format": format_penalty,
    }


def quality_score(profile: Mapping[str, Any] | Any, weights: Mapping[str, float] | None = None) -> float:
    """Convert a profile into a deterministic score between 0 and 100."""
    if hasattr(profile, "columns") and hasattr(profile, "duplicated"):
        from engine.app.services.profiler import profile_dataframe

        profile = profile_dataframe(profile)
    if not isinstance(profile, Mapping):
        raise TypeError("profile must be a mapping")

    selected = dict(weights or get_quality_weights())
    normalized_weights: dict[str, float] = {}
    for name, default in DEFAULT_QUALITY_WEIGHTS.items():
        try:
            normalized_weights[name] = max(0.0, float(selected.get(name, default)))
        except (TypeError, ValueError):
            normalized_weights[name] = default

    total_weight = sum(normalized_weights.values())
    if total_weight <= 0:
        normalized_weights = dict(DEFAULT_QUALITY_WEIGHTS)
        total_weight = sum(normalized_weights.values())

    penalties = _profile_penalties(profile)
    weighted_penalty = sum(
        normalized_weights[name] / total_weight * penalties[name]
        for name in DEFAULT_QUALITY_WEIGHTS
    )
    return round(_clamp(1.0 - weighted_penalty) * MAX_QUALITY_SCORE, 2)


calculate_quality_score = quality_score
calculate_score = quality_score