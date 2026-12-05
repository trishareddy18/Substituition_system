# Installation Guide

## Prerequisites
- .NET 10 SDK
- Python 3.12+
- MySQL 8.4+

## Steps
1. **Configure Environment**:
   ```bash
   cp .env.example .env
   ```
   Set `DB_CONNECTION_STRING`, `DATABASE_URL`, `JWT_SECRET_KEY` (>= 32 chars), `INTERNAL_API_KEY`, and `ALLOWED_ORIGINS`.

2. **Initialize MySQL**:
   ```bash
   mysql -h 127.0.0.1 -u root -p < database/schema.sql
   mysql -h 127.0.0.1 -u root -p < database/sample_data.sql
   ```

3. **Install Dependencies & Build**:
   ```bash
   cd python_service && pip install -r requirements.txt
   cd ../backend && dotnet restore && dotnet build
   cd ../frontend && dotnet restore && dotnet build
   ```

4. **Start Services** (in order: MySQL -> Python FastAPI `:8000` -> .NET API `:5100` -> .NET MVC `:5200`):
   ```bash
   ./scripts/start_local.sh
   ```
