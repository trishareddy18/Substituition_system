from datetime import date
from typing import Optional, List
from fastapi import APIRouter, Depends
from pydantic import BaseModel, Field
from sqlalchemy.orm import Session
from database.connection import get_db
from security import verify_internal_api_key
from services.availability_service import get_available_teachers
from services.substitution_service import (
    create_planned_absence,
    create_emergency_substitution,
    create_resubstitution,
    reject_substitution,
    manual_assign_or_override,
    run_fallback_check,
)
from algorithms.fcfs import process_fcfs_acceptance

router = APIRouter(
    prefix="/api/engine",
    tags=["Substitution Engine"],
    dependencies=[Depends(verify_internal_api_key)],
)


class PlannedAbsenceDto(BaseModel):
    teacher_id: int
    absence_date: date
    reason: Optional[str] = None


class EmergencySubDto(BaseModel):
    teacher_id: int
    substitution_date: date
    period_number: int
    class_id: Optional[int] = None
    subject_id: Optional[int] = None
    reason: Optional[str] = None


class ResubDto(BaseModel):
    teacher_id: int
    assignment_id: int
    reason: Optional[str] = None


class TeacherActionDto(BaseModel):
    request_id: int
    teacher_id: int


class ManualAssignDto(BaseModel):
    request_id: int
    new_teacher_id: int
    admin_user_id: int
    is_override: bool = False


@router.get("/availability")
def check_availability(
    target_date: date,
    period_number: int,
    subject_id: Optional[int] = None,
    exclude_teacher_id: Optional[int] = None,
    db: Session = Depends(get_db),
):
    excludes = [exclude_teacher_id] if exclude_teacher_id else []
    teachers = get_available_teachers(db, target_date, period_number, subject_id, excludes)
    return {"date": target_date.isoformat(), "period_number": period_number, "available_teachers": teachers}


@router.post("/planned-absence")
def api_planned_absence(dto: PlannedAbsenceDto, db: Session = Depends(get_db)):
    return create_planned_absence(db, dto.teacher_id, dto.absence_date, dto.reason)


@router.post("/emergency")
def api_emergency(dto: EmergencySubDto, db: Session = Depends(get_db)):
    return create_emergency_substitution(
        db, dto.teacher_id, dto.substitution_date, dto.period_number, dto.class_id, dto.subject_id, dto.reason
    )


@router.post("/resubstitution")
def api_resubstitution(dto: ResubDto, db: Session = Depends(get_db)):
    return create_resubstitution(db, dto.teacher_id, dto.assignment_id, dto.reason)


@router.post("/accept")
def api_accept_fcfs(dto: TeacherActionDto, db: Session = Depends(get_db)):
    return process_fcfs_acceptance(db, dto.request_id, dto.teacher_id)


@router.post("/reject")
def api_reject(dto: TeacherActionDto, db: Session = Depends(get_db)):
    return reject_substitution(db, dto.request_id, dto.teacher_id)


@router.post("/manual-assign")
def api_manual_assign(dto: ManualAssignDto, db: Session = Depends(get_db)):
    return manual_assign_or_override(
        db, dto.request_id, dto.new_teacher_id, dto.admin_user_id, dto.is_override
    )


@router.post("/fallback-check")
def api_fallback_check(db: Session = Depends(get_db)):
    return run_fallback_check(db)
