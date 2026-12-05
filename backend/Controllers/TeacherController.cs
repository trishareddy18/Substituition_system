using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartClassSubstitution.Api.Data;
using SmartClassSubstitution.Api.DTOs;
using SmartClassSubstitution.Api.Services;

namespace SmartClassSubstitution.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "TEACHER")]
public class TeacherController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly PythonEngineClient _engine;
    private readonly SignalRDispatchService _signalR;
    private readonly SecurityAuditLogger _audit;

    public TeacherController(AppDbContext db, PythonEngineClient engine, SignalRDispatchService signalR, SecurityAuditLogger audit)
    {
        _db = db;
        _engine = engine;
        _signalR = signalR;
        _audit = audit;
    }

    private int GetTeacherId() => int.Parse(User.FindFirstValue("teacher_id")!);

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard([FromQuery] DateOnly? date = null)
    {
        var teacherId = GetTeacherId();
        var targetDate = date ?? DateOnly.FromDateTime(DateTime.Today);
        var dayName = targetDate.DayOfWeek.ToString();

        var mySchedule = await _db.Timetables
            .Where(t => t.TeacherId == teacherId && t.DayOfWeek == dayName && t.IsActive)
            .Include(t => t.Subject)
            .Include(t => t.ClassRoom)
            .OrderBy(t => t.PeriodNumber)
            .Select(t => new
            {
                t.Id,
                t.PeriodNumber,
                StartTime = t.StartTime.ToString(@"hh\:mm"),
                EndTime = t.EndTime.ToString(@"hh\:mm"),
                t.Classroom,
                t.ClassId,
                ClassName = t.ClassRoom!.ClassName,
                t.SubjectId,
                SubjectName = t.Subject!.SubjectName
            })
            .ToListAsync();

        var pendingInvitations = await _db.SubstitutionResponses
            .Where(r => r.TeacherId == teacherId && r.ResponseStatus == "PENDING" && r.SubstitutionRequest!.Status == "PENDING")
            .Include(r => r.SubstitutionRequest!).ThenInclude(sr => sr.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(r => r.SubstitutionRequest!).ThenInclude(sr => sr.ClassRoom)
            .Include(r => r.SubstitutionRequest!).ThenInclude(sr => sr.Subject)
            .OrderByDescending(r => r.SubstitutionRequest!.Priority)
            .ThenBy(r => r.SubstitutionRequest!.SubstitutionDate)
            .Select(r => new
            {
                RequestId = r.SubstitutionRequestId,
                r.SubstitutionRequest!.SubstitutionDate,
                r.SubstitutionRequest.PeriodNumber,
                StartTime = r.SubstitutionRequest.StartTime.ToString(@"hh\:mm"),
                EndTime = r.SubstitutionRequest.EndTime.ToString(@"hh\:mm"),
                r.SubstitutionRequest.Classroom,
                r.SubstitutionRequest.RequestType,
                r.SubstitutionRequest.Priority,
                r.SubstitutionRequest.Reason,
                ClassName = r.SubstitutionRequest.ClassRoom!.ClassName,
                SubjectName = r.SubstitutionRequest.Subject!.SubjectName,
                OriginalTeacherName = r.SubstitutionRequest.OriginalTeacher!.User!.FullName
            })
            .ToListAsync();

        var acceptedSubstitutions = await _db.SubstitutionAssignments
            .Where(a => a.SubstituteTeacherId == teacherId && a.AssignmentStatus == "ASSIGNED")
            .Include(a => a.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(a => a.ClassRoom)
            .Include(a => a.Subject)
            .OrderBy(a => a.SubstitutionDate)
            .ThenBy(a => a.PeriodNumber)
            .Select(a => new
            {
                AssignmentId = a.Id,
                a.SubstitutionRequestId,
                a.SubstitutionDate,
                a.PeriodNumber,
                StartTime = a.StartTime.ToString(@"hh\:mm"),
                EndTime = a.EndTime.ToString(@"hh\:mm"),
                a.Classroom,
                ClassName = a.ClassRoom!.ClassName,
                SubjectName = a.Subject!.SubjectName,
                OriginalTeacherName = a.OriginalTeacher!.User!.FullName,
                a.AcceptedAt
            })
            .ToListAsync();

        var myAbsences = await _db.AbsenceRequests
            .Where(a => a.TeacherId == teacherId)
            .OrderByDescending(a => a.AbsenceDate)
            .Take(10)
            .ToListAsync();

        return Ok(new
        {
            targetDate,
            dayName,
            mySchedule,
            pendingInvitations,
            acceptedSubstitutions,
            myAbsences
        });
    }

    [HttpPost("planned-absence")]
    public async Task<IActionResult> ReportPlannedAbsence([FromBody] PlannedAbsenceRequestDto dto)
    {
        var teacherId = GetTeacherId();
        var result = await _engine.PostAsync("/api/engine/planned-absence", new
        {
            teacher_id = teacherId,
            absence_date = dto.AbsenceDate.ToString("yyyy-MM-dd"),
            reason = dto.Reason
        });
        await _signalR.DispatchFromEngineResultAsync(result);
        _audit.LogSubstitutionEvent(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TEACHER", "PLANNED_ABSENCE", $"Date={dto.AbsenceDate:yyyy-MM-dd}");
        return Ok(result);
    }

    [HttpPost("emergency-substitution")]
    public async Task<IActionResult> RequestEmergency([FromBody] EmergencySubRequestDto dto)
    {
        var teacherId = GetTeacherId();
        var result = await _engine.PostAsync("/api/engine/emergency", new
        {
            teacher_id = teacherId,
            substitution_date = dto.SubstitutionDate.ToString("yyyy-MM-dd"),
            period_number = dto.PeriodNumber,
            class_id = dto.ClassId,
            subject_id = dto.SubjectId,
            reason = dto.Reason
        });
        await _signalR.DispatchFromEngineResultAsync(result);
        _audit.LogSubstitutionEvent(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TEACHER", "EMERGENCY_SUBSTITUTION", $"Date={dto.SubstitutionDate:yyyy-MM-dd}, Period={dto.PeriodNumber}");
        return Ok(result);
    }

    [HttpPost("resubstitution")]
    public async Task<IActionResult> RequestResubstitution([FromBody] ResubRequestDto dto)
    {
        var teacherId = GetTeacherId();
        var result = await _engine.PostAsync("/api/engine/resubstitution", new
        {
            teacher_id = teacherId,
            assignment_id = dto.AssignmentId,
            reason = dto.Reason
        });
        await _signalR.DispatchFromEngineResultAsync(result);
        _audit.LogSubstitutionEvent(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TEACHER", "RESUBSTITUTION", $"Assignment#{dto.AssignmentId}");
        return Ok(result);
    }

    [HttpPost("requests/{requestId:int}/accept")]
    public async Task<IActionResult> AcceptRequest(int requestId)
    {
        var teacherId = GetTeacherId();
        var result = await _engine.PostAsync("/api/engine/accept", new
        {
            request_id = requestId,
            teacher_id = teacherId
        });

        int? classId = result.TryGetProperty("class_id", out var cid) && cid.ValueKind == System.Text.Json.JsonValueKind.Number
            ? cid.GetInt32()
            : null;
        await _signalR.DispatchFromEngineResultAsync(result, classId);
        _audit.LogSubstitutionEvent(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TEACHER", "ACCEPT_FCFS", $"Request#{requestId}");
        return Ok(result);
    }

    [HttpPost("requests/{requestId:int}/reject")]
    public async Task<IActionResult> RejectRequest(int requestId)
    {
        var teacherId = GetTeacherId();
        var result = await _engine.PostAsync("/api/engine/reject", new
        {
            request_id = requestId,
            teacher_id = teacherId
        });
        await _signalR.DispatchFromEngineResultAsync(result);
        _audit.LogSubstitutionEvent(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TEACHER", "REJECT_REQUEST", $"Request#{requestId}");
        return Ok(result);
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetMyHistory()
    {
        var teacherId = GetTeacherId();
        var list = await _db.SubstitutionHistory
            .Where(h => h.OriginalTeacherId == teacherId || h.SubstituteTeacherId == teacherId || h.PreviousTeacherId == teacherId)
            .Include(h => h.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(h => h.SubstituteTeacher!).ThenInclude(t => t.User)
            .Include(h => h.ClassRoom)
            .Include(h => h.Subject)
            .OrderByDescending(h => h.ActionTimestamp)
            .Take(100)
            .Select(h => new
            {
                h.Id,
                h.SubstitutionDate,
                h.PeriodNumber,
                h.RequestType,
                h.Action,
                h.Details,
                h.ActionTimestamp,
                ClassName = h.ClassRoom!.ClassName,
                SubjectName = h.Subject!.SubjectName,
                OriginalTeacher = h.OriginalTeacher!.User!.FullName,
                SubstituteTeacher = h.SubstituteTeacher != null ? h.SubstituteTeacher.User!.FullName : null
            })
            .ToListAsync();
        return Ok(list);
    }
}
