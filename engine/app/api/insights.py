from fastapi import APIRouter, HTTPException, status

from engine.app.api.security import engine_api_key_documentation
from engine.app.core.file_io import read_file
from engine.app.schemas.analyze import AnalyzeRequest
from engine.app.schemas.insights import InsightsRequest, InsightsResponse
from engine.app.services.analytics import analyze_dataframe
from engine.app.services.insight_engine import generate_insights
from engine.app.utils.errors import AppError


router = APIRouter(
    tags=["insights"],
    dependencies=[engine_api_key_documentation],
)


@router.post(
    "/insights",
    response_model=InsightsResponse,
    summary="Evaluate business insight rules",
    description=(
        "Evaluate return trends, price spikes, revenue concentration, basket "
        "decline, and seasonal peaks. Enabled rules without sufficient input "
        "are returned with evaluation_status=NotEvaluated and a reason."
    ),
    responses={
        400: {"description": "The dataset, mapping, or rule configuration is invalid."},
        422: {"description": "The request does not match the endpoint contract."},
        401: {"description": "A valid X-API-Key header is required."},
    },
)
def insights(request: InsightsRequest) -> InsightsResponse:
    try:
        frame, _ = read_file(request.file_path)
        analysis_request = {
            "file_path": request.file_path,
            "mapping": request.mapping,
            "one_row_per_order": request.one_row_per_order,
        }
        context = analyze_dataframe(frame, AnalyzeRequest(**analysis_request))
        return generate_insights(context, request)
    except AppError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": exc.code, "message": exc.message},
        ) from exc
    except (OSError, ValueError, TypeError) as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": "INVALID_INSIGHTS_REQUEST", "message": str(exc)},
        ) from exc