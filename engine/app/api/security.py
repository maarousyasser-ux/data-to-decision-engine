from fastapi import Depends
from fastapi.security import APIKeyHeader


engine_api_key_header = APIKeyHeader(
    name="X-API-Key",
    scheme_name="ApiKeyAuth",
    auto_error=False,
)
engine_api_key_documentation = Depends(engine_api_key_header)
