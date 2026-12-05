namespace SmartClassSubstitution.Api.DTOs;

public record LoginRequest(string Username, string Password);

public record LoginResponse(
    string Token,
    int UserId,
    string Username,
    string FullName,
    string Role,
    int? TeacherId,
    int? StudentId,
    int? ClassId,
    string? ClassName
);

public record CreateTeacherDto(
    string Username,
    string Email,
    string Password,
    string FullName,
    string EmployeeCode,
    int DepartmentId,
    string? Phone,
    string Designation,
    int MaxDailySubstitutions = 3
);

public record UpdateTeacherDto(
    string FullName,
    string Email,
    int DepartmentId,
    string? Phone,
    string Designation,
    int MaxDailySubstitutions,
    bool IsActive
);

public record CreateStudentDto(
    string Username,
    string Email,
    string Password,
    string FullName,
    string RollNumber,
    int ClassId,
    int DepartmentId
);

public record UpdateStudentDto(
    string FullName,
    string Email,
    int ClassId,
    int DepartmentId,
    bool IsActive
);

public record DepartmentDto(string Name, string Code);
public record ClassDto(string ClassName, string Section, int Semester, int DepartmentId, string DefaultRoom);
public record SubjectDto(string SubjectCode, string SubjectName, int DepartmentId);

public record TimetableEntryDto(
    int TeacherId,
    int SubjectId,
    int ClassId,
    string DayOfWeek,
    int PeriodNumber,
    string StartTime,
    string EndTime,
    string Classroom
);

public record PlannedAbsenceRequestDto(DateOnly AbsenceDate, string? Reason);
public record EmergencySubRequestDto(DateOnly SubstitutionDate, int PeriodNumber, int? ClassId, int? SubjectId, string? Reason);
public record ResubRequestDto(int AssignmentId, string? Reason);
public record ManualAssignRequestDto(int NewTeacherId, bool IsOverride);
public record SettingUpdateDto(string SettingKey, string SettingValue);
