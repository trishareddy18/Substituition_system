from datetime import datetime, date, timedelta
from typing import Dict, Any, List, Optional
from sqlalchemy.orm import Session
from models.orm_models import (
    AbsenceRequest, Timetable, SubstitutionRequest, SubstitutionResponse,
    SubstitutionAssignment, SubstitutionHistory, Notification,
    Teacher, User, Student, Subject, ClassRoom
)
from services.availability_service import (
    get_day_name, get_available_teachers, get_setting, is_teacher_busy_or_absent
)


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


def _get_teacher_name(db: Session, teacher_id: int) -> str:
    u = db.query(User).join(Teacher, Teacher.user_id == User.id).filter(Teacher.id == teacher_id).first()
    return u.full_name if u else f"Teacher #{teacher_id}"


def _create_notification(
    db: Session,
    notifications_payload: List[Dict[str, Any]],
    user_id: int,
    title: str,
    message: str,
    ntype: str,
    priority: str,
    related_request_id: Optional[int],
    now: datetime,
):
    db.add(Notification(
        user_id=user_id,
        title=title,
        message=message,
        notification_type=ntype,
        priority=priority,
        related_request_id=related_request_id,
        is_read=False,
        created_at=now,
    ))
    notifications_payload.append({
        "user_id": user_id,
        "title": title,
        "message": message,
        "notification_type": ntype,
        "priority": priority,
        "related_request_id": related_request_id,
    })


