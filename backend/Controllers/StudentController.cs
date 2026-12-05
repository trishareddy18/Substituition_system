using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartClassSubstitution.Api.Data;

namespace SmartClassSubstitution.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "STUDENT")]
public class StudentController : ControllerBase
{
    private readonly AppDbContext _db;

    public StudentController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date = null)
    {
        var classId = int.Parse(User.FindFirstValue("class_id")!);
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.Today);
        var dayName = targetDate.DayOfWeek.ToString();

        var classInfo = await _db.Classes.FindAsync(classId);

        var masterEntries = await _db.Timetables
            .Where(t => t.ClassId == classId && t.DayOfWeek == dayName && t.IsActive)
            .Include(t => t.Teacher!).ThenInclude(tr => tr.User)
            .Include(t => t.Subject)
            .OrderBy(t => t.PeriodNumber)
            .ToListAsync();

        var assignments = await _db.SubstitutionAssignments
            .Where(a => a.ClassId == classId && a.SubstitutionDate == targetDate && a.AssignmentStatus == "ASSIGNED")
            .Include(a => a.SubstituteTeacher!).ThenInclude(tr => tr.User)
            .ToListAsync();

        var pendingReqs = await _db.SubstitutionRequests
            .Where(r => r.ClassId == classId && r.SubstitutionDate == targetDate && (r.Status == "PENDING" || r.Status == "UNASSIGNED"))
            .ToListAsync();

        var todayTimetable = masterEntries.Select(t =>
        {
            var sub = assignments.FirstOrDefault(a => a.PeriodNumber == t.PeriodNumber);
            var pend = pendingReqs.FirstOrDefault(r => r.PeriodNumber == t.PeriodNumber);
            return new
            {
                t.PeriodNumber,
                StartTime = t.StartTime.ToString(@"hh\:mm"),
                EndTime = t.EndTime.ToString(@"hh\:mm"),
                t.Classroom,
                SubjectName = t.Subject!.SubjectName,
                SubjectCode = t.Subject.SubjectCode,
                OriginalTeacherName = t.Teacher!.User!.FullName,
                IsSubstituted = sub != null,
                SubstituteTeacherName = sub?.SubstituteTeacher?.User?.FullName,
                SubstitutionStatus = sub != null ? "ASSIGNED" : (pend != null ? pend.Status : "REGULAR")
            };
        });

        var recentChanges = await _db.SubstitutionAssignments
            .Where(a => a.ClassId == classId && a.SubstitutionDate >= DateOnly.FromDateTime(DateTime.Today.AddDays(-3)))
            .Include(a => a.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(a => a.SubstituteTeacher!).ThenInclude(t => t.User)
            .Include(a => a.Subject)
            .OrderByDescending(a => a.AcceptedAt)
            .Take(10)
            .Select(a => new
            {
                a.SubstitutionDate,
                a.PeriodNumber,
                SubjectName = a.Subject!.SubjectName,
                OriginalTeacherName = a.OriginalTeacher!.User!.FullName,
                SubstituteTeacherName = a.SubstituteTeacher!.User!.FullName,
                a.Classroom,
                a.AssignmentStatus,
                a.AcceptedAt
            })
            .ToListAsync();

        return Ok(new
        {
            className = classInfo?.ClassName,
            targetDate,
            dayName,
            todayTimetable,
            recentChanges
        });
    }

    [HttpGet("weekly-timetable")]
    public async Task<IActionResult> GetWeeklyTimetable()
    {
        var classId = int.Parse(User.FindFirstValue("class_id")!);
        var entries = await _db.Timetables
            .Where(t => t.ClassId == classId && t.IsActive)
            .Include(t => t.Teacher!).ThenInclude(tr => tr.User)
            .Include(t => t.Subject)
            .OrderBy(t => t.DayOfWeek)
            .ThenBy(t => t.PeriodNumber)
            .Select(t => new
            {
                t.DayOfWeek,
                t.PeriodNumber,
                StartTime = t.StartTime.ToString(@"hh\:mm"),
                EndTime = t.EndTime.ToString(@"hh\:mm"),
                t.Classroom,
                SubjectName = t.Subject!.SubjectName,
                TeacherName = t.Teacher!.User!.FullName
            })
            .ToListAsync();
        return Ok(entries);
    }
}
