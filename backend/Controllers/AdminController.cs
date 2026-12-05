using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartClassSubstitution.Api.Data;
using SmartClassSubstitution.Api.DTOs;
using SmartClassSubstitution.Api.Models;
using SmartClassSubstitution.Api.Services;

namespace SmartClassSubstitution.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "ADMIN")]
public class AdminController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PythonEngineClient _engine;
    private readonly SignalRDispatchService _signalR;
    private readonly SecurityAuditLogger _audit;

    public AdminController(AppDbContext db, PythonEngineClient engine, SignalRDispatchService signalR, SecurityAuditLogger audit)
    {
        _db = db;
        _engine = engine;
        _signalR = signalR;
        _audit = audit;
    }

    [HttpGet("dashboard-stats")]
    public async Task<IActionResult> GetDashboardStats()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var totalTeachers = await _db.Teachers.CountAsync();
        var totalStudents = await _db.Students.CountAsync();
        var totalClasses = await _db.Classes.CountAsync();
        var teachersAbsentToday = await _db.AbsenceRequests
            .Where(a => a.AbsenceDate == today && a.Status != "CANCELLED")
            .Select(a => a.TeacherId)
            .Distinct()
            .CountAsync();

        var totalSubstitutions = await _db.SubstitutionRequests.CountAsync();
        var successfulSubstitutions = await _db.SubstitutionRequests.CountAsync(r => r.Status == "ASSIGNED");
        var pendingRequests = await _db.SubstitutionRequests.CountAsync(r => r.Status == "PENDING");
        var unassignedClasses = await _db.SubstitutionRequests.CountAsync(r => r.Status == "UNASSIGNED");
        var failedSubstitutions = await _db.SubstitutionRequests.CountAsync(r => r.Status == "UNASSIGNED" || r.Status == "CANCELLED");
        var completedSubstitutions = await _db.SubstitutionAssignments.CountAsync(a => a.AssignmentStatus == "ASSIGNED" || a.AssignmentStatus == "COMPLETED");
        var emergencyRequests = await _db.SubstitutionRequests.CountAsync(r => r.RequestType == "EMERGENCY" && r.Status == "PENDING");
        var emergencySubstitutions = await _db.SubstitutionRequests.CountAsync(r => r.RequestType == "EMERGENCY");
        var plannedSubstitutions = await _db.SubstitutionRequests.CountAsync(r => r.RequestType == "PLANNED");
        var resubstitutionCount = await _db.SubstitutionRequests.CountAsync(r => r.RequestType == "RESUBSTITUTION");

        var acceptedTimes = await _db.SubstitutionRequests
            .Where(r => r.AcceptedAt != null)
            .Select(r => new { r.CreatedAt, AcceptedAt = r.AcceptedAt!.Value })
            .ToListAsync();

        double avgAcceptanceSeconds = acceptedTimes.Count > 0
            ? Math.Round(acceptedTimes.Average(x => Math.Max(0, (x.AcceptedAt - x.CreatedAt).TotalSeconds)), 1)
            : 0;

        var recentRequests = await _db.SubstitutionRequests
            .Include(r => r.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(r => r.AssignedTeacher!).ThenInclude(t => t.User)
            .Include(r => r.ClassRoom)
            .Include(r => r.Subject)
            .OrderByDescending(r => r.CreatedAt)
            .Take(10)
            .Select(r => new
            {
                r.Id,
                r.SubstitutionDate,
                r.PeriodNumber,
                r.RequestType,
                r.Status,
                OriginalTeacher = r.OriginalTeacher!.User!.FullName,
                AssignedTeacher = r.AssignedTeacher != null ? r.AssignedTeacher.User!.FullName : null,
                ClassName = r.ClassRoom!.ClassName,
                SubjectName = r.Subject!.SubjectName,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(new
        {
            totalTeachers,
            totalStudents,
            totalClasses,
            teachersAbsentToday,
            totalSubstitutions,
            successfulSubstitutions,
            pendingRequests,
            failedSubstitutions,
            completedSubstitutions,
            emergencyRequests,
            emergencySubstitutions,
            plannedSubstitutions,
            resubstitutionCount,
            unassignedClasses,
            avgAcceptanceSeconds,
            recentRequests
        });
    }

    // --- Teachers ---
    [HttpGet("teachers")]
    public async Task<IActionResult> GetTeachers()
    {
        var list = await _db.Teachers
            .Include(t => t.User)
            .Include(t => t.Department)
            .OrderBy(t => t.Id)
            .Select(t => new
            {
                t.Id,
                t.UserId,
                t.User!.Username,
                t.User.Email,
                t.User.FullName,
                t.User.IsActive,
                t.EmployeeCode,
                t.DepartmentId,
                DepartmentName = t.Department!.Name,
                DepartmentCode = t.Department.Code,
                t.Phone,
                t.Designation,
                t.MaxDailySubstitutions
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpPost("teachers")]
    public async Task<IActionResult> CreateTeacher([FromBody] CreateTeacherDto dto)
    {
        if (await _db.Users.AnyAsync(u => u.Username == dto.Username || u.Email == dto.Email))
            return BadRequest(new { message = "Username or email already exists." });
        if (await _db.Teachers.AnyAsync(t => t.EmployeeCode == dto.EmployeeCode))
            return BadRequest(new { message = "Employee code already exists." });

        var user = new User
        {
            Username = dto.Username,
            Email = dto.Email,
            PasswordHash = PasswordHasher.HashPassword(dto.Password),
            FullName = dto.FullName,
            Role = "TEACHER",
            IsActive = true
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var teacher = new Teacher
        {
            UserId = user.Id,
            EmployeeCode = dto.EmployeeCode,
            DepartmentId = dto.DepartmentId,
            Phone = dto.Phone,
            Designation = dto.Designation,
            MaxDailySubstitutions = dto.MaxDailySubstitutions
        };
        _db.Teachers.Add(teacher);
        await _db.SaveChangesAsync();

        return Ok(new { teacher.Id, message = "Teacher created successfully." });
    }

    [HttpPut("teachers/{id:int}")]
    public async Task<IActionResult> UpdateTeacher(int id, [FromBody] UpdateTeacherDto dto)
    {
        var teacher = await _db.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Id == id);
        if (teacher == null || teacher.User == null) return NotFound();

        teacher.User.FullName = dto.FullName;
        teacher.User.Email = dto.Email;
        teacher.User.IsActive = dto.IsActive;
        teacher.DepartmentId = dto.DepartmentId;
        teacher.Phone = dto.Phone;
        teacher.Designation = dto.Designation;
        teacher.MaxDailySubstitutions = dto.MaxDailySubstitutions;

        await _db.SaveChangesAsync();
        return Ok(new { message = "Teacher updated." });
    }

    [HttpDelete("teachers/{id:int}")]
    public async Task<IActionResult> DeleteTeacher(int id)
    {
        var teacher = await _db.Teachers.Include(t => t.User).FirstOrDefaultAsync(t => t.Id == id);
        if (teacher == null) return NotFound();
        if (teacher.User != null) _db.Users.Remove(teacher.User);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Teacher deleted." });
    }

    // --- Students ---
    [HttpGet("students")]
    public async Task<IActionResult> GetStudents()
    {
        var list = await _db.Students
            .Include(s => s.User)
            .Include(s => s.ClassRoom)
            .Include(s => s.Department)
            .OrderBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.UserId,
                s.User!.Username,
                s.User.Email,
                s.User.FullName,
                s.User.IsActive,
                s.RollNumber,
                s.ClassId,
                ClassName = s.ClassRoom!.ClassName,
                s.DepartmentId,
                DepartmentCode = s.Department!.Code
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpPost("students")]
    public async Task<IActionResult> CreateStudent([FromBody] CreateStudentDto dto)
    {
        if (await _db.Users.AnyAsync(u => u.Username == dto.Username || u.Email == dto.Email))
            return BadRequest(new { message = "Username or email already exists." });
        if (await _db.Students.AnyAsync(s => s.RollNumber == dto.RollNumber))
            return BadRequest(new { message = "Roll number already exists." });

        var user = new User
        {
            Username = dto.Username,
            Email = dto.Email,
            PasswordHash = PasswordHasher.HashPassword(dto.Password),
            FullName = dto.FullName,
            Role = "STUDENT",
            IsActive = true
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var student = new Student
        {
            UserId = user.Id,
            RollNumber = dto.RollNumber,
            ClassId = dto.ClassId,
            DepartmentId = dto.DepartmentId
        };
        _db.Students.Add(student);
        await _db.SaveChangesAsync();
        return Ok(new { student.Id, message = "Student created successfully." });
    }

    [HttpDelete("students/{id:int}")]
    public async Task<IActionResult> DeleteStudent(int id)
    {
        var student = await _db.Students.Include(s => s.User).FirstOrDefaultAsync(s => s.Id == id);
        if (student == null) return NotFound();
        if (student.User != null) _db.Users.Remove(student.User);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Student deleted." });
    }

    // --- Departments, Classes, Subjects ---
    [HttpGet("departments")]
    public async Task<IActionResult> GetDepartments() => Ok(await _db.Departments.OrderBy(d => d.Name).ToListAsync());

    [HttpPost("departments")]
    public async Task<IActionResult> CreateDepartment([FromBody] DepartmentDto dto)
    {
        var dept = new Department { Name = dto.Name, Code = dto.Code };
        _db.Departments.Add(dept);
        await _db.SaveChangesAsync();
        return Ok(dept);
    }

    [HttpDelete("departments/{id:int}")]
    public async Task<IActionResult> DeleteDepartment(int id)
    {
        var d = await _db.Departments.FindAsync(id);
        if (d == null) return NotFound();
        _db.Departments.Remove(d);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Department deleted." });
    }

    [HttpGet("classes")]
    public async Task<IActionResult> GetClasses() =>
        Ok(await _db.Classes.Include(c => c.Department).OrderBy(c => c.ClassName).ToListAsync());

    [HttpPost("classes")]
    public async Task<IActionResult> CreateClass([FromBody] ClassDto dto)
    {
        var cls = new ClassRoom
        {
            ClassName = dto.ClassName,
            Section = dto.Section,
            Semester = dto.Semester,
            DepartmentId = dto.DepartmentId,
            DefaultRoom = dto.DefaultRoom
        };
        _db.Classes.Add(cls);
        await _db.SaveChangesAsync();
        return Ok(cls);
    }

    [HttpDelete("classes/{id:int}")]
    public async Task<IActionResult> DeleteClass(int id)
    {
        var c = await _db.Classes.FindAsync(id);
        if (c == null) return NotFound();
        _db.Classes.Remove(c);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Class deleted." });
    }

    [HttpGet("subjects")]
    public async Task<IActionResult> GetSubjects() =>
        Ok(await _db.Subjects.Include(s => s.Department).OrderBy(s => s.SubjectCode).ToListAsync());

    [HttpPost("subjects")]
    public async Task<IActionResult> CreateSubject([FromBody] SubjectDto dto)
    {
        var subj = new Subject
        {
            SubjectCode = dto.SubjectCode,
            SubjectName = dto.SubjectName,
            DepartmentId = dto.DepartmentId
        };
        _db.Subjects.Add(subj);
        await _db.SaveChangesAsync();
        return Ok(subj);
    }

    [HttpDelete("subjects/{id:int}")]
    public async Task<IActionResult> DeleteSubject(int id)
    {
        var s = await _db.Subjects.FindAsync(id);
        if (s == null) return NotFound();
        _db.Subjects.Remove(s);
        await _db.SaveChangesAsync();
        return Ok(new { message = "Subject deleted." });
    }

    // --- Availability, Absences, Requests, Manual Assign ---
    [HttpGet("availability")]
    public async Task<IActionResult> CheckAvailability([FromQuery] DateOnly date, [FromQuery] int periodNumber, [FromQuery] int? subjectId)
    {
        var res = await _engine.GetAvailabilityAsync(date, periodNumber, subjectId);
        return Ok(res);
    }

    [HttpGet("absences")]
    public async Task<IActionResult> GetAbsences()
    {
        var list = await _db.AbsenceRequests
            .Include(a => a.Teacher!).ThenInclude(t => t.User)
            .OrderByDescending(a => a.AbsenceDate)
            .ThenByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.Id,
                a.TeacherId,
                TeacherName = a.Teacher!.User!.FullName,
                a.AbsenceDate,
                a.Reason,
                a.RequestType,
                a.Status,
                a.CreatedAt
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpGet("substitution-requests")]
    public async Task<IActionResult> GetSubstitutionRequests([FromQuery] string? type = null, [FromQuery] string? status = null)
    {
        var query = _db.SubstitutionRequests
            .Include(r => r.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(r => r.AssignedTeacher!).ThenInclude(t => t.User)
            .Include(r => r.PreviousSubstitute!).ThenInclude(t => t.User)
            .Include(r => r.ClassRoom)
            .Include(r => r.Subject)
            .AsQueryable();

        if (!string.IsNullOrEmpty(type))
            query = query.Where(r => r.RequestType == type);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(r => r.Status == status);

        var list = await query
            .OrderByDescending(r => r.Priority)
            .ThenByDescending(r => r.CreatedAt)
            .Select(r => new
            {
                r.Id,
                r.SubstitutionDate,
                r.PeriodNumber,
                StartTime = r.StartTime.ToString(@"hh\:mm"),
                EndTime = r.EndTime.ToString(@"hh\:mm"),
                r.Classroom,
                r.RequestType,
                r.Priority,
                r.Status,
                r.Reason,
                r.ClassId,
                ClassName = r.ClassRoom!.ClassName,
                r.SubjectId,
                SubjectName = r.Subject!.SubjectName,
                r.OriginalTeacherId,
                OriginalTeacherName = r.OriginalTeacher!.User!.FullName,
                PreviousSubstituteName = r.PreviousSubstitute != null ? r.PreviousSubstitute.User!.FullName : null,
                r.AssignedTeacherId,
                AssignedTeacherName = r.AssignedTeacher != null ? r.AssignedTeacher.User!.FullName : null,
                r.AcceptedAt,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(list);
    }

    [HttpPost("substitution-requests/{id:int}/manual-assign")]
    public async Task<IActionResult> ManualAssign(int id, [FromBody] ManualAssignRequestDto dto)
    {
        var adminUserId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var req = await _db.SubstitutionRequests.FindAsync(id);
        if (req == null) return NotFound();

        var result = await _engine.PostAsync("/api/engine/manual-assign", new
        {
            request_id = id,
            new_teacher_id = dto.NewTeacherId,
            admin_user_id = adminUserId,
            is_override = dto.IsOverride
        });

        await _signalR.DispatchFromEngineResultAsync(result, req.ClassId);
        _audit.LogAdminOperation(
            adminUserId.ToString(),
            dto.IsOverride ? "OVERRIDE_ASSIGNMENT" : "MANUAL_ASSIGNMENT",
            $"Request#{id}",
            $"NewTeacherId={dto.NewTeacherId}");
        return Ok(result);
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetHistory()
    {
        var list = await _db.SubstitutionHistory
            .Include(h => h.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(h => h.SubstituteTeacher!).ThenInclude(t => t.User)
            .Include(h => h.PreviousTeacher!).ThenInclude(t => t.User)
            .Include(h => h.ClassRoom)
            .Include(h => h.Subject)
            .OrderByDescending(h => h.ActionTimestamp)
            .Take(200)
            .Select(h => new
            {
                h.Id,
                h.SubstitutionRequestId,
                h.SubstitutionDate,
                h.PeriodNumber,
                h.RequestType,
                h.Action,
                h.Details,
                h.ActionTimestamp,
                ClassName = h.ClassRoom!.ClassName,
                SubjectName = h.Subject!.SubjectName,
                OriginalTeacher = h.OriginalTeacher!.User!.FullName,
                SubstituteTeacher = h.SubstituteTeacher != null ? h.SubstituteTeacher.User!.FullName : null,
                PreviousTeacher = h.PreviousTeacher != null ? h.PreviousTeacher.User!.FullName : null
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpGet("notifications")]
    public async Task<IActionResult> GetAllNotifications()
    {
        var list = await _db.Notifications
            .OrderByDescending(n => n.CreatedAt)
            .Take(100)
            .ToListAsync();
        return Ok(list);
    }

    [HttpGet("reports")]
    public async Task<IActionResult> GetReports()
    {
        var byTeacher = await _db.SubstitutionAssignments
            .Where(a => a.AssignmentStatus == "ASSIGNED" || a.AssignmentStatus == "COMPLETED")
            .Include(a => a.SubstituteTeacher!).ThenInclude(t => t.User)
            .GroupBy(a => new { a.SubstituteTeacherId, a.SubstituteTeacher!.User!.FullName })
            .Select(g => new { TeacherName = g.Key.FullName, TotalSubstitutions = g.Count() })
            .OrderByDescending(x => x.TotalSubstitutions)
            .ToListAsync();

        var byType = await _db.SubstitutionRequests
            .GroupBy(r => r.RequestType)
            .Select(g => new { RequestType = g.Key, Count = g.Count() })
            .ToListAsync();

        var byStatus = await _db.SubstitutionRequests
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();

        return Ok(new { byTeacher, byType, byStatus });
    }

    [HttpGet("settings")]
    public async Task<IActionResult> GetSettings()
    {
        return Ok(await _db.SystemSettings.ToListAsync());
    }

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSetting([FromBody] SettingUpdateDto dto)
    {
        var setting = await _db.SystemSettings.FindAsync(dto.SettingKey);
        if (setting == null)
        {
            setting = new SystemSetting { SettingKey = dto.SettingKey, SettingValue = dto.SettingValue };
            _db.SystemSettings.Add(setting);
        }
        else
        {
            setting.SettingValue = dto.SettingValue;
            setting.UpdatedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
        return Ok(setting);
    }
}
