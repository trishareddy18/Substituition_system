#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="$ROOT_DIR/.env"

if [[ ! -f "$ENV_FILE" ]]; then
  echo "ERROR: $ENV_FILE not found. Copy .env.example to .env and configure your secrets first."
  exit 1
fi

set -a
source "$ENV_FILE"
set +a

echo "1. Checking MySQL on 127.0.0.1:3306..."
if ! mysql -h 127.0.0.1 -P 3306 -u "${MYSQL_USER:-root}" ${MYSQL_PASSWORD:+-p"$MYSQL_PASSWORD"} -e "SELECT 1;" >/dev/null 2>&1; then
  echo "ERROR: MySQL is not reachable on 127.0.0.1:3306. Please start MySQL first."
  exit 1
fi

PIDS=()
cleanup() {
  echo "Shutting down services..."
  for pid in "${PIDS[@]:-}"; do
    kill "$pid" 2>/dev/null || true
  done
}
trap cleanup EXIT INT TERM

echo "2. Starting Python FastAPI Engine on http://127.0.0.1:8000..."
(cd "$ROOT_DIR/python_service" && python3 -m uvicorn main:app --host 127.0.0.1 --port 8000) &
PIDS+=($!)
sleep 2

echo "3. Starting ASP.NET Core Web API on http://127.0.0.1:5100..."
(cd "$ROOT_DIR/backend" && dotnet run --urls "http://127.0.0.1:5100") &
PIDS+=($!)
sleep 3

echo "4. Starting ASP.NET Core MVC Frontend on http://127.0.0.1:5200..."
(cd "$ROOT_DIR/frontend" && dotnet run --urls "http://127.0.0.1:5200") &
PIDS+=($!)

echo "All services started. Open http://127.0.0.1:5200 in your browser. Press Ctrl+C to stop."
wait
