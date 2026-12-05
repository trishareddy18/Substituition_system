# Security Audit & Hardening Report

## Implemented Controls
1. **Password Security**: PBKDF2-HMAC-SHA256 (`100,000` iterations, salted) with constant-time comparison (`FixedTimeEquals`).
2. **JWT Hardening**: `ClockSkew = TimeSpan.Zero`, `RequireExpirationTime = true`, `ValidateIssuer = true`, `ValidateAudience = true`, 32+ char signing key via `JWT_SECRET_KEY`.
3. **Brute-Force & Rate Limiting**: 5-attempt login lockout per `(IP, username)` returning `429 Too Many Requests`, plus global IP rate limiter (`180 req/min`).
4. **Role-Based Access & IDOR Prevention**: Strict `[Authorize(Roles = ...)]` on Admin/Reports/Teacher/Student controllers, plus claim-based scoping in `TimetableController.GetTimetable`.
5. **SignalR Security**: `[Authorize]` hub aborts connections without valid `userId`/`role` claims; group memberships (`user_*`, `role_*`, `class_*`) derived solely from verified JWT claims.
6. **Python Internal Auth**: All `/api/engine/*` endpoints require `X-Internal-Api-Key` verified with `hmac.compare_digest`.
7. **File Upload Security**: 5 MB size cap, `.xlsx` `PK` magic-byte check, binary `.csv` rejection, 2,000-row cap, CSV formula prefix sanitization (`=`, `+`, `-`, `@`).
8. **Secret Management & Audit Logging**: Zero hardcoded secrets in config; `SecurityAuditLogger` logs logins, denials, admin operations, and substitutions without logging passwords or tokens.
