from datetime import datetime
from typing import Dict, Any, List
from sqlalchemy.orm import Session
from sqlalchemy import text
from models.orm_models import (
    SubstitutionRequest, SubstitutionResponse, SubstitutionAssignment,
    SubstitutionHistory, Notification, Teacher, User, Student, Subject, ClassRoom
)
from services.availability_service import is_teacher_busy_or_absent


def _get_admin_user_ids(db: Session) -> List[int]:
    return [
        row[0]
        for row in db.query(User.id)
        .filter(User.role == "ADMIN", User.is_active == True)
        .all()
    ]


def _get_class_student_user_ids(db: Session, class_id: int) -> List[int]:
    return [
        row[0]
        for row in db.query(Student.user_id)
        .join(User, Student.user_id == User.id)
        .filter(Student.class_id == class_id, User.is_active == True)
        .all()
    ]


def process_fcfs_acceptance(db: Session, request_id: int, teacher_id: int) -> Dict[str, Any]:
    """
    First Come First Serve (FCFS) atomic assignment using MySQL SELECT ... FOR UPDATE row locking.
    Server-side UTC timestamp determines the winner.
    """
    server_now = datetime.utcnow()

    # 1. Acquire exclusive row lock on the Substitution_Requests row
    req = (
        db.query(SubstitutionRequest)
        .filter(SubstitutionRequest.id == request_id)
        .with_for_update()
        .first()
    )
    if not req:
        return {
            "success": False,
            "status": "NOT_FOUND",
            "message": "Substitution request not found.",
            "notifications": [],
        }

    # 2. Check if expired or already assigned/closed
    if req.status == "PENDING" and req.reminder_sent and req.expires_at is not None and server_now > req.expires_at:
        req.status = "UNASSIGNED"
        resp = (
            db.query(SubstitutionResponse)
            .filter(
                SubstitutionResponse.substitution_request_id == request_id,
                SubstitutionResponse.teacher_id == teacher_id,
            )
            .first()
        )
        if resp and resp.response_status == "PENDING":
            resp.response_status = "EXPIRED"
            resp.responded_at = server_now
        db.add(SubstitutionHistory(
            substitution_request_id=req.id,
            timetable_id=req.timetable_id,
            original_teacher_id=req.original_teacher_id,
            substitute_teacher_id=teacher_id,
            previous_teacher_id=req.previous_substitute_id,
            class_id=req.class_id,
            subject_id=req.subject_id,
            substitution_date=req.substitution_date,
            period_number=req.period_number,
            request_type=req.request_type,
            action="ACCEPTANCE_REJECTED_EXPIRED",
            details=f"Teacher #{teacher_id} attempted to accept at {server_now.isoformat()} after request expired at {req.expires_at.isoformat()}.",
            action_timestamp=server_now,
        ))
        db.commit()
        return {
            "success": False,
            "status": "EXPIRED",
            "message": "This substitution request has expired and was escalated to the administrator.",
            "notifications": [],
        }

    if req.status != "PENDING":
        # Mark this teacher's response as ALREADY_ASSIGNED if still PENDING
        resp = (
            db.query(SubstitutionResponse)
            .filter(
                SubstitutionResponse.substitution_request_id == request_id,
                SubstitutionResponse.teacher_id == teacher_id,
            )
            .first()
        )
        if resp and resp.response_status == "PENDING":
            resp.response_status = "ALREADY_ASSIGNED"
            resp.responded_at = server_now

        db.add(SubstitutionHistory(
            substitution_request_id=req.id,
            timetable_id=req.timetable_id,
            original_teacher_id=req.original_teacher_id,
            substitute_teacher_id=teacher_id,
            previous_teacher_id=req.previous_substitute_id,
            class_id=req.class_id,
            subject_id=req.subject_id,
            substitution_date=req.substitution_date,
            period_number=req.period_number,
            request_type=req.request_type,
            action="ACCEPTANCE_REJECTED_ALREADY_ASSIGNED",
            details=f"Teacher #{teacher_id} attempted to accept at {server_now.isoformat()} after request was already {req.status}.",
            action_timestamp=server_now,
        ))
        db.commit()
        return {
            "success": False,
            "status": "ALREADY_ASSIGNED",
            "message": "Sorry! This class has already been assigned to another teacher.",
            "notifications": [],
        }

    # 3. Verify teacher is not original teacher or previous substitute
    if teacher_id == req.original_teacher_id or (
        req.previous_substitute_id is not None and teacher_id == req.previous_substitute_id
    ):
        return {
            "success": False,
            "status": "INVALID_TEACHER",
            "message": "You cannot substitute for your own or previously released class.",
            "notifications": [],
        }

    # 4. Prevent overlapping assignments (lock teacher's assignments for this date/period)
    existing_teacher_sub = (
        db.query(SubstitutionAssignment)
        .filter(
            SubstitutionAssignment.substitute_teacher_id == teacher_id,
            SubstitutionAssignment.substitution_date == req.substitution_date,
            SubstitutionAssignment.period_number == req.period_number,
            SubstitutionAssignment.assignment_status == "ASSIGNED",
        )
        .with_for_update()
        .first()
    )
    if existing_teacher_sub:
        return {
            "success": False,
            "status": "OVERLAP_DETECTED",
            "message": "You are already assigned another substitution during this period.",
            "notifications": [],
        }

    busy_reason = is_teacher_busy_or_absent(db, teacher_id, req.substitution_date, req.period_number)
    if busy_reason:
        return {
            "success": False,
            "status": "TEACHER_UNAVAILABLE",
            "message": busy_reason,
            "notifications": [],
        }

    # 5. Ensure no duplicate active assignment exists for this class slot
    existing_class_sub = (
        db.query(SubstitutionAssignment)
        .filter(
            SubstitutionAssignment.class_id == req.class_id,
            SubstitutionAssignment.substitution_date == req.substitution_date,
            SubstitutionAssignment.period_number == req.period_number,
            SubstitutionAssignment.assignment_status == "ASSIGNED",
        )
        .with_for_update()
        .first()
    )
    if existing_class_sub:
        req.status = "ASSIGNED"
        db.commit()
        return {
            "success": False,
            "status": "ALREADY_ASSIGNED",
            "message": "Sorry! This class has already been assigned to another teacher.",
            "notifications": [],
        }

    # 6. Atomically assign the winning teacher (FCFS winner)
    req.status = "ASSIGNED"
    req.assigned_teacher_id = teacher_id
    req.accepted_at = server_now

    assignment = SubstitutionAssignment(
        substitution_request_id=req.id,
        original_teacher_id=req.original_teacher_id,
        substitute_teacher_id=teacher_id,
        class_id=req.class_id,
        subject_id=req.subject_id,
        substitution_date=req.substitution_date,
        period_number=req.period_number,
        start_time=req.start_time,
        end_time=req.end_time,
        classroom=req.classroom,
        assignment_status="ASSIGNED",
        accepted_at=server_now,
        created_at=server_now,
    )
    db.add(assignment)

    # Update winning teacher's response
    winner_resp = (
        db.query(SubstitutionResponse)
        .filter(
            SubstitutionResponse.substitution_request_id == req.id,
            SubstitutionResponse.teacher_id == teacher_id,
        )
        .first()
    )
    if winner_resp:
        winner_resp.response_status = "ACCEPTED"
        winner_resp.responded_at = server_now
    else:
        db.add(SubstitutionResponse(
            substitution_request_id=req.id,
            teacher_id=teacher_id,
            response_status="ACCEPTED",
            responded_at=server_now,
            notified_at=server_now,
        ))

    # Update all other pending responses to ALREADY_ASSIGNED
    other_pending = (
        db.query(SubstitutionResponse)
        .filter(
            SubstitutionResponse.substitution_request_id == req.id,
            SubstitutionResponse.teacher_id != teacher_id,
            SubstitutionResponse.response_status == "PENDING",
        )
        .all()
    )
    other_teacher_ids = []
    for resp in other_pending:
        resp.response_status = "ALREADY_ASSIGNED"
        resp.responded_at = server_now
        other_teacher_ids.append(resp.teacher_id)

    # Fetch names for notifications
    sub_teacher_user = (
        db.query(User)
        .join(Teacher, Teacher.user_id == User.id)
        .filter(Teacher.id == teacher_id)
        .first()
    )
    orig_teacher_user = (
        db.query(User)
        .join(Teacher, Teacher.user_id == User.id)
        .filter(Teacher.id == req.original_teacher_id)
        .first()
    )
    cls = db.query(ClassRoom).filter(ClassRoom.id == req.class_id).first()
    subj = db.query(Subject).filter(Subject.id == req.subject_id).first()

    sub_name = sub_teacher_user.full_name if sub_teacher_user else f"Teacher #{teacher_id}"
    orig_name = orig_teacher_user.full_name if orig_teacher_user else f"Teacher #{req.original_teacher_id}"
    class_label = cls.class_name if cls else f"Class #{req.class_id}"
    subj_name = subj.subject_name if subj else f"Subject #{req.subject_id}"
    date_str = req.substitution_date.strftime("%d %b %Y")
    time_str = f"{req.start_time.strftime('%I:%M %p')} - {req.end_time.strftime('%I:%M %p')}"

    # Record history
    db.add(SubstitutionHistory(
        substitution_request_id=req.id,
        timetable_id=req.timetable_id,
        original_teacher_id=req.original_teacher_id,
        substitute_teacher_id=teacher_id,
        previous_teacher_id=req.previous_substitute_id,
        class_id=req.class_id,
        subject_id=req.subject_id,
        substitution_date=req.substitution_date,
        period_number=req.period_number,
        request_type=req.request_type,
        action="ACCEPTED_FCFS",
        details=f"{sub_name} accepted via FCFS at {server_now.isoformat()} for {class_label} ({subj_name}, Period {req.period_number}).",
        action_timestamp=server_now,
    ))

    notifications_payload = []

    def queue_notif(user_id: int, title: str, msg: str, ntype: str, prio: str):
        n = Notification(
            user_id=user_id,
            title=title,
            message=msg,
            notification_type=ntype,
            priority=prio,
            related_request_id=req.id,
            is_read=False,
            created_at=server_now,
        )
        db.add(n)
        notifications_payload.append({
            "user_id": user_id,
            "title": title,
            "message": msg,
            "notification_type": ntype,
            "priority": prio,
            "related_request_id": req.id,
        })

    # Notify winner
    if sub_teacher_user:
        queue_notif(
            sub_teacher_user.id,
            "Substitution Confirmed",
            f"You have been assigned {class_label} - {subj_name} on {date_str}, Period {req.period_number} ({time_str}) in {req.classroom}.",
            "ASSIGNMENT_CONFIRMED",
            "HIGH",
        )

    # Notify other invited teachers
    if other_teacher_ids:
        other_users = (
            db.query(User.id)
            .join(Teacher, Teacher.user_id == User.id)
            .filter(Teacher.id.in_(other_teacher_ids))
            .all()
        )
        for (uid,) in other_users:
            queue_notif(
                uid,
                "Class Already Assigned",
                f"Sorry! {class_label} ({subj_name}, {date_str}, Period {req.period_number}) has already been assigned to another teacher.",
                "ALREADY_ASSIGNED",
                "NORMAL",
            )

    # Notify students in affected class
    student_user_ids = _get_class_student_user_ids(db, req.class_id)
    for uid in student_user_ids:
        queue_notif(
            uid,
            "Timetable Updated - Substitute Assigned",
            f"{sub_name} will handle {subj_name} (Period {req.period_number}, {time_str}) on {date_str} in {req.classroom} instead of {orig_name}.",
            "TIMETABLE_UPDATED",
            "HIGH",
        )

    # Notify admins
    for uid in _get_admin_user_ids(db):
        queue_notif(
            uid,
            "Substitution Assigned (FCFS)",
            f"{sub_name} accepted {class_label} - {subj_name} (Period {req.period_number}, {date_str}) replacing {orig_name}.",
            "ASSIGNMENT_CONFIRMED",
            "NORMAL",
        )

    db.commit()
    db.refresh(assignment)

    return {
        "success": True,
        "status": "ASSIGNED",
        "message": f"Successfully assigned to {sub_name} at {server_now.strftime('%H:%M:%S')}.",
        "assignment_id": assignment.id,
        "request_id": req.id,
        "class_id": req.class_id,
        "substitute_teacher_id": teacher_id,
        "substitute_teacher_name": sub_name,
        "accepted_at": server_now.isoformat(),
        "notifications": notifications_payload,
    }
