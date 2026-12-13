import time

import pandas as pd
from fastapi.testclient import TestClient

from engine.app.core.file_io import read_file
from engine.app.core.type_detection import detect_column_type, is_mixed_date_column
from engine.app.main import app
from engine.app.services.profiler import (
    detect_case_differences,
    detect_mixed_date_formats,
    detect_outliers_iqr,
    fix_texts,
    iqr_outlier_bounds,
    profile_dataframe,
)


def test_iqr_outliers():
    series = pd.Series([1.0, 2.0, 2.0, 3.0, 100.0])

    mask = detect_outliers_iqr(series)

    assert mask.tolist() == [False, False, False, False, True]


def test_mixed_date_formats_and_case_differences():
    dates = pd.Series(["2024-01-15", "01/16/2024", "Jan 17, 2024"])
    names = pd.Series(["Alice", "alice", "Bob", None])

    assert len(detect_mixed_date_formats(dates)) >= 2
    assert is_mixed_date_column(dates)
    assert detect_column_type(dates) == "Date"
    assert detect_case_differences(names).tolist() == [True, True, False, False]


def test_fix_texts_and_profile():
    df = pd.DataFrame({
        "name": ["  Alice   Smith ", "Alice"],
        "amount": [10.0, 1000.0],
    })

    cleaned = fix_texts(df)

    assert cleaned["name"].tolist() == ["Alice Smith", "Alice"]
    assert cleaned is not df
    profile = profile_dataframe(df)
    assert profile["rows"] == 2
    assert profile["column_profiles"]["amount"]["outlier_count"] == 0
    assert [row["column"] for row in profile["table"]] == ["name", "amount"]
    assert profile["table"][0]["type"] == "Category"


def test_known_iqr_answers_and_missing_values(small_profile_df):
    amount_profile = profile_dataframe(small_profile_df)["column_profiles"]["amount"]

    assert amount_profile["missing"] == 0
    assert amount_profile["q1"] == 10.75
    assert amount_profile["q3"] == 34.0
    assert iqr_outlier_bounds(small_profile_df["amount"]) == (-24.125, 68.875)
    assert amount_profile["outlier_count"] == 1


def test_profile_route_returns_table(generated_profile_csv):
    client = TestClient(app)

    response = client.post(
        "/profile",
        json={"file_path": str(generated_profile_csv), "options": {}},
    )

    assert response.status_code == 200
    body = response.json()
    assert body["rows"] == 50_000
    assert set(body["table"][0]) == {"column", "type", "missing", "issue", "suggested_fix"}
    assert 0 <= body["quality_score"] <= 100
    assert set(body["quality_weights"]) == {"missing", "duplicates", "outliers", "format"}
    assert body["options"]["include_masks"] is False


def test_profile_50k_rows_under_30_seconds(generated_profile_csv):
    df, _ = read_file(str(generated_profile_csv))

    started = time.perf_counter()
    profile = profile_dataframe(df)
    elapsed = time.perf_counter() - started

    assert profile["rows"] == 50_000
    assert elapsed < 30