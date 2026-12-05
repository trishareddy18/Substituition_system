using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClassSubstitution.Web.Services;

namespace SmartClassSubstitution.Web.Controllers;

[Authorize(Roles = "ADMIN")]
public class AdminController : Controller
{
    private readonly ApiClientService _api;

    public AdminController(ApiClientService api) => _api = api;

    public async Task<IActionResult> Dashboard()
    {
        var (_, stats, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/dashboard-stats");
        ViewBag.Stats = stats;
        return View();
    }

    public async Task<IActionResult> Teachers()
    {
        var (_, teachers, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/teachers");
        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        ViewBag.Teachers = teachers;
        ViewBag.Departments = depts;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> CreateTeacher(string username, string email, string password, string fullName, string employeeCode, int departmentId, string? phone, string designation)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/admin/teachers", new
        {
            username, email, password, fullName, employeeCode, departmentId, phone, designation, maxDailySubstitutions = 3
        });
        TempData[ok ? "Success" : "Error"] = ok ? "Teacher added successfully." : err;
        return RedirectToAction(nameof(Teachers));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTeacher(int id)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Delete, $"/api/admin/teachers/{id}");
        TempData[ok ? "Success" : "Error"] = ok ? "Teacher deleted." : err;
        return RedirectToAction(nameof(Teachers));
    }

    public async Task<IActionResult> Students()
    {
        var (_, students, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/students");
        var (_, classes, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/classes");
        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        ViewBag.Students = students;
        ViewBag.Classes = classes;
        ViewBag.Departments = depts;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> CreateStudent(string username, string email, string password, string fullName, string rollNumber, int classId, int departmentId)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/admin/students", new
        {
            username, email, password, fullName, rollNumber, classId, departmentId
        });
        TempData[ok ? "Success" : "Error"] = ok ? "Student added successfully." : err;
        return RedirectToAction(nameof(Students));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteStudent(int id)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Delete, $"/api/admin/students/{id}");
        TempData[ok ? "Success" : "Error"] = ok ? "Student deleted." : err;
        return RedirectToAction(nameof(Students));
    }

    public async Task<IActionResult> Departments()
    {
        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        ViewBag.Departments = depts;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> CreateDepartment(string name, string code)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/admin/departments", new { name, code });
        TempData[ok ? "Success" : "Error"] = ok ? "Department added." : err;
        return RedirectToAction(nameof(Departments));
    }

