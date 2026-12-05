using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SmartClassSubstitution.Api.Models;

[Table("Users")]
public class User
{
    [Key, Column("id")] public int Id { get; set; }
    [Required, Column("username")] public string Username { get; set; } = string.Empty;
    [Required, Column("email")] public string Email { get; set; } = string.Empty;
    [Required, Column("password_hash")] public string PasswordHash { get; set; } = string.Empty;
    [Required, Column("full_name")] public string FullName { get; set; } = string.Empty;
    [Required, Column("role")] public string Role { get; set; } = "STUDENT";
    [Column("is_active")] public bool IsActive { get; set; } = true;
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Teacher? TeacherProfile { get; set; }
    public Student? StudentProfile { get; set; }
}

[Table("Departments")]
public class Department
{
    [Key, Column("id")] public int Id { get; set; }
    [Required, Column("name")] public string Name { get; set; } = string.Empty;
    [Required, Column("code")] public string Code { get; set; } = string.Empty;
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[Table("Teachers")]
public class Teacher
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("user_id")] public int UserId { get; set; }
    [Required, Column("employee_code")] public string EmployeeCode { get; set; } = string.Empty;
    [Column("department_id")] public int DepartmentId { get; set; }
    [Column("phone")] public string? Phone { get; set; }
    [Column("designation")] public string Designation { get; set; } = "Assistant Professor";
    [Column("max_daily_substitutions")] public int MaxDailySubstitutions { get; set; } = 3;

    [ForeignKey(nameof(UserId))] public User? User { get; set; }
    [ForeignKey(nameof(DepartmentId))] public Department? Department { get; set; }
}

[Table("Classes")]
public class ClassRoom
{
    [Key, Column("id")] public int Id { get; set; }
    [Required, Column("class_name")] public string ClassName { get; set; } = string.Empty;
    [Required, Column("section")] public string Section { get; set; } = string.Empty;
    [Column("semester")] public int Semester { get; set; } = 1;
    [Column("department_id")] public int DepartmentId { get; set; }
    [Required, Column("default_room")] public string DefaultRoom { get; set; } = string.Empty;

    [ForeignKey(nameof(DepartmentId))] public Department? Department { get; set; }
}

[Table("Students")]
public class Student
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("user_id")] public int UserId { get; set; }
    [Required, Column("roll_number")] public string RollNumber { get; set; } = string.Empty;
    [Column("class_id")] public int ClassId { get; set; }
    [Column("department_id")] public int DepartmentId { get; set; }

    [ForeignKey(nameof(UserId))] public User? User { get; set; }
    [ForeignKey(nameof(ClassId))] public ClassRoom? ClassRoom { get; set; }
    [ForeignKey(nameof(DepartmentId))] public Department? Department { get; set; }
}

[Table("Subjects")]
public class Subject
{
    [Key, Column("id")] public int Id { get; set; }
    [Required, Column("subject_code")] public string SubjectCode { get; set; } = string.Empty;
    [Required, Column("subject_name")] public string SubjectName { get; set; } = string.Empty;
    [Column("department_id")] public int DepartmentId { get; set; }

    [ForeignKey(nameof(DepartmentId))] public Department? Department { get; set; }
}

[Table("Teacher_Subjects")]
public class TeacherSubject
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("teacher_id")] public int TeacherId { get; set; }
    [Column("subject_id")] public int SubjectId { get; set; }
}

[Table("Timetables")]
public class Timetable
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("teacher_id")] public int TeacherId { get; set; }
    [Column("subject_id")] public int SubjectId { get; set; }
    [Column("class_id")] public int ClassId { get; set; }
    [Required, Column("day_of_week")] public string DayOfWeek { get; set; } = string.Empty;
    [Column("period_number")] public int PeriodNumber { get; set; }
    [Column("start_time")] public TimeSpan StartTime { get; set; }
    [Column("end_time")] public TimeSpan EndTime { get; set; }
    [Required, Column("classroom")] public string Classroom { get; set; } = string.Empty;
    [Column("is_active")] public bool IsActive { get; set; } = true;
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(TeacherId))] public Teacher? Teacher { get; set; }
    [ForeignKey(nameof(SubjectId))] public Subject? Subject { get; set; }
    [ForeignKey(nameof(ClassId))] public ClassRoom? ClassRoom { get; set; }
}

[Table("Absence_Requests")]
public class AbsenceRequest
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("teacher_id")] public int TeacherId { get; set; }
    [Column("absence_date")] public DateOnly AbsenceDate { get; set; }
    [Column("reason")] public string? Reason { get; set; }
    [Column("request_type")] public string RequestType { get; set; } = "PLANNED";
    [Column("status")] public string Status { get; set; } = "PENDING";
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(TeacherId))] public Teacher? Teacher { get; set; }
}

