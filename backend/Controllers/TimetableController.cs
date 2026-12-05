using System.Security.Claims;
using ClosedXML.Excel;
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
[Authorize]
public class TimetableController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly SecurityAuditLogger _audit;
    private static readonly HashSet<string> ValidDays = new(StringComparer.OrdinalIgnoreCase)
    {
        "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"
    };

    public TimetableController(AppDbContext db, SecurityAuditLogger audit)
    {
        _db = db;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> GetTimetable(
        [FromQuery] int? classId = null,
        [FromQuery] int? teacherId = null,
        [FromQuery] string? dayOfWeek = null,
        [FromQuery] DateOnly? date = null)
    {
        // Strict Role-Based IDOR Protection
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = User.FindFirstValue(ClaimTypes.Role);
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (role == "STUDENT")
        {
            if (!int.TryParse(User.FindFirstValue("class_id"), out int myClassId))
                return Forbid();

            if ((classId.HasValue && classId.Value != myClassId) || teacherId.HasValue)
            {
                _audit.LogAuthorizationFailure(userId, role, Request.Path, Request.Method, ip);
                return Forbid();
            }
            classId = myClassId;
        }
        else if (role == "TEACHER")
        {
            if (!int.TryParse(User.FindFirstValue("teacher_id"), out int myTeacherId))
                return Forbid();

            if (teacherId.HasValue && teacherId.Value != myTeacherId)
            {
                _audit.LogAuthorizationFailure(userId, role, Request.Path, Request.Method, ip);
                return Forbid();
            }
            if (!classId.HasValue && !teacherId.HasValue)
                teacherId = myTeacherId;
            else if (classId.HasValue)
            {
                // Teachers may only query their own timetable, not arbitrary classes
                _audit.LogAuthorizationFailure(userId, role, Request.Path, Request.Method, ip);
                return Forbid();
            }
        }

        var effectiveDay = dayOfWeek;
        if (date.HasValue)
            effectiveDay = date.Value.DayOfWeek.ToString();

        var query = _db.Timetables
            .Where(t => t.IsActive)
            .Include(t => t.Teacher!).ThenInclude(tr => tr.User)
            .Include(t => t.Subject)
            .Include(t => t.ClassRoom)
            .AsQueryable();

        if (classId.HasValue) query = query.Where(t => t.ClassId == classId.Value);
        if (teacherId.HasValue) query = query.Where(t => t.TeacherId == teacherId.Value);
        if (!string.IsNullOrEmpty(effectiveDay)) query = query.Where(t => t.DayOfWeek == effectiveDay);

        var entries = await query
            .OrderBy(t => t.DayOfWeek)
            .ThenBy(t => t.PeriodNumber)
            .ToListAsync();

        var assignments = new List<SubstitutionAssignment>();
        if (date.HasValue)
        {
            assignments = await _db.SubstitutionAssignments
                .Where(a => a.SubstitutionDate == date.Value && a.AssignmentStatus == "ASSIGNED")
                .Include(a => a.SubstituteTeacher!).ThenInclude(tr => tr.User)
                .ToListAsync();
        }

        var result = entries.Select(t =>
        {
            var sub = date.HasValue
                ? assignments.FirstOrDefault(a => a.ClassId == t.ClassId && a.PeriodNumber == t.PeriodNumber)
                : null;

            return new
            {
                t.Id,
                t.TeacherId,
                OriginalTeacherName = t.Teacher!.User!.FullName,
                t.SubjectId,
                SubjectName = t.Subject!.SubjectName,
                SubjectCode = t.Subject.SubjectCode,
                t.ClassId,
                ClassName = t.ClassRoom!.ClassName,
                t.DayOfWeek,
                t.PeriodNumber,
                StartTime = t.StartTime.ToString(@"hh\:mm"),
                EndTime = t.EndTime.ToString(@"hh\:mm"),
                t.Classroom,
                IsSubstituted = sub != null,
                SubstituteTeacherId = sub?.SubstituteTeacherId,
                SubstituteTeacherName = sub?.SubstituteTeacher?.User?.FullName
            };
        });

        return Ok(result);
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> AddEntry([FromBody] TimetableEntryDto dto)
    {
        if (!ValidDays.Contains(dto.DayOfWeek) || dto.PeriodNumber < 1 || dto.PeriodNumber > 8)
            return BadRequest(new { message = "Invalid day of week or period number (1-8)." });

        if (!TimeSpan.TryParse(dto.StartTime, out var st) || !TimeSpan.TryParse(dto.EndTime, out var et) || et <= st)
            return BadRequest(new { message = "Invalid start/end time." });

        var teacherConflict = await _db.Timetables.AnyAsync(t =>
            t.IsActive && t.TeacherId == dto.TeacherId && t.DayOfWeek == dto.DayOfWeek && t.PeriodNumber == dto.PeriodNumber);
        if (teacherConflict)
            return BadRequest(new { message = "Teacher already has a class scheduled in this period." });

        var classConflict = await _db.Timetables.AnyAsync(t =>
            t.IsActive && t.ClassId == dto.ClassId && t.DayOfWeek == dto.DayOfWeek && t.PeriodNumber == dto.PeriodNumber);
        if (classConflict)
            return BadRequest(new { message = "Class already has a subject scheduled in this period." });

        var entry = new Timetable
        {
            TeacherId = dto.TeacherId,
            SubjectId = dto.SubjectId,
            ClassId = dto.ClassId,
            DayOfWeek = dto.DayOfWeek,
            PeriodNumber = dto.PeriodNumber,
            StartTime = st,
            EndTime = et,
            Classroom = SanitizeCell(dto.Classroom),
            IsActive = true
        };
        _db.Timetables.Add(entry);
        await _db.SaveChangesAsync();

        _audit.LogAdminOperation(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TIMETABLE_ADD", $"Timetable#{entry.Id}", $"Class={dto.ClassId}, Day={dto.DayOfWeek}, P={dto.PeriodNumber}");
        return Ok(new { entry.Id, message = "Timetable entry added." });
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> UpdateEntry(int id, [FromBody] TimetableEntryDto dto)
    {
        if (!ValidDays.Contains(dto.DayOfWeek) || dto.PeriodNumber < 1 || dto.PeriodNumber > 8)
            return BadRequest(new { message = "Invalid day of week or period number." });

        if (!TimeSpan.TryParse(dto.StartTime, out var st) || !TimeSpan.TryParse(dto.EndTime, out var et) || et <= st)
            return BadRequest(new { message = "Invalid start/end time." });

        var entry = await _db.Timetables.FindAsync(id);
        if (entry == null) return NotFound();

        entry.TeacherId = dto.TeacherId;
        entry.SubjectId = dto.SubjectId;
        entry.ClassId = dto.ClassId;
        entry.DayOfWeek = dto.DayOfWeek;
        entry.PeriodNumber = dto.PeriodNumber;
        entry.StartTime = st;
        entry.EndTime = et;
        entry.Classroom = SanitizeCell(dto.Classroom);

        await _db.SaveChangesAsync();
        _audit.LogAdminOperation(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TIMETABLE_UPDATE", $"Timetable#{id}", $"Day={dto.DayOfWeek}, P={dto.PeriodNumber}");
        return Ok(new { message = "Timetable entry updated." });
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> DeleteEntry(int id)
    {
        var entry = await _db.Timetables.FindAsync(id);
        if (entry == null) return NotFound();
        _db.Timetables.Remove(entry);
        await _db.SaveChangesAsync();
        _audit.LogAdminOperation(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TIMETABLE_DELETE", $"Timetable#{id}", "Deleted entry");
        return Ok(new { message = "Timetable entry deleted." });
    }

    [HttpPost("upload")]
    [Authorize(Roles = "ADMIN")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> UploadTimetable(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please upload a valid CSV or Excel (.xlsx) file." });

        if (file.Length > 5 * 1024 * 1024)
            return BadRequest(new { message = "File size exceeds 5 MB limit." });

        var safeName = Path.GetFileName(file.FileName);
        var ext = Path.GetExtension(safeName).ToLowerInvariant();
        if (ext != ".csv" && ext != ".xlsx")
            return BadRequest(new { message = "Unsupported file format. Only .csv and .xlsx are allowed." });

        var teachers = await _db.Teachers.ToDictionaryAsync(t => t.EmployeeCode.ToUpper(), t => t.Id);
        var subjects = await _db.Subjects.ToDictionaryAsync(s => s.SubjectCode.ToUpper(), s => s.Id);
        var classes = await _db.Classes.ToDictionaryAsync(c => c.ClassName.ToUpper(), c => c.Id);

        int inserted = 0;
        var errors = new List<string>();
        var rows = new List<(string empCode, string subjCode, string className, string day, int period, string start, string end, string room)>();
        const int MaxRows = 2000;

        if (ext == ".csv")
        {
            using var stream = file.OpenReadStream();
            // Reject binary files masquerading as .csv
            var probe = new byte[Math.Min(512, (int)file.Length)];
            int readBytes = await stream.ReadAsync(probe);
            if (probe.Take(readBytes).Any(b => b == 0))
                return BadRequest(new { message = "Invalid CSV file: binary content detected." });
            stream.Position = 0;

            using var reader = new StreamReader(stream);
            _ = await reader.ReadLineAsync(); // skip header
            int lineNum = 1;
            while (await reader.ReadLineAsync() is { } line)
            {
                lineNum++;
                if (rows.Count >= MaxRows) { errors.Add($"Max row limit ({MaxRows}) reached."); break; }
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cols = line.Split(',').Select(c => SanitizeCell(c.Trim())).ToArray();
                if (cols.Length < 8) { errors.Add($"Line {lineNum}: expected 8 columns."); continue; }
                if (!int.TryParse(cols[4], out int p) || p < 1 || p > 8) { errors.Add($"Line {lineNum}: invalid period."); continue; }
                if (!ValidDays.Contains(cols[3])) { errors.Add($"Line {lineNum}: invalid day '{cols[3]}'."); continue; }
                rows.Add((cols[0], cols[1], cols[2], cols[3], p, cols[5], cols[6], cols[7]));
            }
        }
        else // .xlsx
        {
            using var stream = file.OpenReadStream();
            var header = new byte[4];
            if (await stream.ReadAsync(header) < 4 || header[0] != 0x50 || header[1] != 0x4B)
                return BadRequest(new { message = "Invalid Excel (.xlsx) file signature." });
            stream.Position = 0;

            try
            {
                using var wb = new XLWorkbook(stream);
                var ws = wb.Worksheet(1);
                foreach (var row in ws.RowsUsed().Skip(1))
                {
                    if (rows.Count >= MaxRows) { errors.Add($"Max row limit ({MaxRows}) reached."); break; }
                    var emp = SanitizeCell(row.Cell(1).GetString().Trim());
                    var subj = SanitizeCell(row.Cell(2).GetString().Trim());
                    var cls = SanitizeCell(row.Cell(3).GetString().Trim());
                    var day = SanitizeCell(row.Cell(4).GetString().Trim());
                    if (!int.TryParse(row.Cell(5).GetString().Trim(), out int p) || p < 1 || p > 8) continue;
                    if (!ValidDays.Contains(day)) continue;
                    var st = row.Cell(6).GetString().Trim();
                    var et = row.Cell(7).GetString().Trim();
                    var rm = SanitizeCell(row.Cell(8).GetString().Trim());
                    rows.Add((emp, subj, cls, day, p, st, et, rm));
                }
            }
            catch
            {
                return BadRequest(new { message = "Corrupted or invalid Excel (.xlsx) workbook." });
            }
        }

        foreach (var r in rows)
        {
            if (!teachers.TryGetValue(r.empCode.ToUpper(), out int tid)) { errors.Add($"Unknown teacher {r.empCode}"); continue; }
            if (!subjects.TryGetValue(r.subjCode.ToUpper(), out int sid)) { errors.Add($"Unknown subject {r.subjCode}"); continue; }
            if (!classes.TryGetValue(r.className.ToUpper(), out int cid)) { errors.Add($"Unknown class {r.className}"); continue; }
            if (!TimeSpan.TryParse(r.start, out var st) || !TimeSpan.TryParse(r.end, out var et) || et <= st)
            {
                errors.Add($"Invalid time {r.start}-{r.end}");
                continue;
            }

            var exists = await _db.Timetables.AnyAsync(t =>
                t.IsActive && t.ClassId == cid && t.DayOfWeek == r.day && t.PeriodNumber == r.period);
            if (!exists)
            {
                _db.Timetables.Add(new Timetable
                {
                    TeacherId = tid,
                    SubjectId = sid,
                    ClassId = cid,
                    DayOfWeek = r.day,
                    PeriodNumber = r.period,
                    StartTime = st,
                    EndTime = et,
                    Classroom = r.room,
                    IsActive = true
                });
                inserted++;
            }
        }

        await _db.SaveChangesAsync();
        _audit.LogAdminOperation(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", "TIMETABLE_UPLOAD", safeName, $"Inserted={inserted}, Errors={errors.Count}");
        return Ok(new { inserted, errors, message = $"Imported {inserted} timetable entries." });
    }

    private static string SanitizeCell(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        // Neutralize CSV formula injection prefixes
        if (value.StartsWith('=') || value.StartsWith('+') || value.StartsWith('-') || value.StartsWith('@'))
            return "'" + value;
        return value;
    }
}
