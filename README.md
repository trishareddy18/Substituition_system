# Smart Class Substitution Management System

A full-stack, real-time web application that automates substitute teacher allocation whenever a faculty member is absent or suddenly unavailable—combining **ASP.NET Core MVC**, **ASP.NET Core Web API**, **Python FastAPI**, **MySQL**, and **SignalR**.

---

## 1. Project Overview & Problem Statement

### Problem Statement
In educational institutions, managing sudden or planned teacher absences manually via phone calls, spreadsheets, or notice boards causes delayed class coverage, overlapping teacher assignments, unnotified students, and zero audit trail.

### Objectives
- Automate detection of free, eligible teachers using the institution's centralized timetable.
- Guarantee race-condition-free substitute assignment via server-side **First Come First Serve (FCFS)** with MySQL row locking.
- Support **Planned Absence**, **Instant/Emergency Substitution**, and **Re-substitution** without mutating the recurring master timetable.
- Deliver instant real-time updates to teachers, students, and administrators via **SignalR**.
- Provide actionable operational analytics, audit history, and PDF/Excel reporting.

---

## 2. Key Features

- **Role-Based Portals**: Dedicated dashboards for **Admin**, **Teacher**, and **Student**.
- **Three Substitution Scenarios**: Planned Absence, Instant/Emergency Substitution, and Re-substitution.
- **Atomic FCFS Engine**: MySQL `SELECT ... FOR UPDATE` row locking with server-side UTC timestamps.
- **Centralized Timetable**: Master recurring schedule + `.xlsx`/`.csv` bulk import + non-destructive temporary date overlays.
- **Real-Time & Offline Notifications**: SignalR WebSocket push alerts + persisted MySQL notification inbox.
- **Automatic Fallback**: Background deadline monitor sends reminders, expands search, and escalates unassigned classes to Admin.
- **Advanced Analytics & Exports**: 10 real-time KPIs, 7 Chart.js charts, Teacher Operational Activity report, Audit History, and PDF/Excel exports.

---

## 3. Technology Stack

| Layer | Technology |
| :--- | :--- |
| **Frontend** | ASP.NET Core MVC (.NET 10), Razor Views, HTML5, CSS3, Bootstrap 5, Chart.js, SignalR JS |
| **Backend (.NET)** | C#, ASP.NET Core Web API, Entity Framework Core (Pomelo MySQL), ClosedXML, JWT Bearer, RateLimiter |
| **Substitution Engine** | Python 3.12, FastAPI, SQLAlchemy 2.0, PyMySQL, Pydantic, ReportLab |
| **Database** | MySQL 8.4+ (InnoDB) |
| **Real-Time** | ASP.NET Core SignalR |

---

## 4. System Architecture

```mermaid
flowchart TB
    Browser["Browser (Admin / Teacher / Student)<br/>Bootstrap 5 + Chart.js + SignalR JS"]
    MVC["ASP.NET Core MVC Frontend<br/>Port 5200"]
    API["ASP.NET Core Web API + SignalR Hub<br/>Port 5100"]
    PY["Python FastAPI Substitution & PDF Engine<br/>Port 8000"]
    DB[("MySQL 8.4+ Database<br/>15 InnoDB Tables<br/>Port 3306")]

    Browser <-->|"HTTP / Cookie Auth"| MVC
    Browser <-->|"SignalR WebSockets (JWT)"| API
    MVC -->|"REST + Bearer JWT"| API
    API -->|"EF Core + Transactions"| DB
    API -->|"REST + X-Internal-Api-Key"| PY
    PY -->|"SQLAlchemy + SELECT FOR UPDATE"| DB
```

For detailed module documentation, see [docs/architecture.md](docs/architecture.md).

---

## 5. Project Folder Structure

```
SmartClassSubstitution/
├── database/
│   ├── schema.sql                  # 15 normalized InnoDB tables
│   └── sample_data.sql             # 1 Admin, 10 Teachers, 50 Students, 5 Classes, 180 timetable rows
├── python_service/
│   ├── Dockerfile
│   ├── main.py
│   ├── security.py                 # X-Internal-Api-Key verification
│   ├── database/connection.py
│   ├── models/orm_models.py
│   ├── algorithms/fcfs.py          # Atomic FCFS with row locking
│   ├── services/                   # Availability, substitution, fallback
│   └── routers/                    # Engine API & ReportLab PDF export
├── backend/
│   ├── Dockerfile
│   ├── Program.cs                  # JWT, RateLimiter, CORS, HSTS, SignalR, /health
│   ├── Controllers/                # Auth, Admin, Timetable, Teacher, Student, Notification, Reports
│   ├── Services/                   # Analytics, PythonEngineClient, SignalRDispatch, Audit, RateLimit
│   ├── Hubs/NotificationHub.cs
│   ├── Data/AppDbContext.cs
│   └── Models/ & DTOs/
├── frontend/
│   ├── Dockerfile
│   ├── Program.cs                  # Cookie auth, secure cookies, HSTS
│   ├── Controllers/                # Account, Home, Admin, Teacher, Student
│   ├── Services/ApiClientService.cs
│   └── Views/
├── docs/                           # Detailed architecture, DB, FCFS, API, security, test & deploy guides
├── screenshots/                    # UI screenshot checklist & placeholders
├── scripts/start_local.sh
├── tests/test_suite.py             # 15 categorized pytest integration & security tests
├── docker-compose.yml
├── .env.example
└── README.md
```

---

## 6. Database Design Overview

