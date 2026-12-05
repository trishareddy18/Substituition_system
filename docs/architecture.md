# System Architecture

The Smart Class Substitution Management System uses a decoupled 4-tier architecture:

1. **ASP.NET Core MVC Frontend (`frontend/`, Port 5200)**:
   - Renders role-specific Bootstrap 5 Razor Views (`Admin`, `Teacher`, `Student`).
   - Authenticates via Cookie Authentication storing the API-issued JWT as a claim.
   - Connects to the Web API SignalR hub (`/hubs/notifications`) in the browser for real-time toast alerts and live timetable refreshes.

2. **ASP.NET Core Web API (`backend/`, Port 5100)**:
   - Handles JWT authentication, brute-force rate limiting, role-based authorization, IDOR protection, Excel/CSV timetable import (ClosedXML), analytics aggregation, and SignalR broadcasting (`NotificationHub`).
   - Runs `FallbackMonitorService` every 30 seconds to check expired substitution requests and trigger reminders/admin escalation.

3. **Python FastAPI Engine (`python_service/`, Port 8000)**:
   - Executes teacher availability detection, planned absence processing, instant emergency substitution, re-substitution, atomic FCFS allocation, and ReportLab PDF export.
   - Protected by `X-Internal-Api-Key` (`hmac.compare_digest`).

4. **MySQL 8.4+ Database (`database/`, Port 3306)**:
   - Single source of truth shared by `.NET` (EF Core / Pomelo) and `Python` (SQLAlchemy / PyMySQL) using InnoDB row-level transactions.
