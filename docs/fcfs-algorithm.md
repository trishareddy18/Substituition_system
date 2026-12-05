# First Come First Serve (FCFS) Algorithm

Implemented in `python_service/algorithms/fcfs.py` (`process_fcfs_acceptance`):

1. **Server-Side Timestamp**: Captures `server_now = datetime.utcnow()` on request arrival (client timestamps are never used).
2. **Row-Level Locking**: Executes `SELECT ... FROM Substitution_Requests WHERE id = :id FOR UPDATE` inside a MySQL `READ COMMITTED` transaction, serializing concurrent acceptance requests.
3. **Expiration Check**: If `reminder_sent` is true and `server_now > expires_at`, marks the request `UNASSIGNED`, marks the response `EXPIRED`, logs `ACCEPTANCE_REJECTED_EXPIRED`, and returns `EXPIRED`.
4. **Status Check**: If `status != 'PENDING'`, marks the teacher's response `ALREADY_ASSIGNED` and returns `"Sorry! This class has already been assigned to another teacher."`.
5. **Overlap & Eligibility Check**: Locks the teacher's and class's `Substitution_Assignments` for `(substitution_date, period_number)`, verifies the teacher is not the original absent teacher or previous substitute, is not absent, has no recurring class in `Timetables`, and has not exceeded `max_daily_substitutions`.
6. **Atomic Commit**: Updates `Substitution_Requests.status = 'ASSIGNED'`, inserts `Substitution_Assignments`, marks all other `PENDING` `Substitution_Responses` as `ALREADY_ASSIGNED`, writes `Substitution_History`, and persists `Notifications` for the winner, other invited teachers, class students, and admins.