MySQL serves as the single source of truth across **15 normalized InnoDB tables**:
`Users`, `Departments`, `Teachers`, `Classes`, `Students`, `Subjects`, `Teacher_Subjects`, `Timetables`, `Absence_Requests`, `Substitution_Requests`, `Substitution_Responses`, `Substitution_Assignments`, `Notifications`, `Substitution_History`, and `System_Settings`.
Temporary one-day substitutions are stored in `Substitution_Assignments` and overlaid on `Timetables` at query time—never overwriting the recurring master timetable. See [docs/database-design.md](docs/database-design.md).

---

## 7. Core Workflows & FCFS Algorithm

- **FCFS Allocation**: Locks the `Substitution_Requests` row (`SELECT ... FOR UPDATE`), verifies `PENDING` status and non-expiration using server-side UTC time, checks for teacher schedule/assignment overlaps, assigns the first processed teacher, marks all other pending responses `ALREADY_ASSIGNED`, and queues notifications. See [docs/fcfs-algorithm.md](docs/fcfs-algorithm.md).
- **Planned Absence**: Teacher selects a future date -> system identifies scheduled periods -> notifies all free eligible teachers simultaneously -> FCFS assigns -> students notified.
- **Instant/Emergency Substitution**: Prominent `REQUEST INSTANT SUBSTITUTION` action -> high-priority `URGENT` broadcast -> first responder wins, others receive *"Sorry! This class has already been assigned to another teacher."*
- **Re-substitution**: Assigned substitute requests replacement -> previous assignment marked `REPLACEMENT_REQUIRED` -> excludes both original absent teacher and previous substitute -> urgent FCFS re-allocation -> full reassignment history preserved.
- **Real-Time Notifications**: SignalR `NotificationHub` assigns users strictly to `user_{id}`, `role_{role}`, and (for students) `class_{classId}` groups from verified JWT claims.

---

## 8. Security Features

- **PBKDF2-HMAC-SHA256** password hashing (100,000 iterations).
- **JWT Bearer** validation with `ClockSkew = TimeSpan.Zero`, issuer/audience enforcement, and role-based authorization (`ADMIN`, `TEACHER`, `STUDENT`).
- **IDOR Prevention**: Students and teachers are strictly scoped to their own class/teacher IDs.
- **Brute-Force & Rate Limiting**: 5-attempt login lockout (`429 Too Many Requests`) + global IP rate limiter.
- **Internal Service Auth**: `X-Internal-Api-Key` (`hmac.compare_digest`) protecting Python FastAPI `/api/engine/*`.
- **Upload Security**: 5 MB limit, `.xlsx` `PK` magic-byte check, binary `.csv` rejection, and CSV formula sanitization.
- **Audit Logging**: Structured logging for logins, denials, admin operations, and substitutions (zero secrets logged). See [docs/security-report.md](docs/security-report.md).

---

## 9. Analytics & Reporting

- **Admin Dashboard**: 10 real-time KPIs (total, successful, pending, failed, planned, emergency, re-substitutions, unassigned, teachers absent today, avg acceptance time).
- **7 Chart.js Charts**: Daily, weekly, monthly, planned vs emergency, department-wise, teacher-wise, and success vs unsuccessful.
- **Exports**: Landscape A4 **PDF** (ReportLab) and multi-sheet **Excel `.xlsx`** (ClosedXML) with date presets and multi-dimensional filters.

---

## 10. Setup, Startup & Docker Deployment

See [docs/installation-guide.md](docs/installation-guide.md) and [docs/deployment-guide.md](docs/deployment-guide.md) for full details.

### Quick Start (Local)
```bash
cp .env.example .env
# Edit .env with strong credentials & secrets
mysql -h 127.0.0.1 -u root -p < database/schema.sql
mysql -h 127.0.0.1 -u root -p < database/sample_data.sql
chmod +x scripts/start_local.sh
./scripts/start_local.sh
```

### Quick Start (Docker Compose)
```bash
cp .env.example .env
docker compose up --build -d
```

---

## 11. Sample Login Credentials

| Role | Username | Password |
| :--- | :--- | :--- |
| **Admin** | `admin` | `Admin@123` |
| **Teacher (Mr. Kumar)** | `kumar` | `Teacher@123` |
| **Teacher (Mrs. Priya)** | `priya` | `Teacher@123` |
| **Teacher (Mr. Rahul)** | `rahul` | `Teacher@123` |
| **Student (CSE 5A)** | `student01` | `Student@123` |

---

## 12. Testing & Measured Performance

Run the categorized integration, concurrency, failure, and security suite:
```bash
python3 -m pytest -v -s tests/test_suite.py
```
- **Test Results**: 15 / 15 passed (including 2, 5, and 10 simultaneous teacher FCFS stress tests).
- **Measured Latencies**: Dashboard `14.94 ms`, Timetable `12.32 ms`, Availability `14.87 ms`, FCFS Acceptance `25.89 ms`, Notifications `12.05 ms`, Analytics `23.76 ms`. See [docs/testing-report.md](docs/testing-report.md).

---

## 13. Troubleshooting & Future Enhancements

- **Troubleshooting**: Ensure `.env` is sourced (`JWT_SECRET_KEY` >= 32 chars), MySQL is running on `3306`, Python FastAPI is on `8000` with matching `INTERNAL_API_KEY`, and `ALLOWED_ORIGINS` includes the MVC origin (`http://localhost:5200`).
- **Future Enhancements**: Email/SMS gateway integration, mobile push notifications, automated semester timetable conflict solver, and multi-campus tenancy.
