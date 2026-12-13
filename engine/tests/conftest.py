from pathlib import Path

import pandas as pd
import pytest


@pytest.fixture
def small_profile_df() -> pd.DataFrame:
    return pd.DataFrame(
        {
            "id": [1, 2, 3, 4],
            "category": ["A", "a", "B", "B"],
            "date": ["2024-01-01", "01/02/2024", "2024-01-03", "Jan 4, 2024"],
            "amount": [10.0, 11.0, 12.0, 100.0],
        }
    )


@pytest.fixture
def generated_profile_csv(tmp_path: Path) -> Path:
    path = tmp_path / "generated_profile.csv"
    rows = 50_000
    frame = pd.DataFrame(
        {
            "id": range(rows),
            "category": [f"cat_{index % 20}" for index in range(rows)],
            "amount": [float(index % 100) for index in range(rows)],
            "date": ["2024-01-01"] * rows,
        }
    )
    frame.to_csv(path, index=False)
    return path