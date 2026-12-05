using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClassSubstitution.Web.Services;

namespace SmartClassSubstitution.Web.Controllers;

[Authorize(Roles = "TEACHER")]
public class TeacherController : Controller
{
    private readonly ApiClientService _api;

    public TeacherController(ApiClientService api) => _api = api;

    public async Task<IActionResult> Dashboard(string? date = null)
    {
        var q = string.IsNullOrEmpty(date) ? "" : $"?date={date}";
        var (_, data, _) = await _api.SendAsync(HttpMethod.Get, $"/api/teacher/dashboard{q}");
        ViewBag.Dashboard = data;
        return View();
    }

    public async Task<IActionResult> Timetable(string? date = null)
    {
        var teacherId = User.FindFirst("teacher_id")?.Value;
        var q = $"?teacherId={teacherId}" + (string.IsNullOrEmpty(date) ? "" : $"&date={date}");
        var (_, tt, _) = await _api.SendAsync(HttpMethod.Get, $"/api/timetable{q}");
        ViewBag.Timetable = tt;
        ViewBag.SelectedDate = date;
        return View();
    }

    public async Task<IActionResult> History()
    {
        var (_, history, _) = await _api.SendAsync(HttpMethod.Get, "/api/teacher/history");
        ViewBag.History = history;
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> ReportPlannedAbsence(string absenceDate, string? reason)
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, "/api/teacher/planned-absence", new
        {
            absenceDate, reason
        });
        if (ok && data.TryGetProperty("success", out var s) && !s.GetBoolean())
            TempData["Error"] = data.GetProperty("message").GetString();
        else
            TempData[ok ? "Success" : "Error"] = ok ? data.GetProperty("message").GetString() : err;
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost]
    public async Task<IActionResult> RequestEmergency(string substitutionDate, int periodNumber, string? reason)
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, "/api/teacher/emergency-substitution", new
        {
            substitutionDate, periodNumber, reason
        });
        if (ok && data.TryGetProperty("success", out var s) && !s.GetBoolean())
            TempData["Error"] = data.GetProperty("message").GetString();
        else
            TempData[ok ? "Success" : "Error"] = ok ? data.GetProperty("message").GetString() : err;
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost]
    public async Task<IActionResult> RequestResubstitution(int assignmentId, string? reason)
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, "/api/teacher/resubstitution", new
        {
            assignmentId, reason
        });
        if (ok && data.TryGetProperty("success", out var s) && !s.GetBoolean())
            TempData["Error"] = data.GetProperty("message").GetString();
        else
            TempData[ok ? "Success" : "Error"] = ok ? data.GetProperty("message").GetString() : err;
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost]
    public async Task<IActionResult> AcceptRequest(int requestId)
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, $"/api/teacher/requests/{requestId}/accept");
        if (ok && data.TryGetProperty("success", out var s) && !s.GetBoolean())
            TempData["Error"] = data.GetProperty("message").GetString();
        else
            TempData[ok ? "Success" : "Error"] = ok ? data.GetProperty("message").GetString() : err;
        return RedirectToAction(nameof(Dashboard));
    }

    [HttpPost]
    public async Task<IActionResult> RejectRequest(int requestId)
    {
        var (ok, data, err) = await _api.SendAsync(HttpMethod.Post, $"/api/teacher/requests/{requestId}/reject");
        TempData[ok ? "Success" : "Error"] = ok ? data.GetProperty("message").GetString() : err;
        return RedirectToAction(nameof(Dashboard));
    }
}