[Table("Substitution_Requests")]
public class SubstitutionRequest
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("absence_request_id")] public int? AbsenceRequestId { get; set; }
    [Column("timetable_id")] public int TimetableId { get; set; }
    [Column("original_teacher_id")] public int OriginalTeacherId { get; set; }
    [Column("previous_substitute_id")] public int? PreviousSubstituteId { get; set; }
    [Column("class_id")] public int ClassId { get; set; }
    [Column("subject_id")] public int SubjectId { get; set; }
    [Column("substitution_date")] public DateOnly SubstitutionDate { get; set; }
    [Column("period_number")] public int PeriodNumber { get; set; }
    [Column("start_time")] public TimeSpan StartTime { get; set; }
    [Column("end_time")] public TimeSpan EndTime { get; set; }
    [Column("classroom")] public string Classroom { get; set; } = string.Empty;
    [Column("request_type")] public string RequestType { get; set; } = "PLANNED";
    [Column("priority")] public int Priority { get; set; } = 1;
    [Column("status")] public string Status { get; set; } = "PENDING";
    [Column("reason")] public string? Reason { get; set; }
    [Column("assigned_teacher_id")] public int? AssignedTeacherId { get; set; }
    [Column("accepted_at")] public DateTime? AcceptedAt { get; set; }
    [Column("expires_at")] public DateTime? ExpiresAt { get; set; }
    [Column("reminder_sent")] public bool ReminderSent { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(OriginalTeacherId))] public Teacher? OriginalTeacher { get; set; }
    [ForeignKey(nameof(PreviousSubstituteId))] public Teacher? PreviousSubstitute { get; set; }
    [ForeignKey(nameof(AssignedTeacherId))] public Teacher? AssignedTeacher { get; set; }
    [ForeignKey(nameof(ClassId))] public ClassRoom? ClassRoom { get; set; }
    [ForeignKey(nameof(SubjectId))] public Subject? Subject { get; set; }
}

[Table("Substitution_Responses")]
public class SubstitutionResponse
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("substitution_request_id")] public int SubstitutionRequestId { get; set; }
    [Column("teacher_id")] public int TeacherId { get; set; }
    [Column("response_status")] public string ResponseStatus { get; set; } = "PENDING";
    [Column("responded_at")] public DateTime? RespondedAt { get; set; }
    [Column("notified_at")] public DateTime NotifiedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(SubstitutionRequestId))] public SubstitutionRequest? SubstitutionRequest { get; set; }
    [ForeignKey(nameof(TeacherId))] public Teacher? Teacher { get; set; }
}

[Table("Substitution_Assignments")]
public class SubstitutionAssignment
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("substitution_request_id")] public int SubstitutionRequestId { get; set; }
    [Column("original_teacher_id")] public int OriginalTeacherId { get; set; }
    [Column("substitute_teacher_id")] public int SubstituteTeacherId { get; set; }
    [Column("class_id")] public int ClassId { get; set; }
    [Column("subject_id")] public int SubjectId { get; set; }
    [Column("substitution_date")] public DateOnly SubstitutionDate { get; set; }
    [Column("period_number")] public int PeriodNumber { get; set; }
    [Column("start_time")] public TimeSpan StartTime { get; set; }
    [Column("end_time")] public TimeSpan EndTime { get; set; }
    [Column("classroom")] public string Classroom { get; set; } = string.Empty;
    [Column("assignment_status")] public string AssignmentStatus { get; set; } = "ASSIGNED";
    [Column("accepted_at")] public DateTime AcceptedAt { get; set; }
    [Column("assigned_by_admin_id")] public int? AssignedByAdminId { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }

    [ForeignKey(nameof(OriginalTeacherId))] public Teacher? OriginalTeacher { get; set; }
    [ForeignKey(nameof(SubstituteTeacherId))] public Teacher? SubstituteTeacher { get; set; }
    [ForeignKey(nameof(ClassId))] public ClassRoom? ClassRoom { get; set; }
    [ForeignKey(nameof(SubjectId))] public Subject? Subject { get; set; }
}

[Table("Notifications")]
public class Notification
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("user_id")] public int UserId { get; set; }
    [Required, Column("title")] public string Title { get; set; } = string.Empty;
    [Required, Column("message")] public string Message { get; set; } = string.Empty;
    [Required, Column("notification_type")] public string NotificationType { get; set; } = string.Empty;
    [Required, Column("priority")] public string Priority { get; set; } = "NORMAL";
    [Column("related_request_id")] public int? RelatedRequestId { get; set; }
    [Column("is_read")] public bool IsRead { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
}

[Table("Substitution_History")]
public class SubstitutionHistory
{
    [Key, Column("id")] public int Id { get; set; }
    [Column("substitution_request_id")] public int SubstitutionRequestId { get; set; }
    [Column("timetable_id")] public int TimetableId { get; set; }
    [Column("original_teacher_id")] public int OriginalTeacherId { get; set; }
    [Column("substitute_teacher_id")] public int? SubstituteTeacherId { get; set; }
    [Column("previous_teacher_id")] public int? PreviousTeacherId { get; set; }
    [Column("class_id")] public int ClassId { get; set; }
    [Column("subject_id")] public int SubjectId { get; set; }
    [Column("substitution_date")] public DateOnly SubstitutionDate { get; set; }
    [Column("period_number")] public int PeriodNumber { get; set; }
    [Column("request_type")] public string RequestType { get; set; } = "PLANNED";
    [Required, Column("action")] public string Action { get; set; } = string.Empty;
    [Column("details")] public string? Details { get; set; }
    [Column("action_timestamp")] public DateTime ActionTimestamp { get; set; }

    [ForeignKey(nameof(OriginalTeacherId))] public Teacher? OriginalTeacher { get; set; }
    [ForeignKey(nameof(SubstituteTeacherId))] public Teacher? SubstituteTeacher { get; set; }
    [ForeignKey(nameof(PreviousTeacherId))] public Teacher? PreviousTeacher { get; set; }
    [ForeignKey(nameof(ClassId))] public ClassRoom? ClassRoom { get; set; }
    [ForeignKey(nameof(SubjectId))] public Subject? Subject { get; set; }
}

[Table("System_Settings")]
public class SystemSetting
{
    [Key, Column("setting_key")] public string SettingKey { get; set; } = string.Empty;
    [Required, Column("setting_value")] public string SettingValue { get; set; } = string.Empty;
    [Column("description")] public string? Description { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}