def create_planned_absence(
    db: Session,
    teacher_id: int,
    absence_date: date,
    reason: Optional[str] = None,
) -> Dict[str, Any]:
    now = datetime.utcnow()
    day_name = get_day_name(absence_date)
    if day_name == "Sunday":
        return {"success": False, "message": "Sunday is a non-working day; no classes scheduled.", "requests": [], "notifications": []}

    # Check if already reported absence for this date
    existing_abs = (
        db.query(AbsenceRequest)
        .filter(
            AbsenceRequest.teacher_id == teacher_id,
            AbsenceRequest.absence_date == absence_date,
            AbsenceRequest.status != "CANCELLED",
        )
        .first()
    )
    if existing_abs:
        return {"success": False, "message": "Absence already reported for this date.", "requests": [], "notifications": []}

    teacher_name = _get_teacher_name(db, teacher_id)
    deadline_mins = int(get_setting(db, "response_deadline_minutes", "15"))

    # Get teacher's scheduled classes for that day
    tt_entries = (
        db.query(Timetable)
        .filter(
            Timetable.teacher_id == teacher_id,
            Timetable.day_of_week == day_name,
            Timetable.is_active == True,
        )
        .order_by(Timetable.period_number)
        .all()
    )

    absence = AbsenceRequest(
        teacher_id=teacher_id,
        absence_date=absence_date,
        reason=reason,
        request_type="PLANNED",
        status="PROCESSED",
        created_at=now,
    )
    db.add(absence)
    db.flush()

    if not tt_entries:
        db.commit()
        return {
            "success": True,
            "absence_id": absence.id,
            "message": f"Absence recorded for {absence_date}. No classes scheduled on {day_name}.",
            "requests": [],
            "notifications": [],
        }

    notifications_payload: List[Dict[str, Any]] = []
    created_requests: List[Dict[str, Any]] = []
    admin_ids = _get_admin_user_ids(db)
    date_str = absence_date.strftime("%d %b %Y")

    for tt in tt_entries:
        cls = db.query(ClassRoom).filter(ClassRoom.id == tt.class_id).first()
        subj = db.query(Subject).filter(Subject.id == tt.subject_id).first()
        class_label = cls.class_name if cls else f"Class #{tt.class_id}"
        subj_name = subj.subject_name if subj else f"Subject #{tt.subject_id}"
        time_str = f"{tt.start_time.strftime('%I:%M %p')} - {tt.end_time.strftime('%I:%M %p')}"

        sub_req = SubstitutionRequest(
            absence_request_id=absence.id,
            timetable_id=tt.id,
            original_teacher_id=teacher_id,
            class_id=tt.class_id,
            subject_id=tt.subject_id,
            substitution_date=absence_date,
            period_number=tt.period_number,
            start_time=tt.start_time,
            end_time=tt.end_time,
            classroom=tt.classroom,
            request_type="PLANNED",
            priority=1,
            status="PENDING",
            reason=reason,
            expires_at=now + timedelta(minutes=deadline_mins),
            reminder_sent=False,
            created_at=now,
        )
        db.add(sub_req)
        db.flush()

        db.add(SubstitutionHistory(
            substitution_request_id=sub_req.id,
            timetable_id=tt.id,
            original_teacher_id=teacher_id,
            class_id=tt.class_id,
            subject_id=tt.subject_id,
            substitution_date=absence_date,
            period_number=tt.period_number,
            request_type="PLANNED",
            action="REQUEST_CREATED",
            details=f"Planned absence by {teacher_name}. Reason: {reason or 'N/A'}",
            action_timestamp=now,
        ))

        eligible = get_available_teachers(
            db, absence_date, tt.period_number, tt.subject_id, exclude_teacher_ids=[teacher_id]
        )

        if eligible:
            for t in eligible:
                db.add(SubstitutionResponse(
                    substitution_request_id=sub_req.id,
                    teacher_id=t["teacher_id"],
                    response_status="PENDING",
                    notified_at=now,
                ))
                _create_notification(
                    db,
                    notifications_payload,
                    t["user_id"],
                    "Substitution Request",
                    f"Original Teacher: {teacher_name} | Date: {date_str} | Class: {class_label} | Subject: {subj_name} | Period: {tt.period_number} ({time_str}). Would you like to handle this class?",
                    "SUBSTITUTION_REQUEST",
                    "NORMAL",
                    sub_req.id,
                    now,
                )
            db.add(SubstitutionHistory(
                substitution_request_id=sub_req.id,
                timetable_id=tt.id,
                original_teacher_id=teacher_id,
                class_id=tt.class_id,
                subject_id=tt.subject_id,
                substitution_date=absence_date,
                period_number=tt.period_number,
                request_type="PLANNED",
                action="NOTIFIED_TEACHERS",
                details=f"Sent planned substitution request to {len(eligible)} available teachers.",
                action_timestamp=now,
            ))
        else:
            sub_req.status = "UNASSIGNED"
            db.add(SubstitutionHistory(
                substitution_request_id=sub_req.id,
                timetable_id=tt.id,
                original_teacher_id=teacher_id,
                class_id=tt.class_id,
                subject_id=tt.subject_id,
                substitution_date=absence_date,
                period_number=tt.period_number,
                request_type="PLANNED",
                action="UNASSIGNED_ESCALATED",
                details="No available teachers found. Manual admin assignment required.",
                action_timestamp=now,
            ))
            for a_uid in admin_ids:
                _create_notification(
                    db,
                    notifications_payload,
                    a_uid,
                    "Manual Intervention Required",
                    f"No eligible teachers available for {class_label} - {subj_name} on {date_str}, Period {tt.period_number}.",
                    "ADMIN_ALERT",
                    "URGENT",
                    sub_req.id,
                    now,
                )

        # Notify affected students
        for s_uid in _get_class_student_user_ids(db, tt.class_id):
            _create_notification(
                db,
                notifications_payload,
                s_uid,
                "Teacher Absence Notice",
                f"{teacher_name} will be absent on {date_str} for {subj_name} (Period {tt.period_number}, {time_str}). Substitute assignment is in progress.",
                "TEACHER_ABSENT",
                "NORMAL",
                sub_req.id,
                now,
            )

        # Notify admins of new absence request
        for a_uid in admin_ids:
            _create_notification(
                db,
                notifications_payload,
                a_uid,
                "New Planned Absence Request",
                f"{teacher_name} reported absence for {date_str} - {class_label} ({subj_name}, Period {tt.period_number}).",
                "ADMIN_ALERT",
                "NORMAL",
                sub_req.id,
                now,
            )

        created_requests.append({
            "request_id": sub_req.id,
            "period_number": tt.period_number,
            "class_id": tt.class_id,
            "class_name": class_label,
            "subject_name": subj_name,
            "status": sub_req.status,
            "eligible_teachers_count": len(eligible),
        })

    db.commit()
    return {
        "success": True,
        "absence_id": absence.id,
        "message": f"Processed planned absence for {len(created_requests)} scheduled class(es).",
        "requests": created_requests,
        "notifications": notifications_payload,
    }


