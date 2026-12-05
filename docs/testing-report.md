# Testing & Performance Report

Automated test suite: `tests/test_suite.py` (`python3 -m pytest -v -s tests/test_suite.py`).

## Test Coverage (15 / 15 Passed)
- **Authentication**: Admin, Teacher, Student JWT + MVC Cookie login/logout; 5-attempt brute-force lockout (`429`).
- **Authorization & Security**: Role boundaries (`403`), Teacher & Student IDOR blocking (`403`), invalid/expired JWT (`401`), unauthorized SignalR negotiate (`401`), SQL injection neutralization, unauthorized Python internal API calls (`401`), unauthorized manual assign (`403`).
- **Admin & Timetable**: CRUD endpoints, invalid `.exe`/`.xlsx`/binary `.csv` upload rejection (`400`).
- **Planned Absence & Availability**: Free teacher detection, 4-period request generation, duplicate absence rejection.
- **FCFS Concurrency Stress**: 2, 5, and 10 simultaneous acceptance requests -> exactly 1 winner, all others rejected; acceptance after expiration -> `EXPIRED`.
- **Emergency & Re-substitution**: Re-substitution excludes original & previous substitute; Admin override verified.
- **Data Integrity & Notifications**: Read/unread persistence, recurring master timetable untouched, zero duplicate active assignments, zero teacher overlaps.
- **Analytics & Exports**: Dashboard KPIs verified against direct MySQL queries; valid `.xlsx` and `.pdf` downloads.
- **Failure Scenarios**: Python engine down -> `503` safe JSON; Web API down -> graceful MVC error message.

## Measured Latencies
| Operation | Measured Time |
| :--- | :--- |
| Admin Dashboard Stats | `14.94 ms` |
| Timetable Retrieval | `12.32 ms` |
| Teacher Availability | `14.87 ms` |
| FCFS Assignment | `25.89 ms` |
| Notifications Fetch | `12.05 ms` |
| Analytics Report | `23.76 ms` |
