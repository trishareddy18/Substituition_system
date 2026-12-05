-- Smart Class Substitution Management System
-- Centralized MySQL Database Schema

CREATE DATABASE IF NOT EXISTS smart_substitution_db
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_unicode_ci;

USE smart_substitution_db;

SET FOREIGN_KEY_CHECKS = 0;

DROP TABLE IF EXISTS Substitution_History;
DROP TABLE IF EXISTS Notifications;
DROP TABLE IF EXISTS Substitution_Assignments;
DROP TABLE IF EXISTS Substitution_Responses;
DROP TABLE IF EXISTS Substitution_Requests;
DROP TABLE IF EXISTS Absence_Requests;
DROP TABLE IF EXISTS Timetables;
DROP TABLE IF EXISTS Teacher_Subjects;
DROP TABLE IF EXISTS Subjects;
DROP TABLE IF EXISTS Students;
DROP TABLE IF EXISTS Classes;
DROP TABLE IF EXISTS Teachers;
DROP TABLE IF EXISTS Departments;
DROP TABLE IF EXISTS Users;
DROP TABLE IF EXISTS System_Settings;

SET FOREIGN_KEY_CHECKS = 1;

-- 1. Users
CREATE TABLE Users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    username VARCHAR(100) NOT NULL UNIQUE,
    email VARCHAR(150) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    full_name VARCHAR(150) NOT NULL,
    role ENUM('ADMIN', 'TEACHER', 'STUDENT') NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    INDEX idx_users_role (role)
) ENGINE=InnoDB;

-- 2. Departments
CREATE TABLE Departments (
    id INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(150) NOT NULL UNIQUE,
    code VARCHAR(20) NOT NULL UNIQUE,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
) ENGINE=InnoDB;

-- 3. Teachers
CREATE TABLE Teachers (
    id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL UNIQUE,
    employee_code VARCHAR(50) NOT NULL UNIQUE,
    department_id INT NOT NULL,
    phone VARCHAR(30) NULL,
    designation VARCHAR(100) NOT NULL DEFAULT 'Assistant Professor',
    max_daily_substitutions INT NOT NULL DEFAULT 3,
    CONSTRAINT fk_teachers_user FOREIGN KEY (user_id) REFERENCES Users(id) ON DELETE CASCADE,
    CONSTRAINT fk_teachers_dept FOREIGN KEY (department_id) REFERENCES Departments(id) ON DELETE RESTRICT
) ENGINE=InnoDB;

-- 4. Classes
CREATE TABLE Classes (
    id INT AUTO_INCREMENT PRIMARY KEY,
    class_name VARCHAR(50) NOT NULL,
    section VARCHAR(20) NOT NULL,
    semester INT NOT NULL DEFAULT 1,
    department_id INT NOT NULL,
    default_room VARCHAR(50) NOT NULL,
    UNIQUE KEY uq_class_section (class_name, section),
    CONSTRAINT fk_classes_dept FOREIGN KEY (department_id) REFERENCES Departments(id) ON DELETE RESTRICT
) ENGINE=InnoDB;

-- 5. Students
CREATE TABLE Students (
    id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL UNIQUE,
    roll_number VARCHAR(50) NOT NULL UNIQUE,
    class_id INT NOT NULL,
    department_id INT NOT NULL,
    CONSTRAINT fk_students_user FOREIGN KEY (user_id) REFERENCES Users(id) ON DELETE CASCADE,
    CONSTRAINT fk_students_class FOREIGN KEY (class_id) REFERENCES Classes(id) ON DELETE RESTRICT,
    CONSTRAINT fk_students_dept FOREIGN KEY (department_id) REFERENCES Departments(id) ON DELETE RESTRICT,
    INDEX idx_students_class (class_id)
) ENGINE=InnoDB;

-- 6. Subjects
CREATE TABLE Subjects (
    id INT AUTO_INCREMENT PRIMARY KEY,
    subject_code VARCHAR(30) NOT NULL UNIQUE,
    subject_name VARCHAR(150) NOT NULL,
    department_id INT NOT NULL,
    CONSTRAINT fk_subjects_dept FOREIGN KEY (department_id) REFERENCES Departments(id) ON DELETE RESTRICT
) ENGINE=InnoDB;