def create_emergency_substitution(
    db: Session,
    teacher_id: int,
    substitution_date: date,
    period_number: int,
    class_id: Optional[int] = None,
    subject_id: Optional[int] = None,
    reason: Optional[str] = None,
) -> Dict[str, Any]:
    now = datetime.utcnow()
    day_name = get_day_name(substitution_date)
    if day_name == "Sunday":
        return {"success": False, "message": "Cannot request substitution on Sunday.", "notifications": []}

    tt = (
        db.query(Timetable)
        .filter(
            Timetable.teacher_id == teacher_id,
            Timetable.day_of_week == day_name,
            Timetable.period_number == period_number,
            Timetable.is_active == True,
        )
        .first()
    )
    if not tt and class_id and subject_id:
        tt = (
            db.query(Timetable)
            .filter(
                Timetable.class_id == class_id,
                Timetable.day_of_week == day_name,
                Timetable.period_number == period_number,
                Timetable.is_active == True,
            )
            .first()
        )
    if not tt:
        return {"success": False, "message": f"No scheduled class found for Period {period_number} on {day_name}.", "notifications": []}

    # Prevent duplicate active substitution request for this timetable slot & date
    dup = (
        db.query(SubstitutionRequest)
        .filter(
            SubstitutionRequest.timetable_id == tt.id,
            SubstitutionRequest.substitution_date == substitution_date,
            SubstitutionRequest.status.in_(["PENDING", "ASSIGNED"]),
        )
        .first()
    )
    if dup:
        return {"success": False, "message": f"An active substitution request (#{dup.id}) already exists for this period.", "notifications": []}

    teacher_name = _get_teacher_name(db, teacher_id)
    deadline_mins = int(get_setting(db, "response_deadline_minutes", "15"))

    # Create or reuse emergency absence record for this date
    absence = AbsenceRequest(
        teacher_id=teacher_id,
        absence_date=substitution_date,
        reason=reason or "Urgent / Instant Substitution",
        request_type="EMERGENCY",
        status="PROCESSED",
        created_at=now,
    )
    db.add(absence)
    db.flush()

    sub_req = SubstitutionRequest(
        absence_request_id=absence.id,
        timetable_id=tt.id,
        original_teacher_id=teacher_id,
        class_id=tt.class_id,
        subject_id=tt.subject_id,
        substitution_date=substitution_date,
        period_number=tt.period_number,
        start_time=tt.start_time,
        end_time=tt.end_time,
        classroom=tt.classroom,
        request_type="EMERGENCY",
        priority=2,
        status="PENDING",
        reason=reason,
        expires_at=now + timedelta(minutes=min(deadline_mins, 5)),
        reminder_sent=False,
        created_at=now,
    )
    db.add(sub_req)
    db.flush()

    cls = db.query(ClassRoom).filter(ClassRoom.id == tt.class_id).first()
    subj = db.query(Subject).filter(Subject.id == tt.subject_id).first()
    class_label = cls.class_name if cls else f"Class #{tt.class_id}"
    subj_name = subj.subject_name if subj else f"Subject #{tt.subject_id}"
    date_str = substitution_date.strftime("%d %b %Y")
    time_str = f"{tt.start_time.strftime('%I:%M %p')} - {tt.end_time.strftime('%I:%M %p')}"

    db.add(SubstitutionHistory(
        substitution_request_id=sub_req.id,
        timetable_id=tt.id,
        original_teacher_id=teacher_id,
        class_id=tt.class_id,
        subject_id=tt.subject_id,
        substitution_date=substitution_date,
        period_number=tt.period_number,
        request_type="EMERGENCY",
        action="REQUEST_CREATED",
        details=f"URGENT instant substitution requested by {teacher_name}. Reason: {reason or 'Urgent'}",
        action_timestamp=now,
    ))

    eligible = get_available_teachers(
        db, substitution_date, tt.period_number, tt.subject_id, exclude_teacher_ids=[teacher_id]
    )

    notifications_payload: List[Dict[str, Any]] = []
    admin_ids = _get_admin_user_ids(db)

    if eligible:
        for t in eligible:
            db.add(SubstitutionResponse(
                substitution_request_id=sub_req.id,
                teacher_id=t["teacher_id"],
                response_status="PENDING",
                notified_at=now,
            ))
            _create_notification(
                db,
                notifications_payload,
                t["user_id"],
                "URGENT SUBSTITUTION REQUEST!",
                f"Class: {class_label} | Subject: {subj_name} | Period: {tt.period_number} ({time_str}) on {date_str}. {teacher_name} is suddenly unavailable. Are you available to handle this class?",
                "EMERGENCY_REQUEST",
                "URGENT",
                sub_req.id,
                now,
            )
    else:
        sub_req.status = "UNASSIGNED"
        for a_uid in admin_ids:
            _create_notification(
                db,
                notifications_payload,
                a_uid,
                "URGENT: No Substitute Available",
                f"Emergency substitution for {class_label} - {subj_name} (Period {tt.period_number}, {date_str}) has NO available teachers. Manual assignment needed immediately!",
                "ADMIN_ALERT",
                "URGENT",
                sub_req.id,
                now,
            )

    for s_uid in _get_class_student_user_ids(db, tt.class_id):
        _create_notification(
            db,
            notifications_payload,
            s_uid,
            "Urgent Class Update",
            f"{teacher_name} is suddenly unavailable for {subj_name} (Period {tt.period_number}, {time_str}) on {date_str}. Finding an immediate substitute.",
            "TEACHER_ABSENT",
            "HIGH",
            sub_req.id,
            now,
        )

    for a_uid in admin_ids:
        _create_notification(
            db,
            notifications_payload,
            a_uid,
            "Emergency Substitution Request",
            f"URGENT: {teacher_name} requested instant substitution for {class_label} - {subj_name} (Period {tt.period_number}, {date_str}). Notified {len(eligible)} teachers.",
            "ADMIN_ALERT",
            "URGENT",
            sub_req.id,
            now,
        )

    db.commit()
    return {
        "success": True,
        "request_id": sub_req.id,
        "status": sub_req.status,
        "eligible_teachers_count": len(eligible),
        "message": f"Emergency substitution request sent to {len(eligible)} available teacher(s).",
        "notifications": notifications_payload,
    }


