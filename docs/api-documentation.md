# API Documentation

Base URL: `http://127.0.0.1:5100` (Swagger UI in Development: `/swagger`).

## Authentication
- `POST /api/auth/login` — Authenticate and receive JWT (`role`, `teacherId`, `studentId`, `classId`).
- `GET /api/auth/me` — Return current authenticated user claims.

## Admin (`/api/admin/*`, Role: `ADMIN`)
- `GET /api/admin/dashboard-stats` — 10 real-time KPIs + recent requests.
- `GET/POST/PUT/DELETE /api/admin/teachers`
- `GET/POST/DELETE /api/admin/students`
- `GET/POST/DELETE /api/admin/departments`, `/classes`, `/subjects`
- `GET /api/admin/availability?date=YYYY-MM-DD&periodNumber=1`
- `GET /api/admin/absences`, `/substitution-requests`, `/history`, `/notifications`
- `POST /api/admin/substitution-requests/{id}/manual-assign` — Manual assignment or override.
- `GET/PUT /api/admin/settings`

## Reports & Analytics (`/api/reports/*`, Role: `ADMIN`)
- `GET /api/reports/analytics` — KPIs, 7 charts, operational insights, filtered records.
- `GET /api/reports/teacher-activity` — Non-evaluative teacher operational activity metrics.
- `GET /api/reports/history` — Searchable, sortable, filterable audit history.
- `GET /api/reports/export/excel` — Multi-sheet `.xlsx` download.
- `GET /api/reports/export/pdf` — Formatted landscape A4 `.pdf` download.

## Timetable (`/api/timetable/*`)
- `GET /api/timetable` — Role-scoped (Students see only own class; Teachers see only own schedule).
- `POST/PUT/DELETE /api/timetable` — Admin CRUD.
- `POST /api/timetable/upload` — Admin `.csv`/`.xlsx` import (5 MB max).

## Teacher (`/api/teacher/*`, Role: `TEACHER`)
- `GET /api/teacher/dashboard`, `/history`
- `POST /api/teacher/planned-absence`, `/emergency-substitution`, `/resubstitution`
- `POST /api/teacher/requests/{requestId}/accept`, `/reject`

## Student (`/api/student/*`, Role: `STUDENT`)
- `GET /api/student/dashboard`, `/weekly-timetable`

## Notifications & SignalR
- `GET /api/notification`, `POST /api/notification/{id}/read`, `POST /api/notification/read-all`
- SignalR Hub: `/hubs/notifications` (JWT via `access_token` query parameter).
