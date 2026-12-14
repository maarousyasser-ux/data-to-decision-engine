from fastapi import APIRouter, HTTPException, status

from engine.app.api.security import engine_api_key_documentation
from engine.app.core.file_io import read_file
from engine.app.schemas.profile import ProfileRequest
from engine.app.services.profiler import profile_dataframe
from engine.app.core.quality_score import quality_score
from engine.app.config import get_quality_weights
from engine.app.utils.errors import AppError

router = APIRouter(
    prefix="/profile",
    tags=["profiling"],
    dependencies=[engine_api_key_documentation],
    responses={401: {"description": "A valid X-API-Key header is required."}},
)


@router.post(
    "",
    status_code=status.HTTP_200_OK,
    summary="Profile a dataset",
    description=(
        "Read a CSV or XLSX file and return column types, missing values, "
        "duplicates, issues, and the weighted data-quality score."
    ),
    responses={
        200: {
            "description": "Column profiling table, details, and quality score",
            "content": {
                "application/json": {
                    "example": {
                        "row_count": 50000,
                        "column_count": 4,
                        "duplicate_count": 2,
                        "quality_score": 91.2,
                        "quality_weights": {
                            "missing": 27,
                            "duplicates": 25,
                            "outliers": 24,
                            "format": 24,
                        },
                    }
                }
            },
        },
        400: {"description": "The input file could not be read."},
        422: {"description": "One or more requested columns do not exist."},
        401: {"description": "A valid X-API-Key header is required."},
    },
)
def profile_file(request: ProfileRequest) -> dict:
    try:
        df, file_meta = read_file(request.file_path)
        if request.options.columns:
            missing = [name for name in request.options.columns if name not in df.columns]
            if missing:
                raise HTTPException(
                    status_code=status.HTTP_422_UNPROCESSABLE_ENTITY,
                    detail=f"Unknown columns: {', '.join(missing)}",
                )
            df = df.loc[:, request.options.columns]

        result = profile_dataframe(df)
        quality_weights = get_quality_weights()
        result["quality_score"] = quality_score(result, quality_weights)
        result["quality_weights"] = quality_weights
        for profile in result["column_profiles_list"]:
            mask = profile.get("outlier_mask")
            if mask is not None:
                if request.options.include_masks:
                    profile["outlier_mask"] = mask.tolist()
                else:
                    profile.pop("outlier_mask", None)

        result["file"] = file_meta
        result["options"] = request.options.model_dump()
        return result
    except HTTPException:
        raise
    except AppError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": exc.code, "message": exc.message},
        ) from exc
    except (OSError, ValueError) as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": "INVALID_REQUEST", "message": str(exc)},
        ) from exc