def create_resubstitution(
    db: Session,
    current_sub_teacher_id: int,
    assignment_id: int,
    reason: Optional[str] = None,
) -> Dict[str, Any]:
    now = datetime.utcnow()

    assignment = (
        db.query(SubstitutionAssignment)
        .filter(SubstitutionAssignment.id == assignment_id)
        .with_for_update()
        .first()
    )
    if not assignment:
        return {"success": False, "message": "Substitution assignment not found.", "notifications": []}

    if assignment.substitute_teacher_id != current_sub_teacher_id:
        return {"success": False, "message": "You are not the assigned substitute for this class.", "notifications": []}

    if assignment.assignment_status != "ASSIGNED":
        return {"success": False, "message": f"Assignment is already {assignment.assignment_status}.", "notifications": []}

    old_req = (
        db.query(SubstitutionRequest)
        .filter(SubstitutionRequest.id == assignment.substitution_request_id)
        .with_for_update()
        .first()
    )
    if not old_req:
        return {"success": False, "message": "Original substitution request not found.", "notifications": []}

    # Mark previous assignment and request as REPLACEMENT_REQUIRED
    assignment.assignment_status = "REPLACEMENT_REQUIRED"
    old_req.status = "REPLACEMENT_REQUIRED"

    prev_sub_name = _get_teacher_name(db, current_sub_teacher_id)
    orig_name = _get_teacher_name(db, old_req.original_teacher_id)

    db.add(SubstitutionHistory(
        substitution_request_id=old_req.id,
        timetable_id=old_req.timetable_id,
        original_teacher_id=old_req.original_teacher_id,
        substitute_teacher_id=current_sub_teacher_id,
        previous_teacher_id=current_sub_teacher_id,
        class_id=old_req.class_id,
        subject_id=old_req.subject_id,
        substitution_date=old_req.substitution_date,
        period_number=old_req.period_number,
        request_type="RESUBSTITUTION",
        action="REASSIGNMENT_REQUESTED",
        details=f"Substitute {prev_sub_name} requested replacement. Reason: {reason or 'Unavailable'}",
        action_timestamp=now,
    ))

    deadline_mins = int(get_setting(db, "response_deadline_minutes", "15"))

    # Create a new high-priority RESUBSTITUTION request
    new_req = SubstitutionRequest(
        absence_request_id=old_req.absence_request_id,
        timetable_id=old_req.timetable_id,
        original_teacher_id=old_req.original_teacher_id,
        previous_substitute_id=current_sub_teacher_id,
        class_id=old_req.class_id,
        subject_id=old_req.subject_id,
        substitution_date=old_req.substitution_date,
        period_number=old_req.period_number,
        start_time=old_req.start_time,
        end_time=old_req.end_time,
        classroom=old_req.classroom,
        request_type="RESUBSTITUTION",
        priority=3,
        status="PENDING",
        reason=reason,
        expires_at=now + timedelta(minutes=min(deadline_mins, 5)),
        reminder_sent=False,
        created_at=now,
    )
    db.add(new_req)
    db.flush()

    # Exclude BOTH original absent teacher and previous substitute
    exclude_ids = [old_req.original_teacher_id, current_sub_teacher_id]
    eligible = get_available_teachers(
        db, new_req.substitution_date, new_req.period_number, new_req.subject_id, exclude_teacher_ids=exclude_ids
    )

    cls = db.query(ClassRoom).filter(ClassRoom.id == new_req.class_id).first()
    subj = db.query(Subject).filter(Subject.id == new_req.subject_id).first()
    class_label = cls.class_name if cls else f"Class #{new_req.class_id}"
    subj_name = subj.subject_name if subj else f"Subject #{new_req.subject_id}"
    date_str = new_req.substitution_date.strftime("%d %b %Y")
    time_str = f"{new_req.start_time.strftime('%I:%M %p')} - {new_req.end_time.strftime('%I:%M %p')}"

    notifications_payload: List[Dict[str, Any]] = []
    admin_ids = _get_admin_user_ids(db)

    if eligible:
        for t in eligible:
            db.add(SubstitutionResponse(
                substitution_request_id=new_req.id,
                teacher_id=t["teacher_id"],
                response_status="PENDING",
                notified_at=now,
            ))
            _create_notification(
                db,
                notifications_payload,
                t["user_id"],
                "URGENT RE-SUBSTITUTION REQUEST!",
                f"Class: {class_label} | Subject: {subj_name} | Period: {new_req.period_number} ({time_str}) on {date_str}. Previous substitute ({prev_sub_name}) is unavailable. Can you take this class?",
                "RESUBSTITUTION",
                "URGENT",
                new_req.id,
                now,
            )
    else:
        new_req.status = "UNASSIGNED"
        for a_uid in admin_ids:
            _create_notification(
                db,
                notifications_payload,
                a_uid,
                "URGENT: Re-substitution Unassigned",
                f"No teachers available for re-substitution of {class_label} - {subj_name} (Period {new_req.period_number}, {date_str}).",
                "ADMIN_ALERT",
                "URGENT",
                new_req.id,
                now,
            )

    # Notify students & admins
    for s_uid in _get_class_student_user_ids(db, new_req.class_id):
        _create_notification(
            db,
            notifications_payload,
            s_uid,
            "Substitute Teacher Change in Progress",
            f"Previous substitute ({prev_sub_name}) for {subj_name} (Period {new_req.period_number}, {date_str}) is unavailable. A new substitute is being assigned.",
            "RESUBSTITUTION",
            "HIGH",
            new_req.id,
            now,
        )

    for a_uid in admin_ids:
        _create_notification(
            db,
            notifications_payload,
            a_uid,
            "Re-substitution Requested",
            f"{prev_sub_name} requested replacement for {class_label} - {subj_name} (Period {new_req.period_number}, {date_str}; original teacher: {orig_name}).",
            "ADMIN_ALERT",
            "HIGH",
            new_req.id,
            now,
        )

    db.commit()
    return {
        "success": True,
        "new_request_id": new_req.id,
        "status": new_req.status,
        "eligible_teachers_count": len(eligible),
        "message": f"Replacement request created and sent to {len(eligible)} available teacher(s).",
        "notifications": notifications_payload,
    }


