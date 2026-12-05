from datetime import date
from typing import List, Optional, Dict, Any
from sqlalchemy.orm import Session
from sqlalchemy import and_
from models.orm_models import (
    Teacher, User, Timetable, AbsenceRequest,
    SubstitutionAssignment, TeacherSubject, SystemSetting, Department
)

DAY_NAMES = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"]


def get_day_name(target_date: date) -> str:
    return DAY_NAMES[target_date.weekday()]


def get_setting(db: Session, key: str, default: str) -> str:
    row = db.query(SystemSetting).filter(SystemSetting.setting_key == key).first()
    return row.setting_value if row else default


def is_teacher_busy_or_absent(
    db: Session,
    teacher_id: int,
    target_date: date,
    period_number: int,
) -> Optional[str]:
    """Returns a reason string if the teacher cannot take a class at (target_date, period_number), else None."""
    day_name = get_day_name(target_date)
    if day_name == "Sunday":
        return "Sunday is a non-working day."

    # 1. Check if teacher is marked absent on target_date
    absent = (
        db.query(AbsenceRequest)
        .filter(
            AbsenceRequest.teacher_id == teacher_id,
            AbsenceRequest.absence_date == target_date,
            AbsenceRequest.status != "CANCELLED",
        )
        .first()
    )
    if absent:
        return "Teacher is marked absent on this date."

    # 2. Check recurring timetable for this day and period
    tt_busy = (
        db.query(Timetable)
        .filter(
            Timetable.teacher_id == teacher_id,
            Timetable.day_of_week == day_name,
            Timetable.period_number == period_number,
            Timetable.is_active == True,
        )
        .first()
    )
    if tt_busy:
        return "Teacher has a scheduled class during this period."

    # 3. Check if teacher already accepted another substitution on this date & period
    sub_busy = (
        db.query(SubstitutionAssignment)
        .filter(
            SubstitutionAssignment.substitute_teacher_id == teacher_id,
            SubstitutionAssignment.substitution_date == target_date,
            SubstitutionAssignment.period_number == period_number,
            SubstitutionAssignment.assignment_status == "ASSIGNED",
        )
        .first()
    )
    if sub_busy:
        return "Teacher is already assigned another substitution during this period."

    # 4. Check daily substitution limit
    teacher = db.query(Teacher).filter(Teacher.id == teacher_id).first()
    if teacher:
        daily_count = (
            db.query(SubstitutionAssignment)
            .filter(
                SubstitutionAssignment.substitute_teacher_id == teacher_id,
                SubstitutionAssignment.substitution_date == target_date,
                SubstitutionAssignment.assignment_status == "ASSIGNED",
            )
            .count()
        )
        if daily_count >= teacher.max_daily_substitutions:
            return f"Teacher reached daily substitution limit ({teacher.max_daily_substitutions})."

    return None


def get_available_teachers(
    db: Session,
    target_date: date,
    period_number: int,
    subject_id: Optional[int] = None,
    exclude_teacher_ids: Optional[List[int]] = None,
    force_ignore_eligibility: bool = False,
) -> List[Dict[str, Any]]:
    day_name = get_day_name(target_date)
    if day_name == "Sunday":
        return []

    exclude_set = set(exclude_teacher_ids or [])

    # Teachers busy in recurring timetable at (day_name, period_number)
    busy_tt_ids = {
        row[0]
        for row in db.query(Timetable.teacher_id)
        .filter(
            Timetable.day_of_week == day_name,
            Timetable.period_number == period_number,
            Timetable.is_active == True,
        )
        .all()
    }

    # Teachers marked absent on target_date
    absent_ids = {
        row[0]
        for row in db.query(AbsenceRequest.teacher_id)
        .filter(
            AbsenceRequest.absence_date == target_date,
            AbsenceRequest.status != "CANCELLED",
        )
        .all()
    }

    # Teachers already assigned a substitution at (target_date, period_number)
    busy_sub_ids = {
        row[0]
        for row in db.query(SubstitutionAssignment.substitute_teacher_id)
        .filter(
            SubstitutionAssignment.substitution_date == target_date,
            SubstitutionAssignment.period_number == period_number,
            SubstitutionAssignment.assignment_status == "ASSIGNED",
        )
        .all()
    }

    # Optional subject eligibility filter
    eligibility_enabled = (
        not force_ignore_eligibility
        and get_setting(db, "subject_eligibility_enabled", "false").lower() == "true"
        and subject_id is not None
    )
    eligible_subject_teacher_ids = None
    if eligibility_enabled:
        eligible_subject_teacher_ids = {
            row[0]
            for row in db.query(TeacherSubject.teacher_id)
            .filter(TeacherSubject.subject_id == subject_id)
            .all()
        }

    teachers_query = (
        db.query(Teacher, User, Department)
        .join(User, Teacher.user_id == User.id)
        .join(Department, Teacher.department_id == Department.id)
        .filter(User.is_active == True, User.role == "TEACHER")
    )

    available = []
    for teacher, user, dept in teachers_query.all():
        tid = teacher.id
        if tid in exclude_set or tid in busy_tt_ids or tid in absent_ids or tid in busy_sub_ids:
            continue
        if eligible_subject_teacher_ids is not None and tid not in eligible_subject_teacher_ids:
            continue

        daily_count = (
            db.query(SubstitutionAssignment)
            .filter(
                SubstitutionAssignment.substitute_teacher_id == tid,
                SubstitutionAssignment.substitution_date == target_date,
                SubstitutionAssignment.assignment_status == "ASSIGNED",
            )
            .count()
        )
        if daily_count >= teacher.max_daily_substitutions:
            continue

        available.append({
            "teacher_id": tid,
            "user_id": user.id,
            "full_name": user.full_name,
            "employee_code": teacher.employee_code,
            "department_code": dept.code,
            "designation": teacher.designation,
            "daily_substitutions": daily_count,
        })

    return available
