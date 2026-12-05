import logging
from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse
from routers.substitution import router as substitution_router
from routers.reports_pdf import router as reports_pdf_router

logger = logging.getLogger("python_substitution_engine")

app = FastAPI(
    title="Smart Class Substitution Engine (Python FastAPI)",
    description="Protected internal substitution & FCFS engine.",
    version="1.0.0",
)


@app.exception_handler(Exception)
async def global_exception_handler(request: Request, exc: Exception):
    logger.exception("Unhandled error in Python engine on %s %s", request.method, request.url.path)
    return JSONResponse(status_code=500, content={"detail": "Internal engine error."})


app.include_router(substitution_router)
app.include_router(reports_pdf_router)


@app.get("/health")
def health_check():
    return {"status": "healthy", "service": "python_substitution_engine"}
