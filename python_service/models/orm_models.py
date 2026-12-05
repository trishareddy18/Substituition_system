from datetime import datetime, date, time
from sqlalchemy import (
    Column, Integer, String, Boolean, DateTime, Date, Time, Text, Enum, ForeignKey
)
from database.connection import Base


class User(Base):
    __tablename__ = "Users"
    id = Column(Integer, primary_key=True, autoincrement=True)
    username = Column(String(100), nullable=False, unique=True)
    email = Column(String(150), nullable=False, unique=True)
    password_hash = Column(String(255), nullable=False)
    full_name = Column(String(150), nullable=False)
    role = Column(Enum("ADMIN", "TEACHER", "STUDENT"), nullable=False)
    is_active = Column(Boolean, nullable=False, default=True)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class Department(Base):
    __tablename__ = "Departments"
    id = Column(Integer, primary_key=True, autoincrement=True)
    name = Column(String(150), nullable=False, unique=True)
    code = Column(String(20), nullable=False, unique=True)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class Teacher(Base):
    __tablename__ = "Teachers"
    id = Column(Integer, primary_key=True, autoincrement=True)
    user_id = Column(Integer, ForeignKey("Users.id"), nullable=False, unique=True)
    employee_code = Column(String(50), nullable=False, unique=True)
    department_id = Column(Integer, ForeignKey("Departments.id"), nullable=False)
    phone = Column(String(30), nullable=True)
    designation = Column(String(100), nullable=False, default="Assistant Professor")
    max_daily_substitutions = Column(Integer, nullable=False, default=3)


class ClassRoom(Base):
    __tablename__ = "Classes"
    id = Column(Integer, primary_key=True, autoincrement=True)
    class_name = Column(String(50), nullable=False)
    section = Column(String(20), nullable=False)
    semester = Column(Integer, nullable=False, default=1)
    department_id = Column(Integer, ForeignKey("Departments.id"), nullable=False)
    default_room = Column(String(50), nullable=False)


class Student(Base):
    __tablename__ = "Students"
    id = Column(Integer, primary_key=True, autoincrement=True)
    user_id = Column(Integer, ForeignKey("Users.id"), nullable=False, unique=True)
    roll_number = Column(String(50), nullable=False, unique=True)
    class_id = Column(Integer, ForeignKey("Classes.id"), nullable=False)
    department_id = Column(Integer, ForeignKey("Departments.id"), nullable=False)


class Subject(Base):
    __tablename__ = "Subjects"
    id = Column(Integer, primary_key=True, autoincrement=True)
    subject_code = Column(String(30), nullable=False, unique=True)
    subject_name = Column(String(150), nullable=False)
    department_id = Column(Integer, ForeignKey("Departments.id"), nullable=False)


class TeacherSubject(Base):
    __tablename__ = "Teacher_Subjects"
    id = Column(Integer, primary_key=True, autoincrement=True)
    teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    subject_id = Column(Integer, ForeignKey("Subjects.id"), nullable=False)


