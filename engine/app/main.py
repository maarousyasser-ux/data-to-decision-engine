from fastapi import FastAPI

from engine.app.api.clean import router as clean_router
from engine.app.api.profile import router as profile_router

app = FastAPI(
    title="Data-to-Decision Engine",
    version="1.0.0",
)

app.include_router(profile_router)
app.include_router(clean_router)


@app.get("/health")
def health() -> dict[str, str]:
    return {"status": "ok"}