    public async Task<IActionResult> Classes()
    {
        var (_, classes, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/classes");
        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        ViewBag.Classes = classes;
        ViewBag.Departments = depts;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> CreateClass(string className, string section, int semester, int departmentId, string defaultRoom)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/admin/classes", new { className, section, semester, departmentId, defaultRoom });
        TempData[ok ? "Success" : "Error"] = ok ? "Class added." : err;
        return RedirectToAction(nameof(Classes));
    }

    public async Task<IActionResult> Subjects()
    {
        var (_, subjects, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/subjects");
        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        ViewBag.Subjects = subjects;
        ViewBag.Departments = depts;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> CreateSubject(string subjectCode, string subjectName, int departmentId)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/admin/subjects", new { subjectCode, subjectName, departmentId });
        TempData[ok ? "Success" : "Error"] = ok ? "Subject added." : err;
        return RedirectToAction(nameof(Subjects));
    }

    public async Task<IActionResult> Timetable(int? classId = null, int? teacherId = null, string? date = null)
    {
        var qs = new List<string>();
        if (classId.HasValue) qs.Add($"classId={classId.Value}");
        if (teacherId.HasValue) qs.Add($"teacherId={teacherId.Value}");
        if (!string.IsNullOrEmpty(date)) qs.Add($"date={date}");
        var query = qs.Count > 0 ? "?" + string.Join("&", qs) : "";

        var (_, tt, _) = await _api.SendAsync(HttpMethod.Get, $"/api/timetable{query}");
        var (_, teachers, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/teachers");
        var (_, classes, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/classes");
        var (_, subjects, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/subjects");

        ViewBag.Timetable = tt;
        ViewBag.Teachers = teachers;
        ViewBag.Classes = classes;
        ViewBag.Subjects = subjects;
        ViewBag.SelectedClassId = classId;
        ViewBag.SelectedTeacherId = teacherId;
        ViewBag.SelectedDate = date;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> AddTimetableEntry(int teacherId, int subjectId, int classId, string dayOfWeek, int periodNumber, string startTime, string endTime, string classroom)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Post, "/api/timetable", new
        {
            teacherId, subjectId, classId, dayOfWeek, periodNumber, startTime, endTime, classroom
        });
        TempData[ok ? "Success" : "Error"] = ok ? "Timetable entry added." : err;
        return RedirectToAction(nameof(Timetable));
    }

    [HttpPost]
    public async Task<IActionResult> UploadTimetable(IFormFile file)
    {
        var (ok, data, err) = await _api.UploadFileAsync("/api/timetable/upload", file);
        TempData[ok ? "Success" : "Error"] = ok
            ? (data.TryGetProperty("message", out var m) ? m.GetString() : "Timetable uploaded.")
            : err;
        return RedirectToAction(nameof(Timetable));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTimetableEntry(int id)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Delete, $"/api/timetable/{id}");
        TempData[ok ? "Success" : "Error"] = ok ? "Entry deleted." : err;
        return RedirectToAction(nameof(Timetable));
    }

    public async Task<IActionResult> AbsenceManagement()
    {
        var (_, absences, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/absences");
        ViewBag.Absences = absences;
        return View();
    }

    public async Task<IActionResult> SubstitutionRequests(string? status = null)
    {
        var q = string.IsNullOrEmpty(status) ? "" : $"?status={status}";
        var (_, reqs, _) = await _api.SendAsync(HttpMethod.Get, $"/api/admin/substitution-requests{q}");
        var (_, teachers, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/teachers");
        ViewBag.Requests = reqs;
        ViewBag.Teachers = teachers;
        ViewBag.FilterStatus = status;
        return View();
    }

    public async Task<IActionResult> EmergencyRequests()
    {
        var (_, reqs, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/substitution-requests?type=EMERGENCY");
        var (_, teachers, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/teachers");
        ViewBag.Requests = reqs;
        ViewBag.Teachers = teachers;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> ManualAssign(int requestId, int newTeacherId, bool isOverride = false, string returnTo = "SubstitutionRequests")
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, $"/api/admin/substitution-requests/{requestId}/manual-assign", new
        {
            newTeacherId, isOverride
        });
        if (ok && data.TryGetProperty("success", out var s) && !s.GetBoolean())
        {
            TempData["Error"] = data.TryGetProperty("message", out var msg) ? msg.GetString() : "Assignment failed.";
        }
        else
        {
            TempData[ok ? "Success" : "Error"] = ok
                ? (data.TryGetProperty("message", out var msg) ? msg.GetString() : "Assigned successfully.")
                : err;
        }
        return RedirectToAction(returnTo);
    }

    public async Task<IActionResult> Notifications()
    {
        var (_, notifs, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/notifications");
        ViewBag.Notifications = notifs;
        return View();
    }

    private static string BuildReportQuery(
        string? preset, string? startDate, string? endDate,
        int? departmentId, int? classId, int? teacherId, int? subjectId,
        string? requestType, string? status)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(preset)) qs.Add($"preset={Uri.EscapeDataString(preset)}");
        if (!string.IsNullOrWhiteSpace(startDate)) qs.Add($"startDate={Uri.EscapeDataString(startDate)}");
        if (!string.IsNullOrWhiteSpace(endDate)) qs.Add($"endDate={Uri.EscapeDataString(endDate)}");
        if (departmentId.HasValue) qs.Add($"departmentId={departmentId.Value}");
        if (classId.HasValue) qs.Add($"classId={classId.Value}");
        if (teacherId.HasValue) qs.Add($"teacherId={teacherId.Value}");
        if (subjectId.HasValue) qs.Add($"subjectId={subjectId.Value}");
        if (!string.IsNullOrWhiteSpace(requestType)) qs.Add($"requestType={Uri.EscapeDataString(requestType)}");
        if (!string.IsNullOrWhiteSpace(status)) qs.Add($"status={Uri.EscapeDataString(status)}");
        return qs.Count > 0 ? "?" + string.Join("&", qs) : "";
    }

    public async Task<IActionResult> Reports(
        string? preset = null, string? startDate = null, string? endDate = null,
        int? departmentId = null, int? classId = null, int? teacherId = null, int? subjectId = null,
        string? requestType = null, string? status = null)
    {
        var query = BuildReportQuery(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var (_, analytics, _) = await _api.SendAsync(HttpMethod.Get, $"/api/reports/analytics{query}");
        var taQuery = BuildReportQuery(preset, startDate, endDate, departmentId, null, null, null, null, null);
        var (_, teacherActivity, _) = await _api.SendAsync(HttpMethod.Get, $"/api/reports/teacher-activity{taQuery}");

        var (_, depts, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/departments");
        var (_, classes, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/classes");
        var (_, teachers, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/teachers");
        var (_, subjects, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/subjects");

        ViewBag.Analytics = analytics;
        ViewBag.TeacherActivity = teacherActivity;
        ViewBag.Departments = depts;
        ViewBag.Classes = classes;
        ViewBag.Teachers = teachers;
        ViewBag.Subjects = subjects;

        ViewBag.Preset = preset;
        ViewBag.StartDate = startDate;
        ViewBag.EndDate = endDate;
        ViewBag.DepartmentId = departmentId;
        ViewBag.ClassId = classId;
        ViewBag.TeacherId = teacherId;
        ViewBag.SubjectId = subjectId;
        ViewBag.RequestType = requestType;
        ViewBag.Status = status;

        return View();
    }

    public async Task<IActionResult> ExportExcel(
        string? preset = null, string? startDate = null, string? endDate = null,
        int? departmentId = null, int? classId = null, int? teacherId = null, int? subjectId = null,
        string? requestType = null, string? status = null)
    {
        var query = BuildReportQuery(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var (ok, bytes, err) = await _api.GetBytesAsync($"/api/reports/export/excel{query}");
        if (!ok)
        {
            TempData["Error"] = err ?? "Excel export failed.";
            return RedirectToAction(nameof(Reports));
        }
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Substitution_Report_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
    }

    public async Task<IActionResult> ExportPdf(
        string? preset = null, string? startDate = null, string? endDate = null,
        int? departmentId = null, int? classId = null, int? teacherId = null, int? subjectId = null,
        string? requestType = null, string? status = null)
    {
        var query = BuildReportQuery(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var (ok, bytes, err) = await _api.GetBytesAsync($"/api/reports/export/pdf{query}");
        if (!ok)
        {
            TempData["Error"] = err ?? "PDF export failed.";
            return RedirectToAction(nameof(Reports));
        }
        return File(bytes, "application/pdf", $"Substitution_Report_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
    }

    public async Task<IActionResult> History(
        string? search = null, string? requestType = null, string? status = null, string? actionFilter = null,
        string? preset = null, string? startDate = null, string? endDate = null,
        string? sortBy = "timestamp", string? sortDir = "desc")
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) qs.Add($"search={Uri.EscapeDataString(search)}");
        if (!string.IsNullOrWhiteSpace(requestType)) qs.Add($"requestType={Uri.EscapeDataString(requestType)}");
        if (!string.IsNullOrWhiteSpace(status)) qs.Add($"status={Uri.EscapeDataString(status)}");
        if (!string.IsNullOrWhiteSpace(actionFilter)) qs.Add($"action={Uri.EscapeDataString(actionFilter)}");
        if (!string.IsNullOrWhiteSpace(preset)) qs.Add($"preset={Uri.EscapeDataString(preset)}");
        if (!string.IsNullOrWhiteSpace(startDate)) qs.Add($"startDate={Uri.EscapeDataString(startDate)}");
        if (!string.IsNullOrWhiteSpace(endDate)) qs.Add($"endDate={Uri.EscapeDataString(endDate)}");
        if (!string.IsNullOrWhiteSpace(sortBy)) qs.Add($"sortBy={Uri.EscapeDataString(sortBy)}");
        if (!string.IsNullOrWhiteSpace(sortDir)) qs.Add($"sortDir={Uri.EscapeDataString(sortDir)}");
        var q = qs.Count > 0 ? "?" + string.Join("&", qs) : "";

        var (_, historyData, _) = await _api.SendAsync(HttpMethod.Get, $"/api/reports/history{q}");
        ViewBag.HistoryData = historyData;
        ViewBag.Search = search;
        ViewBag.RequestType = requestType;
        ViewBag.Status = status;
        ViewBag.ActionFilter = actionFilter;
        ViewBag.Preset = preset;
        ViewBag.StartDate = startDate;
        ViewBag.EndDate = endDate;
        ViewBag.SortBy = sortBy;
        ViewBag.SortDir = sortDir;
        return View();
    }

    public async Task<IActionResult> Settings()
    {
        var (_, settings, _) = await _api.SendAsync(HttpMethod.Get, "/api/admin/settings");
        ViewBag.Settings = settings;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> UpdateSetting(string settingKey, string settingValue)
    {
        var (ok, _, err) = await _api.SendAsync(HttpMethod.Put, "/api/admin/settings", new { settingKey, settingValue });
        TempData[ok ? "Success" : "Error"] = ok ? $"Setting '{settingKey}' updated." : err;
        return RedirectToAction(nameof(Settings));
    }
}
