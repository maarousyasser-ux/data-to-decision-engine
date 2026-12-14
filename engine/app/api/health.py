from fastapi import APIRouter


router = APIRouter(tags=["health"])


@router.get(
    "/health",
    summary="Check engine health",
    description="Return a simple readiness response from the Python engine.",
)
def health() -> dict[str, str]:
    return {"status": "ok"}