def reject_substitution(db: Session, request_id: int, teacher_id: int) -> Dict[str, Any]:
    now = datetime.utcnow()
    req = (
        db.query(SubstitutionRequest)
        .filter(SubstitutionRequest.id == request_id)
        .with_for_update()
        .first()
    )
    if not req:
        return {"success": False, "message": "Substitution request not found.", "notifications": []}

    resp = (
        db.query(SubstitutionResponse)
        .filter(
            SubstitutionResponse.substitution_request_id == request_id,
            SubstitutionResponse.teacher_id == teacher_id,
        )
        .first()
    )
    if resp:
        resp.response_status = "REJECTED"
        resp.responded_at = now

    t_name = _get_teacher_name(db, teacher_id)
    db.add(SubstitutionHistory(
        substitution_request_id=req.id,
        timetable_id=req.timetable_id,
        original_teacher_id=req.original_teacher_id,
        substitute_teacher_id=teacher_id,
        class_id=req.class_id,
        subject_id=req.subject_id,
        substitution_date=req.substitution_date,
        period_number=req.period_number,
        request_type=req.request_type,
        action="REJECTED",
        details=f"{t_name} declined the substitution request.",
        action_timestamp=now,
    ))

    notifications_payload: List[Dict[str, Any]] = []
    # Check if all invited teachers have now rejected while request is still PENDING
    if req.status == "PENDING":
        remaining_pending = (
            db.query(SubstitutionResponse)
            .filter(
                SubstitutionResponse.substitution_request_id == request_id,
                SubstitutionResponse.response_status == "PENDING",
            )
            .count()
        )
        if remaining_pending == 0:
            req.status = "UNASSIGNED"
            db.add(SubstitutionHistory(
                substitution_request_id=req.id,
                timetable_id=req.timetable_id,
                original_teacher_id=req.original_teacher_id,
                class_id=req.class_id,
                subject_id=req.subject_id,
                substitution_date=req.substitution_date,
                period_number=req.period_number,
                request_type=req.request_type,
                action="UNASSIGNED_ESCALATED",
                details="All invited teachers declined. Escalated to Admin.",
                action_timestamp=now,
            ))
            cls = db.query(ClassRoom).filter(ClassRoom.id == req.class_id).first()
            class_label = cls.class_name if cls else f"Class #{req.class_id}"
            for a_uid in _get_admin_user_ids(db):
                _create_notification(
                    db,
                    notifications_payload,
                    a_uid,
                    "All Teachers Declined - Manual Assignment Needed",
                    f"All invited teachers declined {class_label} (Period {req.period_number} on {req.substitution_date.strftime('%d %b %Y')}). Please assign manually.",
                    "ADMIN_ALERT",
                    "URGENT",
                    req.id,
                    now,
                )

    db.commit()
    return {
        "success": True,
        "message": "Substitution request declined.",
        "notifications": notifications_payload,
    }