-- 7. Teacher Subject Eligibility Mapping
CREATE TABLE Teacher_Subjects (
    id INT AUTO_INCREMENT PRIMARY KEY,
    teacher_id INT NOT NULL,
    subject_id INT NOT NULL,
    UNIQUE KEY uq_teacher_subject (teacher_id, subject_id),
    CONSTRAINT fk_ts_teacher FOREIGN KEY (teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_ts_subject FOREIGN KEY (subject_id) REFERENCES Subjects(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- 8. Timetables (Recurring Master Timetable - NEVER overwritten by 1-day substitutions)
CREATE TABLE Timetables (
    id INT AUTO_INCREMENT PRIMARY KEY,
    teacher_id INT NOT NULL,
    subject_id INT NOT NULL,
    class_id INT NOT NULL,
    day_of_week ENUM('Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday') NOT NULL,
    period_number INT NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    classroom VARCHAR(50) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_tt_teacher FOREIGN KEY (teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_tt_subject FOREIGN KEY (subject_id) REFERENCES Subjects(id) ON DELETE RESTRICT,
    CONSTRAINT fk_tt_class FOREIGN KEY (class_id) REFERENCES Classes(id) ON DELETE CASCADE,
    INDEX idx_tt_teacher_day_period (teacher_id, day_of_week, period_number),
    INDEX idx_tt_class_day_period (class_id, day_of_week, period_number)
) ENGINE=InnoDB;

-- 9. Absence_Requests
CREATE TABLE Absence_Requests (
    id INT AUTO_INCREMENT PRIMARY KEY,
    teacher_id INT NOT NULL,
    absence_date DATE NOT NULL,
    reason VARCHAR(500) NULL,
    request_type ENUM('PLANNED', 'EMERGENCY') NOT NULL DEFAULT 'PLANNED',
    status ENUM('PENDING', 'PROCESSED', 'CANCELLED') NOT NULL DEFAULT 'PENDING',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_abs_teacher FOREIGN KEY (teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    INDEX idx_abs_teacher_date (teacher_id, absence_date)
) ENGINE=InnoDB;

-- 10. Substitution_Requests (One row per specific class period needing substitution)
CREATE TABLE Substitution_Requests (
    id INT AUTO_INCREMENT PRIMARY KEY,
    absence_request_id INT NULL,
    timetable_id INT NOT NULL,
    original_teacher_id INT NOT NULL,
    previous_substitute_id INT NULL,
    class_id INT NOT NULL,
    subject_id INT NOT NULL,
    substitution_date DATE NOT NULL,
    period_number INT NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    classroom VARCHAR(50) NOT NULL,
    request_type ENUM('PLANNED', 'EMERGENCY', 'RESUBSTITUTION') NOT NULL,
    priority INT NOT NULL DEFAULT 1,
    status ENUM('PENDING', 'ASSIGNED', 'REPLACEMENT_REQUIRED', 'UNASSIGNED', 'CANCELLED') NOT NULL DEFAULT 'PENDING',
    reason VARCHAR(500) NULL,
    assigned_teacher_id INT NULL,
    accepted_at DATETIME(6) NULL,
    expires_at DATETIME(6) NULL,
    reminder_sent BOOLEAN NOT NULL DEFAULT FALSE,
    created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    CONSTRAINT fk_sr_absence FOREIGN KEY (absence_request_id) REFERENCES Absence_Requests(id) ON DELETE SET NULL,
    CONSTRAINT fk_sr_timetable FOREIGN KEY (timetable_id) REFERENCES Timetables(id) ON DELETE CASCADE,
    CONSTRAINT fk_sr_orig_teacher FOREIGN KEY (original_teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_sr_prev_sub FOREIGN KEY (previous_substitute_id) REFERENCES Teachers(id) ON DELETE SET NULL,
    CONSTRAINT fk_sr_class FOREIGN KEY (class_id) REFERENCES Classes(id) ON DELETE CASCADE,
    CONSTRAINT fk_sr_subject FOREIGN KEY (subject_id) REFERENCES Subjects(id) ON DELETE RESTRICT,
    CONSTRAINT fk_sr_assigned_teacher FOREIGN KEY (assigned_teacher_id) REFERENCES Teachers(id) ON DELETE SET NULL,
    INDEX idx_sr_date_period (substitution_date, period_number),
    INDEX idx_sr_status (status)
) ENGINE=InnoDB;

-- 11. Substitution_Responses (Tracks each eligible teacher's invitation and response)
CREATE TABLE Substitution_Responses (
    id INT AUTO_INCREMENT PRIMARY KEY,
    substitution_request_id INT NOT NULL,
    teacher_id INT NOT NULL,
    response_status ENUM('PENDING', 'ACCEPTED', 'REJECTED', 'EXPIRED', 'ALREADY_ASSIGNED') NOT NULL DEFAULT 'PENDING',
    responded_at DATETIME(6) NULL,
    notified_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    UNIQUE KEY uq_sr_teacher (substitution_request_id, teacher_id),
    CONSTRAINT fk_resp_req FOREIGN KEY (substitution_request_id) REFERENCES Substitution_Requests(id) ON DELETE CASCADE,
    CONSTRAINT fk_resp_teacher FOREIGN KEY (teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE
) ENGINE=InnoDB;

-- 12. Substitution_Assignments (Temporary date-specific substitution overlay)
CREATE TABLE Substitution_Assignments (
    id INT AUTO_INCREMENT PRIMARY KEY,
    substitution_request_id INT NOT NULL UNIQUE,
    original_teacher_id INT NOT NULL,
    substitute_teacher_id INT NOT NULL,
    class_id INT NOT NULL,
    subject_id INT NOT NULL,
    substitution_date DATE NOT NULL,
    period_number INT NOT NULL,
    start_time TIME NOT NULL,
    end_time TIME NOT NULL,
    classroom VARCHAR(50) NOT NULL,
    assignment_status ENUM('ASSIGNED', 'REPLACEMENT_REQUIRED', 'OVERRIDDEN', 'COMPLETED') NOT NULL DEFAULT 'ASSIGNED',
    accepted_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    assigned_by_admin_id INT NULL,
    created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    CONSTRAINT fk_sa_req FOREIGN KEY (substitution_request_id) REFERENCES Substitution_Requests(id) ON DELETE CASCADE,
    CONSTRAINT fk_sa_orig_teacher FOREIGN KEY (original_teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_sa_sub_teacher FOREIGN KEY (substitute_teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_sa_class FOREIGN KEY (class_id) REFERENCES Classes(id) ON DELETE CASCADE,
    CONSTRAINT fk_sa_subject FOREIGN KEY (subject_id) REFERENCES Subjects(id) ON DELETE RESTRICT,
    CONSTRAINT fk_sa_admin FOREIGN KEY (assigned_by_admin_id) REFERENCES Users(id) ON DELETE SET NULL,
    INDEX idx_sa_sub_date_period (substitute_teacher_id, substitution_date, period_number),
    INDEX idx_sa_class_date_period (class_id, substitution_date, period_number)
) ENGINE=InnoDB;

-- 13. Notifications (Persisted in MySQL for offline users + real-time via SignalR)
CREATE TABLE Notifications (
    id INT AUTO_INCREMENT PRIMARY KEY,
    user_id INT NOT NULL,
    title VARCHAR(200) NOT NULL,
    message TEXT NOT NULL,
    notification_type ENUM(
        'SUBSTITUTION_REQUEST',
        'EMERGENCY_REQUEST',
        'ASSIGNMENT_CONFIRMED',
        'ALREADY_ASSIGNED',
        'TEACHER_ABSENT',
        'TIMETABLE_UPDATED',
        'RESUBSTITUTION',
        'ADMIN_ALERT',
        'REMINDER'
    ) NOT NULL,
    priority ENUM('NORMAL', 'HIGH', 'URGENT') NOT NULL DEFAULT 'NORMAL',
    related_request_id INT NULL,
    is_read BOOLEAN NOT NULL DEFAULT FALSE,
    created_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    CONSTRAINT fk_notif_user FOREIGN KEY (user_id) REFERENCES Users(id) ON DELETE CASCADE,
    INDEX idx_notif_user_read (user_id, is_read, created_at)
) ENGINE=InnoDB;

-- 14. Substitution_History (Complete audit trail)
CREATE TABLE Substitution_History (
    id INT AUTO_INCREMENT PRIMARY KEY,
    substitution_request_id INT NOT NULL,
    timetable_id INT NOT NULL,
    original_teacher_id INT NOT NULL,
    substitute_teacher_id INT NULL,
    previous_teacher_id INT NULL,
    class_id INT NOT NULL,
    subject_id INT NOT NULL,
    substitution_date DATE NOT NULL,
    period_number INT NOT NULL,
    request_type ENUM('PLANNED', 'EMERGENCY', 'RESUBSTITUTION') NOT NULL,
    action VARCHAR(80) NOT NULL,
    details TEXT NULL,
    action_timestamp DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),
    CONSTRAINT fk_sh_req FOREIGN KEY (substitution_request_id) REFERENCES Substitution_Requests(id) ON DELETE CASCADE,
    CONSTRAINT fk_sh_tt FOREIGN KEY (timetable_id) REFERENCES Timetables(id) ON DELETE CASCADE,
    CONSTRAINT fk_sh_orig FOREIGN KEY (original_teacher_id) REFERENCES Teachers(id) ON DELETE CASCADE,
    CONSTRAINT fk_sh_sub FOREIGN KEY (substitute_teacher_id) REFERENCES Teachers(id) ON DELETE SET NULL,
    CONSTRAINT fk_sh_prev FOREIGN KEY (previous_teacher_id) REFERENCES Teachers(id) ON DELETE SET NULL,
    CONSTRAINT fk_sh_class FOREIGN KEY (class_id) REFERENCES Classes(id) ON DELETE CASCADE,
    CONSTRAINT fk_sh_subject FOREIGN KEY (subject_id) REFERENCES Subjects(id) ON DELETE RESTRICT,
    INDEX idx_sh_date (substitution_date),
    INDEX idx_sh_req (substitution_request_id)
) ENGINE=InnoDB;

-- 15. System_Settings
CREATE TABLE System_Settings (
    setting_key VARCHAR(100) PRIMARY KEY,
    setting_value VARCHAR(255) NOT NULL,
    description VARCHAR(500) NULL,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP
) ENGINE=InnoDB;