class Timetable(Base):
    __tablename__ = "Timetables"
    id = Column(Integer, primary_key=True, autoincrement=True)
    teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    subject_id = Column(Integer, ForeignKey("Subjects.id"), nullable=False)
    class_id = Column(Integer, ForeignKey("Classes.id"), nullable=False)
    day_of_week = Column(Enum("Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"), nullable=False)
    period_number = Column(Integer, nullable=False)
    start_time = Column(Time, nullable=False)
    end_time = Column(Time, nullable=False)
    classroom = Column(String(50), nullable=False)
    is_active = Column(Boolean, nullable=False, default=True)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class AbsenceRequest(Base):
    __tablename__ = "Absence_Requests"
    id = Column(Integer, primary_key=True, autoincrement=True)
    teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    absence_date = Column(Date, nullable=False)
    reason = Column(String(500), nullable=True)
    request_type = Column(Enum("PLANNED", "EMERGENCY"), nullable=False, default="PLANNED")
    status = Column(Enum("PENDING", "PROCESSED", "CANCELLED"), nullable=False, default="PENDING")
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class SubstitutionRequest(Base):
    __tablename__ = "Substitution_Requests"
    id = Column(Integer, primary_key=True, autoincrement=True)
    absence_request_id = Column(Integer, ForeignKey("Absence_Requests.id"), nullable=True)
    timetable_id = Column(Integer, ForeignKey("Timetables.id"), nullable=False)
    original_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    previous_substitute_id = Column(Integer, ForeignKey("Teachers.id"), nullable=True)
    class_id = Column(Integer, ForeignKey("Classes.id"), nullable=False)
    subject_id = Column(Integer, ForeignKey("Subjects.id"), nullable=False)
    substitution_date = Column(Date, nullable=False)
    period_number = Column(Integer, nullable=False)
    start_time = Column(Time, nullable=False)
    end_time = Column(Time, nullable=False)
    classroom = Column(String(50), nullable=False)
    request_type = Column(Enum("PLANNED", "EMERGENCY", "RESUBSTITUTION"), nullable=False)
    priority = Column(Integer, nullable=False, default=1)
    status = Column(Enum("PENDING", "ASSIGNED", "REPLACEMENT_REQUIRED", "UNASSIGNED", "CANCELLED"), nullable=False, default="PENDING")
    reason = Column(String(500), nullable=True)
    assigned_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=True)
    accepted_at = Column(DateTime, nullable=True)
    expires_at = Column(DateTime, nullable=True)
    reminder_sent = Column(Boolean, nullable=False, default=False)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class SubstitutionResponse(Base):
    __tablename__ = "Substitution_Responses"
    id = Column(Integer, primary_key=True, autoincrement=True)
    substitution_request_id = Column(Integer, ForeignKey("Substitution_Requests.id"), nullable=False)
    teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    response_status = Column(Enum("PENDING", "ACCEPTED", "REJECTED", "EXPIRED", "ALREADY_ASSIGNED"), nullable=False, default="PENDING")
    responded_at = Column(DateTime, nullable=True)
    notified_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class SubstitutionAssignment(Base):
    __tablename__ = "Substitution_Assignments"
    id = Column(Integer, primary_key=True, autoincrement=True)
    substitution_request_id = Column(Integer, ForeignKey("Substitution_Requests.id"), nullable=False, unique=True)
    original_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    substitute_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    class_id = Column(Integer, ForeignKey("Classes.id"), nullable=False)
    subject_id = Column(Integer, ForeignKey("Subjects.id"), nullable=False)
    substitution_date = Column(Date, nullable=False)
    period_number = Column(Integer, nullable=False)
    start_time = Column(Time, nullable=False)
    end_time = Column(Time, nullable=False)
    classroom = Column(String(50), nullable=False)
    assignment_status = Column(Enum("ASSIGNED", "REPLACEMENT_REQUIRED", "OVERRIDDEN", "COMPLETED"), nullable=False, default="ASSIGNED")
    accepted_at = Column(DateTime, nullable=False, default=datetime.utcnow)
    assigned_by_admin_id = Column(Integer, ForeignKey("Users.id"), nullable=True)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class Notification(Base):
    __tablename__ = "Notifications"
    id = Column(Integer, primary_key=True, autoincrement=True)
    user_id = Column(Integer, ForeignKey("Users.id"), nullable=False)
    title = Column(String(200), nullable=False)
    message = Column(Text, nullable=False)
    notification_type = Column(
        Enum(
            "SUBSTITUTION_REQUEST",
            "EMERGENCY_REQUEST",
            "ASSIGNMENT_CONFIRMED",
            "ALREADY_ASSIGNED",
            "TEACHER_ABSENT",
            "TIMETABLE_UPDATED",
            "RESUBSTITUTION",
            "ADMIN_ALERT",
            "REMINDER",
        ),
        nullable=False,
    )
    priority = Column(Enum("NORMAL", "HIGH", "URGENT"), nullable=False, default="NORMAL")
    related_request_id = Column(Integer, nullable=True)
    is_read = Column(Boolean, nullable=False, default=False)
    created_at = Column(DateTime, nullable=False, default=datetime.utcnow)


class SubstitutionHistory(Base):
    __tablename__ = "Substitution_History"
    id = Column(Integer, primary_key=True, autoincrement=True)
    substitution_request_id = Column(Integer, ForeignKey("Substitution_Requests.id"), nullable=False)
    timetable_id = Column(Integer, ForeignKey("Timetables.id"), nullable=False)
    original_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=False)
    substitute_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=True)
    previous_teacher_id = Column(Integer, ForeignKey("Teachers.id"), nullable=True)
    class_id = Column(Integer, ForeignKey("Classes.id"), nullable=False)
    subject_id = Column(Integer, ForeignKey("Subjects.id"), nullable=False)
    substitution_date = Column(Date, nullable=False)
    period_number = Column(Integer, nullable=False)
    request_type = Column(Enum("PLANNED", "EMERGENCY", "RESUBSTITUTION"), nullable=False)
    action = Column(String(80), nullable=False)
    details = Column(Text, nullable=True)
    action_timestamp = Column(DateTime, nullable=False, default=datetime.utcnow)


class SystemSetting(Base):
    __tablename__ = "System_Settings"
    setting_key = Column(String(100), primary_key=True)
    setting_value = Column(String(255), nullable=False)
    description = Column(String(500), nullable=True)
    updated_at = Column(DateTime, nullable=False, default=datetime.utcnow)
