from pathlib import Path

import pandas as pd
import pytest
from fastapi.testclient import TestClient

from engine.app.api import clean as clean_api
from engine.app.cleaning import (
    STRATEGIES,
    apply_strategy,
    apply_strategy_with_report,
)
from engine.app.core.file_io import read_file
from engine.app.core.quality_score import quality_score
from engine.app.main import app
from engine.app.services.cleaner import clean_file, preview_file
from engine.app.services.profiler import profile_dataframe


@pytest.fixture
def frame_with_missing_values():
    return pd.DataFrame(
        {
            "number": [1.0, None, 3.0],
            "category": ["red", None, "blue"],
        }
    )


def test_fill_median(frame_with_missing_values):
    cleaned = apply_strategy(frame_with_missing_values, "fill_median", "number")

    assert cleaned["number"].tolist() == [1.0, 2.0, 3.0]
    assert frame_with_missing_values["number"].isna().sum() == 1


def test_fill_mean(frame_with_missing_values):
    cleaned = apply_strategy(frame_with_missing_values, "fill_mean", "number")

    assert cleaned["number"].tolist() == [1.0, 2.0, 3.0]


def test_fill_mode(frame_with_missing_values):
    cleaned = apply_strategy(frame_with_missing_values, "fill_mode", "category")

    assert cleaned["category"].tolist() == ["red", "blue", "blue"]


def test_fill_constant(frame_with_missing_values):
    cleaned = apply_strategy(
        frame_with_missing_values,
        "fill_constant",
        "category",
        {"value": "unknown"},
    )

    assert cleaned["category"].tolist() == ["red", "unknown", "blue"]


def test_drop_rows(frame_with_missing_values):
    cleaned = apply_strategy(frame_with_missing_values, "drop_rows", "category")

    assert cleaned.index.tolist() == [0, 2]
    assert len(frame_with_missing_values) == 3


def test_numeric_strategies_reject_categories(frame_with_missing_values):
    with pytest.raises(TypeError, match="numeric column"):
        apply_strategy(frame_with_missing_values, "fill_median", "category")


def test_missing_strategy_requires_constant_value(frame_with_missing_values):
    with pytest.raises(ValueError, match="params\\['value'\\]"):
        apply_strategy(frame_with_missing_values, "fill_constant", "category")


def test_missing_strategies_register_on_package_import():
    assert {
        "fill_median",
        "fill_mean",
        "fill_mode",
        "fill_constant",
        "drop_rows",
    }.issubset(STRATEGIES)


def test_every_missing_strategy_returns_a_copy(frame_with_missing_values):
    original = frame_with_missing_values.copy(deep=True)
    calls = [
        ("fill_median", "number", {}),
        ("fill_mean", "number", {}),
        ("fill_mode", "category", {}),
        ("fill_constant", "category", {"value": "unknown"}),
        ("drop_rows", "category", {}),
    ]

    for strategy, column, params in calls:
        cleaned = apply_strategy(frame_with_missing_values, strategy, column, params)
        assert cleaned is not frame_with_missing_values
        pd.testing.assert_frame_equal(frame_with_missing_values, original)


def test_cap_iqr_reuses_profiler_bounds_and_reports_changed_cells():
    df = pd.DataFrame({"value": [10.0, 11.0, 12.0, 13.0, 100.0]})

    report = apply_strategy_with_report(df, "cap_iqr", "value")

    assert report.dataframe["value"].tolist() == [10.0, 11.0, 12.0, 13.0, 16.0]
    assert report.changed_count == 1
    assert report.changed_unit == "cells"
    assert report.message == "Cap 1 outlier cells at IQR bounds"
    pd.testing.assert_frame_equal(df, pd.DataFrame({"value": [10.0, 11.0, 12.0, 13.0, 100.0]}))


def test_drop_outliers_removes_outlier_rows_and_reports_them():
    df = pd.DataFrame({"value": [10.0, 11.0, 12.0, 13.0, 100.0]})

    report = apply_strategy_with_report(df, "drop_outliers", "value")

    assert report.dataframe["value"].tolist() == [10.0, 11.0, 12.0, 13.0]
    assert report.changed_count == 1
    assert report.changed_unit == "rows"
    assert report.message == "Drop 1 outlier rows"
    assert len(df) == 5


