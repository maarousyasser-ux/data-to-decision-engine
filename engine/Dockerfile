FROM python:3.11-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1 \
    PYTHONPATH=/app \
    STORAGE_DIR=/app/storage

WORKDIR /app

COPY engine/requirements.txt /app/engine/requirements.txt
RUN pip install --no-cache-dir --requirement /app/engine/requirements.txt

COPY engine/app /app/engine/app

RUN mkdir -p /app/storage/raw /app/storage/cleaned /app/storage/reports /app/storage/temp \
    && chown -R 1654:1654 /app/storage

# Match the web container's unprivileged "app" user so either container can
# initialize and write to the shared storage volume.
USER 1654:1654

EXPOSE 8000

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
    CMD python -c "from urllib.request import urlopen; urlopen('http://127.0.0.1:8000/health', timeout=2)"

CMD ["uvicorn", "engine.app.main:app", "--host", "0.0.0.0", "--port", "8000"]