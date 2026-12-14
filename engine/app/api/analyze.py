from fastapi import APIRouter, HTTPException, status

from engine.app.api.security import engine_api_key_documentation
from engine.app.core.file_io import read_file
from engine.app.schemas.analyze import AnalyzeRequest, AnalyzeResponse
from engine.app.services.analytics import analyze_dataframe
from engine.app.utils.errors import AppError


router = APIRouter(
    tags=["analytics"],
    dependencies=[engine_api_key_documentation],
)


@router.post(
    "/analyze",
    response_model=AnalyzeResponse,
    summary="Analyze a dataset",
    description=(
        "Calculate revenue, orders, average basket, return rate, monthly trends, "
        "category totals, and filter choices. Revenue uses Amount when mapped; "
        "otherwise it is Quantity multiplied by UnitPrice."
    ),
    responses={
        400: {"description": "The dataset or mapping could not be analyzed."},
        422: {"description": "The request does not match the endpoint contract."},
        401: {"description": "A valid X-API-Key header is required."},
    },
)
def analyze(request: AnalyzeRequest) -> AnalyzeResponse:
    try:
        frame, _ = read_file(request.file_path)
        return analyze_dataframe(frame, request).response
    except AppError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": exc.code, "message": exc.message},
        ) from exc
    except (OSError, ValueError, TypeError) as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": "INVALID_ANALYSIS_REQUEST", "message": str(exc)},
        ) from exc