def test_trim_whitespace_trims_text_without_changing_case():
    df = pd.DataFrame({"city": [" casablanca ", "RABAT", None]})

    report = apply_strategy_with_report(df, "trim_whitespace", "city")

    assert report.dataframe["city"].tolist()[:2] == ["casablanca", "RABAT"]
    assert pd.isna(report.dataframe["city"].iloc[2])
    assert report.changed_count == 1


@pytest.mark.parametrize(
    ("keep", "expected_payload"),
    [("first", "original"), ("last", "updated")],
)
def test_remove_duplicates_keep_selection_and_report(keep, expected_payload):
    df = pd.DataFrame(
        {
            "id": [1, 1, 2],
            "payload": ["original", "updated", "other"],
        }
    )

    report = apply_strategy_with_report(
        df,
        "remove_duplicates",
        "id",
        {"keep": keep},
    )

    assert report.dataframe["payload"].tolist() == [expected_payload, "other"]
    assert report.changed_count == 1
    assert report.changed_unit == "rows"
    assert report.message == "Remove 1 duplicate rows"
    assert len(df) == 3


def test_missing_strategy_report_counts_filled_cells(frame_with_missing_values):
    report = apply_strategy_with_report(
        frame_with_missing_values,
        "fill_constant",
        "category",
        {"value": "unknown"},
    )

    assert report.changed_count == 1
    assert report.changed_unit == "cells"
    assert report.message == "Fill 1 missing cells using fill_constant"


def test_standardize_dates_uses_day_first_and_marks_invalid_as_missing():
    df = pd.DataFrame(
        {"date": ["03/04/2025", "2025-04-05", "not a date", None]}
    )

    report = apply_strategy_with_report(df, "standardize_dates", "date")

    assert report.dataframe["date"].tolist()[:3] == [
        "2025-04-03",
        "2025-04-05",
        pd.NA,
    ]
    assert pd.isna(report.dataframe["date"].iloc[3])
    assert report.changed_count == 2
    assert report.invalid_count == 1
    assert "1 unparseable values to missing" in report.message
    assert df["date"].iloc[:3].tolist() == ["03/04/2025", "2025-04-05", "not a date"]
    assert pd.isna(df["date"].iloc[3])


def test_normalize_case_trims_and_unifies_categories():
    df = pd.DataFrame({"city": ["casablanca", " CASABLANCA ", None]})

    report = apply_strategy_with_report(df, "normalize_case", "city")

    assert report.dataframe["city"].iloc[:2].tolist() == ["CASABLANCA", "CASABLANCA"]
    assert pd.isna(report.dataframe["city"].iloc[2])
    assert report.changed_count == 2
    assert report.message == "Normalize 2 text cells"
    assert df["city"].iloc[:2].tolist() == ["casablanca", " CASABLANCA "]
    assert pd.isna(df["city"].iloc[2])


def test_clean_file_replays_steps_deterministically_from_raw_file(tmp_path):
    path = tmp_path / "raw.csv"
    pd.DataFrame(
        {
            "amount": [10.0, None, 100.0],
            "city": [" casablanca ", "RABAT", "rabat"],
        }
    ).to_csv(path, index=False)
    steps = [
        {"strategy": "fill_median", "column": "amount", "params": {}},
        {"strategy": "cap_iqr", "column": "amount", "params": {}},
        {"strategy": "normalize_case", "column": "city", "params": {}},
    ]

    first = clean_file(str(path), steps)
    second = clean_file(str(path), steps)

    pd.testing.assert_frame_equal(first.dataframe, second.dataframe)
    assert first.logs == second.logs
    assert first.dataframe["city"].tolist() == ["CASABLANCA", "RABAT", "RABAT"]