def manual_assign_or_override(
    db: Session,
    request_id: int,
    new_teacher_id: int,
    admin_user_id: int,
    is_override: bool = False,
) -> Dict[str, Any]:
    now = datetime.utcnow()
    req = (
        db.query(SubstitutionRequest)
        .filter(SubstitutionRequest.id == request_id)
        .with_for_update()
        .first()
    )
    if not req:
        return {"success": False, "message": "Substitution request not found.", "notifications": []}

    if new_teacher_id == req.original_teacher_id:
        return {"success": False, "message": "Cannot assign the absent original teacher.", "notifications": []}

    busy_reason = is_teacher_busy_or_absent(db, new_teacher_id, req.substitution_date, req.period_number)
    if busy_reason:
        return {"success": False, "message": busy_reason, "notifications": []}

    existing_assignment = (
        db.query(SubstitutionAssignment)
        .filter(SubstitutionAssignment.substitution_request_id == req.id)
        .with_for_update()
        .first()
    )

    notifications_payload: List[Dict[str, Any]] = []
    prev_teacher_id = None

    if existing_assignment:
        if not is_override and existing_assignment.assignment_status == "ASSIGNED":
            return {"success": False, "message": "Request is already assigned. Use override to reassign.", "notifications": []}
        prev_teacher_id = existing_assignment.substitute_teacher_id
        existing_assignment.substitute_teacher_id = new_teacher_id
        existing_assignment.assignment_status = "ASSIGNED"
        existing_assignment.accepted_at = now
        existing_assignment.assigned_by_admin_id = admin_user_id
    else:
        db.add(SubstitutionAssignment(
            substitution_request_id=req.id,
            original_teacher_id=req.original_teacher_id,
            substitute_teacher_id=new_teacher_id,
            class_id=req.class_id,
            subject_id=req.subject_id,
            substitution_date=req.substitution_date,
            period_number=req.period_number,
            start_time=req.start_time,
            end_time=req.end_time,
            classroom=req.classroom,
            assignment_status="ASSIGNED",
            accepted_at=now,
            assigned_by_admin_id=admin_user_id,
            created_at=now,
        ))

    req.status = "ASSIGNED"
    req.assigned_teacher_id = new_teacher_id
    req.accepted_at = now

    new_name = _get_teacher_name(db, new_teacher_id)
    orig_name = _get_teacher_name(db, req.original_teacher_id)
    cls = db.query(ClassRoom).filter(ClassRoom.id == req.class_id).first()
    subj = db.query(Subject).filter(Subject.id == req.subject_id).first()
    class_label = cls.class_name if cls else f"Class #{req.class_id}"
    subj_name = subj.subject_name if subj else f"Subject #{req.subject_id}"
    date_str = req.substitution_date.strftime("%d %b %Y")
    time_str = f"{req.start_time.strftime('%I:%M %p')} - {req.end_time.strftime('%I:%M %p')}"

    db.add(SubstitutionHistory(
        substitution_request_id=req.id,
        timetable_id=req.timetable_id,
        original_teacher_id=req.original_teacher_id,
        substitute_teacher_id=new_teacher_id,
        previous_teacher_id=prev_teacher_id,
        class_id=req.class_id,
        subject_id=req.subject_id,
        substitution_date=req.substitution_date,
        period_number=req.period_number,
        request_type=req.request_type,
        action="OVERRIDDEN" if is_override else "MANUAL_ASSIGNED",
        details=f"Admin manually {'overrode' if is_override else 'assigned'} {new_name} to {class_label} ({subj_name}, Period {req.period_number}).",
        action_timestamp=now,
    ))

    new_teacher_obj = db.query(Teacher).filter(Teacher.id == new_teacher_id).first()
    if new_teacher_obj:
        _create_notification(
            db,
            notifications_payload,
            new_teacher_obj.user_id,
            "Substitution Assigned by Admin",
            f"Admin assigned you to {class_label} - {subj_name} on {date_str}, Period {req.period_number} ({time_str}) in {req.classroom}.",
            "ASSIGNMENT_CONFIRMED",
            "HIGH",
            req.id,
            now,
        )

    for s_uid in _get_class_student_user_ids(db, req.class_id):
        _create_notification(
            db,
            notifications_payload,
            s_uid,
            "Timetable Updated - Substitute Assigned",
            f"{new_name} has been assigned to {subj_name} (Period {req.period_number}, {time_str}) on {date_str} in {req.classroom} instead of {orig_name}.",
            "TIMETABLE_UPDATED",
            "HIGH",
            req.id,
            now,
        )

    db.commit()
    return {
        "success": True,
        "message": f"Successfully assigned {new_name}.",
        "notifications": notifications_payload,
    }


