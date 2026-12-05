using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClassSubstitution.Web.Services;

namespace SmartClassSubstitution.Web.Controllers;

[Authorize(Roles = "STUDENT")]
public class StudentController : Controller
{
    private readonly ApiClientService _api;

    public StudentController(ApiClientService api) => _api = api;

    public async Task<IActionResult> Dashboard(string? date = null)
    {
        var q = string.IsNullOrEmpty(date) ? "" : $"?date={date}";
        var (_, data, _) = await _api.SendAsync(HttpMethod.Get, $"/api/student/dashboard{q}");
        ViewBag.Dashboard = data;
        return View();
    }

    public async Task<IActionResult> WeeklyTimetable()
    {
        var (_, entries, _) = await _api.SendAsync(HttpMethod.Get, "/api/student/weekly-timetable");
        ViewBag.Entries = entries;
        return View();
    }
}
