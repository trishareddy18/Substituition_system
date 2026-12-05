# Database Design

The centralized MySQL database (`smart_substitution_db`) contains **15 normalized InnoDB tables** defined in `database/schema.sql`:

1. `Users` — Accounts (`ADMIN`, `TEACHER`, `STUDENT`), PBKDF2-HMAC-SHA256 password hashes, active flag.
2. `Departments` — Academic departments (`CSE`, `ECE`, `IT`).
3. `Teachers` — Teacher profiles, `employee_code`, `max_daily_substitutions`.
4. `Classes` — Class/section definitions (`CSE 5A`, `CSE 5B`, etc.) and `default_room`.
5. `Students` — Student profiles linked to `Users`, `Classes`, and `Departments`.
6. `Subjects` — Subject codes and names.
7. `Teacher_Subjects` — Optional subject eligibility mapping.
8. `Timetables` — Recurring weekly master timetable (`day_of_week`, `period_number`, `start_time`, `end_time`, `classroom`). Never overwritten by temporary substitutions.
9. `Absence_Requests` — Planned and emergency teacher absence records.
10. `Substitution_Requests` — One row per class period requiring a substitute (`PENDING`, `ASSIGNED`, `REPLACEMENT_REQUIRED`, `UNASSIGNED`, `CANCELLED`).
11. `Substitution_Responses` — Per-teacher invitation and response tracking (`PENDING`, `ACCEPTED`, `REJECTED`, `EXPIRED`, `ALREADY_ASSIGNED`).
12. `Substitution_Assignments` — Active temporary date-specific substitute overlay.
13. `Notifications` — Persisted notifications for offline and real-time delivery.
14. `Substitution_History` — Complete immutable audit trail of all substitution and re-substitution events.
15. `System_Settings` — Configurable `response_deadline_minutes`, `subject_eligibility_enabled`, and `auto_expand_search`.
