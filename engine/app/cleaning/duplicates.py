from collections.abc import Mapping
from typing import Any

import pandas as pd

from engine.app.cleaning.registry import register_strategy


@register_strategy("drop_duplicates")
@register_strategy("remove_duplicates")
def remove_duplicates(
    df: pd.DataFrame,
    column: str | None,
    params: Mapping[str, Any],
) -> pd.DataFrame:
    """Remove duplicate rows, retaining the selected occurrence."""
    keep = params.get("keep", "first")
    if keep not in {"first", "last"}:
        raise ValueError("params['keep'] must be 'first' or 'last'")

    subset = params.get("subset")
    if subset is None and column is not None:
        subset = [column]
    if isinstance(subset, str):
        subset = [subset]
    if subset is not None:
        unknown = [name for name in subset if name not in df.columns]
        if unknown:
            raise ValueError(f"Unknown duplicate columns: {', '.join(unknown)}")

    return df.drop_duplicates(subset=subset, keep=keep).copy()


drop_duplicates = remove_duplicates