def run_fallback_check(db: Session) -> Dict[str, Any]:
    now = datetime.utcnow()
    expired_reqs = (
        db.query(SubstitutionRequest)
        .filter(
            SubstitutionRequest.status == "PENDING",
            SubstitutionRequest.expires_at != None,
            SubstitutionRequest.expires_at <= now,
        )
        .all()
    )

    notifications_payload: List[Dict[str, Any]] = []
    reminded = 0
    escalated = 0
    admin_ids = _get_admin_user_ids(db)
    auto_expand = get_setting(db, "auto_expand_search", "true").lower() == "true"

    for req in expired_reqs:
        cls = db.query(ClassRoom).filter(ClassRoom.id == req.class_id).first()
        subj = db.query(Subject).filter(Subject.id == req.subject_id).first()
        class_label = cls.class_name if cls else f"Class #{req.class_id}"
        subj_name = subj.subject_name if subj else f"Subject #{req.subject_id}"
        date_str = req.substitution_date.strftime("%d %b %Y")

        if not req.reminder_sent:
            req.reminder_sent = True
            req.expires_at = now + timedelta(minutes=5)
            reminded += 1

            # Send reminders to pending teachers
            pending_resps = (
                db.query(SubstitutionResponse, Teacher)
                .join(Teacher, SubstitutionResponse.teacher_id == Teacher.id)
                .filter(
                    SubstitutionResponse.substitution_request_id == req.id,
                    SubstitutionResponse.response_status == "PENDING",
                )
                .all()
            )
            for resp, teacher in pending_resps:
                _create_notification(
                    db,
                    notifications_payload,
                    teacher.user_id,
                    "Reminder: Substitution Request Pending",
                    f"Reminder: {class_label} - {subj_name} on {date_str} (Period {req.period_number}) still needs a substitute.",
                    "REMINDER",
                    "HIGH",
                    req.id,
                    now,
                )

            # Expand search to all free teachers ignoring subject eligibility if enabled
            if auto_expand:
                already_invited = {
                    r[0]
                    for r in db.query(SubstitutionResponse.teacher_id)
                    .filter(SubstitutionResponse.substitution_request_id == req.id)
                    .all()
                }
                exclude = list(already_invited) + [req.original_teacher_id]
                if req.previous_substitute_id:
                    exclude.append(req.previous_substitute_id)
                extra_teachers = get_available_teachers(
                    db, req.substitution_date, req.period_number, req.subject_id,
                    exclude_teacher_ids=exclude, force_ignore_eligibility=True
                )
                for t in extra_teachers:
                    db.add(SubstitutionResponse(
                        substitution_request_id=req.id,
                        teacher_id=t["teacher_id"],
                        response_status="PENDING",
                        notified_at=now,
                    ))
                    _create_notification(
                        db,
                        notifications_payload,
                        t["user_id"],
                        "Expanded Substitution Request",
                        f"{class_label} - {subj_name} on {date_str} (Period {req.period_number}) needs a substitute.",
                        "SUBSTITUTION_REQUEST",
                        "HIGH",
                        req.id,
                        now,
                    )

            db.add(SubstitutionHistory(
                substitution_request_id=req.id,
                timetable_id=req.timetable_id,
                original_teacher_id=req.original_teacher_id,
                class_id=req.class_id,
                subject_id=req.subject_id,
                substitution_date=req.substitution_date,
                period_number=req.period_number,
                request_type=req.request_type,
                action="FALLBACK_REMINDER",
                details="Response deadline elapsed; sent reminders and expanded search.",
                action_timestamp=now,
            ))
        else:
            req.status = "UNASSIGNED"
            escalated += 1
            for a_uid in admin_ids:
                _create_notification(
                    db,
                    notifications_payload,
                    a_uid,
                    "Fallback Escalation: Unassigned Class",
                    f"No teacher accepted {class_label} - {subj_name} on {date_str} (Period {req.period_number}) before deadline. Manual assignment required.",
                    "ADMIN_ALERT",
                    "URGENT",
                    req.id,
                    now,
                )
            db.add(SubstitutionHistory(
                substitution_request_id=req.id,
                timetable_id=req.timetable_id,
                original_teacher_id=req.original_teacher_id,
                class_id=req.class_id,
                subject_id=req.subject_id,
                substitution_date=req.substitution_date,
                period_number=req.period_number,
                request_type=req.request_type,
                action="UNASSIGNED_ESCALATED",
                details="No teacher accepted after reminder; escalated to Admin.",
                action_timestamp=now,
            ))

    db.commit()
    return {
        "reminded": reminded,
        "escalated": escalated,
        "notifications": notifications_payload,
    }
