import pandas as pd
import pytest
from fastapi.testclient import TestClient

from engine.app import config
from engine.app.main import app
from engine.app.schemas.analyze import AnalyzeRequest
from engine.app.services.analytics import analyze_dataframe


def _sample_frame():
    return pd.DataFrame(
        [
            {
                "date": "2025-01-03",
                "amount": "10",
                "order": "A",
                "category": "Books",
                "region": "Rabat",
                "returned": "No",
            },
            {
                "date": "2025-01-20",
                "amount": "30",
                "order": "B",
                "category": "Electronics",
                "region": "Casablanca",
                "returned": "Returned",
            },
            {
                "date": "2025-02-02",
                "amount": "20",
                "order": "C",
                "category": "Books",
                "region": "Rabat",
                "returned": "No",
            },
        ]
    )


MAPPING = {
    "date": "Date",
    "amount": "Amount",
    "order": "OrderId",
    "category": "Category",
    "region": "Region",
    "returned": "ReturnStatus",
}


def test_analyze_calculates_kpis_monthly_trends_filters_and_delta_units():
    request = AnalyzeRequest(file_path="unused.csv", mapping=MAPPING)

    result = analyze_dataframe(_sample_frame(), request).response

    assert result.current_period == "2025-02"
    assert result.previous_period == "2025-01"
    assert result.kpis.revenue == 60
    assert result.kpis.orders == 3
    assert result.kpis.avg_basket == 20
    assert result.kpis.return_rate == pytest.approx(33.33)
    assert result.kpis.revenue_delta_pct == -50
    assert result.kpis.orders_delta_pct == -50
    assert result.kpis.avg_basket_delta_pct == 0
    assert result.kpis.return_rate_delta_pct == -50
    assert [(item.period, item.value) for item in result.monthly] == [
        ("2025-01", 40),
        ("2025-02", 20),
    ]
    assert result.categories == ["Books", "Electronics"]
    assert result.regions == ["Casablanca", "Rabat"]


def test_analyze_filters_date_category_and_region():
    request = AnalyzeRequest(
        file_path="unused.csv",
        mapping=MAPPING,
        filters={"from": "2025-01-10", "to": "2025-02-28", "region": "Rabat"},
    )

    result = analyze_dataframe(_sample_frame(), request).response

    assert result.kpis.revenue == 20
    assert result.kpis.orders == 1
    assert [item.category for item in result.by_category] == ["Books"]


def test_analyze_uses_quantity_times_unit_price_when_amount_is_not_mapped():
    frame = pd.DataFrame(
        {
            "date": ["2025-01-01", "2025-01-02"],
            "quantity": ["2", "3"],
            "unit_price": ["10,5", "4"],
        }
    )
    request = AnalyzeRequest(
        file_path="unused.csv",
        mapping={"date": "Date", "quantity": "Quantity", "unit_price": "UnitPrice"},
        one_row_per_order=True,
    )

    result = analyze_dataframe(frame, request).response

    assert result.kpis.revenue == 33
    assert result.kpis.orders == 2
    assert result.kpis.avg_basket == 16.5
    assert result.kpis.return_rate is None


def test_analyze_explains_unavailable_order_metrics():
    request = AnalyzeRequest(
        file_path="unused.csv",
        mapping={"date": "Date", "amount": "Amount"},
    )

    result = analyze_dataframe(_sample_frame(), request).response

    assert result.kpis.orders is None
    assert result.kpis.avg_basket is None
    assert result.kpis.return_rate is None
    assert "orders" in result.kpis.unavailable_reasons


def test_analyze_rejects_missing_required_mapping():
    request = AnalyzeRequest(file_path="unused.csv", mapping={"amount": "Amount"})

    with pytest.raises(ValueError, match="Date column is required"):
        analyze_dataframe(_sample_frame(), request)


def test_analyze_endpoint_returns_the_documented_contract(tmp_path):
    path = tmp_path / "sales.csv"
    _sample_frame().to_csv(path, index=False)
    client = TestClient(app)

    response = client.post(
        "/analyze",
        json={"file_path": str(path), "mapping": MAPPING},
    )

    assert response.status_code == 200
    assert response.json()["kpis"]["revenue"] == 60
    assert response.json()["monthly"][0] == {"period": "2025-01", "value": 40}


def test_configured_api_key_protects_endpoints_but_leaves_docs_and_health_open(
    monkeypatch, tmp_path
):
    monkeypatch.setattr(config, "ENGINE_API_KEY", "test-secret")
    client = TestClient(app)
    path = tmp_path / "sales.csv"
    _sample_frame().to_csv(path, index=False)

    assert client.get("/health").status_code == 200
    assert client.get("/openapi.json").status_code == 200
    assert client.post(
        "/analyze",
        json={"file_path": str(path), "mapping": MAPPING},
    ).status_code == 401
    assert client.post(
        "/analyze",
        json={"file_path": str(path), "mapping": MAPPING},
        headers={"X-API-Key": "test-secret"},
    ).status_code == 200