from pathlib import Path
from uuid import uuid4

import pandas as pd
from fastapi import APIRouter, HTTPException, status

from engine.app.api.security import engine_api_key_documentation
from engine.app.config import STORAGE_DIR, get_quality_weights
from engine.app.core.file_io import read_file
from engine.app.core.quality_score import quality_score
from engine.app.schemas.clean import (
    CleanApplyRequest,
    CleanApplyResponse,
    CleanPreviewRequest,
    CleanPreviewResponse,
)
from engine.app.services.cleaner import clean_file, preview_dataframe
from engine.app.services.profiler import profile_dataframe
from engine.app.utils.errors import AppError

router = APIRouter(
    prefix="/clean",
    tags=["cleaning"],
    dependencies=[engine_api_key_documentation],
    responses={401: {"description": "A valid X-API-Key header is required."}},
)


def _resolve_storage_path(file_path: str) -> Path:
    storage_root = STORAGE_DIR.resolve()
    candidate = Path(file_path)
    if not candidate.is_absolute():
        candidate = storage_root / candidate

    resolved = candidate.resolve()
    try:
        resolved.relative_to(storage_root)
    except ValueError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail="file_path must resolve inside storage/",
        ) from exc
    return resolved


def _steps_payload(request_steps: list) -> list[dict]:
    return [step.model_dump() for step in request_steps]


def _score(df: pd.DataFrame) -> float:
    weights = get_quality_weights()
    return quality_score(profile_dataframe(df), weights)


@router.post(
    "/preview",
    response_model=CleanPreviewResponse,
    summary="Preview cleaning steps",
    description=(
        "Replay the active steps from the raw file and return a reproducible "
        "sample with before/after rows, change logs, and projected quality."
    ),
)
def preview_cleaning(request: CleanPreviewRequest) -> dict:
    try:
        source_path = _resolve_storage_path(request.file_path)
        raw_dataframe, _ = read_file(str(source_path))
        steps = _steps_payload(request.steps)
        preview, replay = preview_dataframe(
            raw_dataframe,
            steps,
            sample_size=request.sample_size,
            seed=request.seed,
        )
        return {
            "rows": preview["rows"],
            "sample_size": preview["sample_size"],
            "seed": preview["seed"],
            "columns": preview["columns"],
            "score": _score(replay.dataframe),
            "logs": replay.logs,
        }
    except HTTPException:
        raise
    except AppError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": exc.code, "message": exc.message},
        ) from exc
    except (OSError, ValueError, TypeError) as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": "INVALID_CLEANING_REQUEST", "message": str(exc)},
        ) from exc


@router.post(
    "/apply",
    response_model=CleanApplyResponse,
    summary="Apply cleaning steps",
    description=(
        "Replay active steps from the raw file, save a new CSV inside "
        "storage/cleaned, and return row counts, logs, and the new score."
    ),
)
def apply_cleaning(request: CleanApplyRequest) -> dict:
    try:
        source_path = _resolve_storage_path(request.file_path)
        result = clean_file(str(source_path), _steps_payload(request.steps))

        storage_root = STORAGE_DIR.resolve()
        cleaned_directory = storage_root / "cleaned"
        cleaned_directory.mkdir(parents=True, exist_ok=True)
        cleaned_directory = cleaned_directory.resolve()
        try:
            cleaned_directory.relative_to(storage_root)
        except ValueError as exc:
            raise HTTPException(
                status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
                detail="Configured cleaned storage directory must remain inside storage/",
            ) from exc

        output_path = cleaned_directory / f"cleaned_{uuid4().hex}.csv"
        with output_path.open("x", encoding="utf-8", newline="") as output_file:
            result.dataframe.to_csv(output_file, index=False)

        return {
            "output_path": str(output_path),
            "rows_before": result.rows_before,
            "rows_after": len(result.dataframe),
            "score": _score(result.dataframe),
            "logs": result.logs,
        }
    except HTTPException:
        raise
    except AppError as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": exc.code, "message": exc.message},
        ) from exc
    except (OSError, ValueError, TypeError) as exc:
        raise HTTPException(
            status_code=status.HTTP_400_BAD_REQUEST,
            detail={"code": "INVALID_CLEANING_REQUEST", "message": str(exc)},
        ) from exc