import hmac
import os
from fastapi import Header, HTTPException, status


def verify_internal_api_key(x_internal_api_key: str | None = Header(default=None)):
    expected = os.getenv("INTERNAL_API_KEY")
    if not expected:
        raise HTTPException(
            status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
            detail="Internal service authentication is not configured.",
        )
    if not x_internal_api_key or not hmac.compare_digest(x_internal_api_key, expected):
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Unauthorized internal service request.",
        )
