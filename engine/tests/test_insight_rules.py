import pandas as pd
from fastapi.testclient import TestClient

from engine.app.main import app
from engine.app.schemas.analyze import AnalyzeRequest
from engine.app.schemas.insights import InsightsRequest
from engine.app.services.analytics import analyze_dataframe
from engine.app.services.insight_engine import generate_insights
from engine.scripts.generate_test_data import generate_sales_data


MAPPING = {
    "order_date": "Date",
    "amount": "Amount",
    "order_id": "OrderId",
    "category": "Category",
    "region": "Region",
    "returned": "ReturnStatus",
    "unit_price": "UnitPrice",
}


def test_all_five_rules_detect_the_planted_patterns():
    frame, _ = generate_sales_data(seed=42)
    analysis_request = AnalyzeRequest(
        file_path="unused.csv",
        mapping=MAPPING,
        one_row_per_order=False,
    )
    context = analyze_dataframe(frame, analysis_request)
    request = InsightsRequest(
        file_path="unused.csv",
        mapping=MAPPING,
        rules=[
            {"rule_key": "returns_rising", "threshold": 3},
            {"rule_key": "price_spikes", "threshold": 1.5},
            {"rule_key": "revenue_concentration", "threshold": 39},
            {"rule_key": "basket_decline", "threshold": 0},
            {"rule_key": "seasonal_peak", "threshold": 1.6},
        ],
    )

    response = generate_insights(context, request)
    by_key = {insight.rule_key: insight for insight in response.insights}

    assert set(by_key) == {
        "returns_rising",
        "price_spikes",
        "revenue_concentration",
        "basket_decline",
        "seasonal_peak",
    }
    assert all(item.evaluation_status == "Evaluated" for item in by_key.values())
    assert "Fashion" in by_key["returns_rising"].title
    assert "27 transaction" in by_key["price_spikes"].title
    assert "Electronics" in by_key["revenue_concentration"].title
    assert "down" in by_key["basket_decline"].title
    assert "November" in by_key["seasonal_peak"].title


def test_insufficient_data_is_explicit_and_disabled_rules_are_omitted():
    frame = pd.DataFrame(
        {"date": ["2025-01-01", "2025-02-01"], "amount": [10, 20]}
    )
    context = analyze_dataframe(
        frame,
        AnalyzeRequest(
            file_path="unused.csv",
            mapping={"date": "Date", "amount": "Amount"},
        ),
    )
    response = generate_insights(
        context,
        InsightsRequest(
            file_path="unused.csv",
            mapping={"date": "Date", "amount": "Amount"},
            rules=[{"rule_key": "seasonal_peak", "enabled": False}],
        ),
    )
    by_key = {insight.rule_key: insight for insight in response.insights}

    assert len(by_key) == 4
    assert all(item.evaluation_status == "NotEvaluated" for item in by_key.values())
    assert all(item.not_evaluated_reason for item in by_key.values())
    assert "seasonal_peak" not in by_key


def test_insights_endpoint_accepts_the_python_contract(tmp_path):
    path = tmp_path / "sales.csv"
    pd.DataFrame(
        {"date": ["2025-01-01", "2025-02-01"], "amount": [10, 20]}
    ).to_csv(path, index=False)
    client = TestClient(app)

    response = client.post(
        "/insights",
        json={
            "file_path": str(path),
            "mapping": {"date": "Date", "amount": "Amount"},
        },
    )

    assert response.status_code == 200
    assert len(response.json()["insights"]) == 5
    assert all(
        item["evaluation_status"] == "NotEvaluated"
        for item in response.json()["insights"]
    )