def test_preview_is_fixed_seed_and_includes_before_and_after(tmp_path):
    path = tmp_path / "preview.csv"
    pd.DataFrame(
        {
            "city": ["casablanca", " RABAT ", "MARRAKECH", "tangier"],
            "value": [1, 2, 3, 4],
        }
    ).to_csv(path, index=False)
    steps = [{"strategy": "normalize_case", "column": "city", "params": {}}]

    first = preview_file(str(path), steps, sample_size=3, seed=7)
    second = preview_file(str(path), steps, sample_size=3, seed=7)

    assert first == second
    assert first["columns"] == ["city"]
    assert len(first["rows"]) == 3
    assert all(
        row["after"]["city"] == row["before"]["city"].strip().upper()
        for row in first["rows"]
    )


def _write_quality_sample(path):
    pd.DataFrame(
        {
            "amount": [1, 2, 3, 4, 5, 6, 7, 8, 100, 8],
            "city": [
                "casablanca",
                " CASABLANCA ",
                "rabat",
                "RABAT",
                "fes",
                " FES ",
                None,
                "TANGER",
                None,
                "TANGER",
            ],
            "date": [
                "2025-01-01",
                "02/01/2025",
                "2025-01-03",
                "04/01/2025",
                "2025-01-05",
                "06/01/2025",
                "2025-01-07",
                "08/01/2025",
                "2025-01-09",
                "08/01/2025",
            ],
            "empty": [None] * 10,
        }
    ).to_csv(path, index=False)


def _quality_sample_steps():
    return [
        {"strategy": "remove_duplicates", "column": None, "params": {"keep": "first"}},
        {"strategy": "cap_iqr", "column": "amount", "params": {}},
        {"strategy": "standardize_dates", "column": "date", "params": {}},
        {"strategy": "normalize_case", "column": "city", "params": {}},
    ]


def test_clean_apply_writes_new_file_inside_storage_and_improves_score(
    tmp_path, monkeypatch
):
    storage = tmp_path / "storage"
    raw_directory = storage / "raw"
    raw_directory.mkdir(parents=True)
    raw_path = raw_directory / "quality_sample.csv"
    _write_quality_sample(raw_path)
    original_bytes = raw_path.read_bytes()
    raw_dataframe, _ = read_file(str(raw_path))
    raw_score = quality_score(profile_dataframe(raw_dataframe))
    monkeypatch.setattr(clean_api, "STORAGE_DIR", storage)

    response = TestClient(app).post(
        "/clean/apply",
        json={"file_path": str(raw_path), "steps": _quality_sample_steps()},
    )

    assert response.status_code == 200, response.text
    body = response.json()
    output_path = Path(body["output_path"]).resolve()
    output_path.relative_to((storage / "cleaned").resolve())
    assert output_path.is_file()
    assert output_path != raw_path.resolve()
    assert raw_path.read_bytes() == original_bytes
    assert body["rows_before"] == 10
    assert body["rows_after"] == 9
    assert 60 <= raw_score <= 66
    assert 88 <= body["score"] <= 94
    assert body["score"] > raw_score


def test_clean_preview_returns_estimated_score(tmp_path, monkeypatch):
    storage = tmp_path / "storage"
    raw_directory = storage / "raw"
    raw_directory.mkdir(parents=True)
    raw_path = raw_directory / "quality_sample.csv"
    _write_quality_sample(raw_path)
    monkeypatch.setattr(clean_api, "STORAGE_DIR", storage)

    response = TestClient(app).post(
        "/clean/preview",
        json={
            "file_path": str(raw_path),
            "steps": _quality_sample_steps(),
            "sample_size": 3,
            "seed": 17,
        },
    )

    assert response.status_code == 200, response.text
    body = response.json()
    assert body["sample_size"] == 3
    assert body["seed"] == 17
    assert len(body["rows"]) == 3
    assert 88 <= body["score"] <= 94


def test_clean_endpoints_reject_paths_outside_storage(tmp_path, monkeypatch):
    storage = tmp_path / "storage"
    storage.mkdir()
    outside_path = tmp_path / "outside.csv"
    pd.DataFrame({"value": [1]}).to_csv(outside_path, index=False)
    monkeypatch.setattr(clean_api, "STORAGE_DIR", storage)

    response = TestClient(app).post(
        "/clean/apply",
        json={"file_path": str(outside_path), "steps": []},
    )

    assert response.status_code == 400
    assert "inside storage/" in response.json()["detail"]