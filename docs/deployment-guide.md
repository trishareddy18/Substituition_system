# Production Deployment Guide

## Environment Variables
Copy `.env.example` to `.env` and configure:
- `ASPNETCORE_ENVIRONMENT=Production`
- `MYSQL_ROOT_PASSWORD`, `MYSQL_USER`, `MYSQL_PASSWORD`, `MYSQL_DATABASE`
- `DB_CONNECTION_STRING` & `DATABASE_URL`
- `JWT_SECRET_KEY` (at least 32 random characters)
- `INTERNAL_API_KEY` (strong random shared secret)
- `ALLOWED_ORIGINS` & `PUBLIC_API_BASE_URL`

## Docker Compose Deployment
```bash
docker compose up --build -d
```
- **MySQL (`3306`)**: Persistent `mysql_data` volume; initializes `schema.sql` and `sample_data.sql` automatically on first run.
- **Python FastAPI (`8000`)**: Internal-only (`expose: 8000`), depends on healthy MySQL.
- **ASP.NET Core API (`5100`)**: Depends on healthy MySQL and Python; exposes REST API and SignalR `/hubs/notifications`.
- **ASP.NET Core MVC (`5200`)**: Depends on healthy Backend API.

## TLS / Reverse Proxy
Terminate HTTPS at Nginx/Caddy in front of ports `5100` and `5200`, enable WebSocket upgrade headers (`Upgrade`, `Connection`) for `/hubs/notifications`, and set `ENABLE_HTTPS=true` on the frontend for `Secure` cookies.

## Health Checks
- `GET /health` on Backend API (`5100`) checks MySQL (`CanConnectAsync`) and Python FastAPI (`/health`).
- `GET /health/live` on Backend API (`5100`) and `GET /health` on MVC (`5200`) and Python (`8000`).
