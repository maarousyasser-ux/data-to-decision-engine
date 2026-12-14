import hmac

from fastapi import FastAPI
from fastapi import Request
from fastapi.responses import JSONResponse

from engine.app.api.analyze import router as analyze_router
from engine.app.api.clean import router as clean_router
from engine.app.api.health import router as health_router
from engine.app.api.insights import router as insights_router
from engine.app.api.profile import router as profile_router
from engine.app import config

app = FastAPI(
    title="Data-to-Decision Engine",
    version="1.0.0",
)

app.include_router(profile_router)
app.include_router(clean_router)
app.include_router(analyze_router)
app.include_router(insights_router)
app.include_router(health_router)


@app.middleware("http")
async def require_engine_api_key(request: Request, call_next):
    expected_key = config.ENGINE_API_KEY
    public_paths = {
        "/health",
        "/openapi.json",
        "/docs",
        "/docs/oauth2-redirect",
        "/redoc",
    }
    if expected_key and request.url.path not in public_paths:
        supplied_key = request.headers.get("X-API-Key", "")
        if not hmac.compare_digest(supplied_key, expected_key):
            return JSONResponse(
                status_code=401,
                content={
                    "detail": {
                        "code": "UNAUTHORIZED",
                        "message": "A valid X-API-Key header is required.",
                    }
                },
            )
    return await call_next(request)