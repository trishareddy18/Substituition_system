using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClassSubstitution.Api.Services;

namespace SmartClassSubstitution.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "ADMIN")]
public class ReportsController : ControllerBase
{
    private readonly AnalyticsService _analytics;
    private readonly PythonEngineClient _engine;

    public ReportsController(AnalyticsService analytics, PythonEngineClient engine)
    {
        _analytics = analytics;
        _engine = engine;
    }

    [HttpGet("analytics")]
    public async Task<IActionResult> GetAnalytics(
        [FromQuery] string? preset = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? classId = null,
        [FromQuery] int? teacherId = null,
        [FromQuery] int? subjectId = null,
        [FromQuery] string? requestType = null,
        [FromQuery] string? status = null)
    {
        var filter = new ReportFilter(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var result = await _analytics.GetAnalyticsAsync(filter);
        return Ok(result);
    }

    [HttpGet("teacher-activity")]
    public async Task<IActionResult> GetTeacherActivity(
        [FromQuery] string? preset = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? departmentId = null)
    {
        var result = await _analytics.GetTeacherActivityAsync(preset, startDate, endDate, departmentId);
        return Ok(result);
    }

    [HttpGet("history")]
    public async Task<IActionResult> GetEnhancedHistory(
        [FromQuery] string? search = null,
        [FromQuery] string? requestType = null,
        [FromQuery] string? status = null,
        [FromQuery] string? action = null,
        [FromQuery] string? preset = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDir = "desc")
    {
        var result = await _analytics.GetEnhancedHistoryAsync(
            search, requestType, status, action, preset, startDate, endDate, sortBy, sortDir);
        return Ok(result);
    }

    [HttpGet("export/excel")]
    public async Task<IActionResult> ExportExcel(
        [FromQuery] string? preset = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? classId = null,
        [FromQuery] int? teacherId = null,
        [FromQuery] int? subjectId = null,
        [FromQuery] string? requestType = null,
        [FromQuery] string? status = null)
    {
        var filter = new ReportFilter(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var bytes = await _analytics.GenerateExcelAsync(filter);
        var filename = $"Substitution_Report_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", filename);
    }

    [HttpGet("export/pdf")]
    public async Task<IActionResult> ExportPdf(
        [FromQuery] string? preset = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? departmentId = null,
        [FromQuery] int? classId = null,
        [FromQuery] int? teacherId = null,
        [FromQuery] int? subjectId = null,
        [FromQuery] string? requestType = null,
        [FromQuery] string? status = null)
    {
        var filter = new ReportFilter(preset, startDate, endDate, departmentId, classId, teacherId, subjectId, requestType, status);
        var data = await _analytics.GetAnalyticsAsync(filter);
        var json = JsonSerializer.SerializeToElement(data);

        var pdfPayload = new
        {
            collegeName = "Smart Class Substitution Management System — Institutional Report",
            reportTitle = "Substitution Analytics & Operational Report",
            dateRangeLabel = json.GetProperty("dateRangeLabel").GetString() ?? "All Time",
            summary = json.GetProperty("summary"),
            records = json.GetProperty("records")
        };

        var bytes = await _engine.PostBytesAsync("/api/engine/export-pdf", pdfPayload);
        var filename = $"Substitution_Report_{DateTime.Now:yyyyMMdd_HHmm}.pdf";
        return File(bytes, "application/pdf", filename);
    }
}
