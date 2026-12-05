using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SmartClassSubstitution.Api.Data;

namespace SmartClassSubstitution.Api.Services;

public record ReportFilter(
    string? Preset,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int? DepartmentId,
    int? ClassId,
    int? TeacherId,
    int? SubjectId,
    string? RequestType,
    string? Status
);

public class AnalyticsService
{
    private readonly AppDbContext _db;

    public AnalyticsService(AppDbContext db)
    {
        _db = db;
    }

    public static (DateOnly? From, DateOnly? To, string Label) ResolveDateRange(string? preset, DateOnly? start, DateOnly? end)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        return (preset?.ToLowerInvariant()) switch
        {
            "today" => (today, today, $"Today ({today:dd MMM yyyy})"),
            "yesterday" => (today.AddDays(-1), today.AddDays(-1), $"Yesterday ({today.AddDays(-1):dd MMM yyyy})"),
            "last7days" => (today.AddDays(-6), today, $"Last 7 Days ({today.AddDays(-6):dd MMM} - {today:dd MMM yyyy})"),
            "last30days" => (today.AddDays(-29), today, $"Last 30 Days ({today.AddDays(-29):dd MMM} - {today:dd MMM yyyy})"),
            "thismonth" => (new DateOnly(today.Year, today.Month, 1), today, $"This Month ({today:MMMM yyyy})"),
            "custom" => (start, end, $"{start?.ToString("dd MMM yyyy") ?? "Start"} - {end?.ToString("dd MMM yyyy") ?? "End"}"),
            _ => (start, end, start.HasValue || end.HasValue
                ? $"{start?.ToString("dd MMM yyyy") ?? "Start"} - {end?.ToString("dd MMM yyyy") ?? "End"}"
                : "All Time")
        };
    }

    public async Task<object> GetAnalyticsAsync(ReportFilter filter)
    {
        var (from, to, dateLabel) = ResolveDateRange(filter.Preset, filter.StartDate, filter.EndDate);

        var query = _db.SubstitutionRequests
            .Include(r => r.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(r => r.OriginalTeacher!).ThenInclude(t => t.Department)
            .Include(r => r.AssignedTeacher!).ThenInclude(t => t.User)
            .Include(r => r.PreviousSubstitute!).ThenInclude(t => t.User)
            .Include(r => r.ClassRoom!).ThenInclude(c => c.Department)
            .Include(r => r.Subject)
            .AsQueryable();

        if (from.HasValue) query = query.Where(r => r.SubstitutionDate >= from.Value);
        if (to.HasValue) query = query.Where(r => r.SubstitutionDate <= to.Value);
        if (filter.DepartmentId.HasValue) query = query.Where(r => r.ClassRoom!.DepartmentId == filter.DepartmentId.Value);
        if (filter.ClassId.HasValue) query = query.Where(r => r.ClassId == filter.ClassId.Value);
        if (filter.TeacherId.HasValue)
            query = query.Where(r => r.OriginalTeacherId == filter.TeacherId.Value || r.AssignedTeacherId == filter.TeacherId.Value);
        if (filter.SubjectId.HasValue) query = query.Where(r => r.SubjectId == filter.SubjectId.Value);
        if (!string.IsNullOrWhiteSpace(filter.RequestType)) query = query.Where(r => r.RequestType == filter.RequestType);
        if (!string.IsNullOrWhiteSpace(filter.Status)) query = query.Where(r => r.Status == filter.Status);

        var items = await query.OrderByDescending(r => r.SubstitutionDate).ThenBy(r => r.PeriodNumber).ToListAsync();

        var totalSubstitutions = items.Count;
        var successfulSubstitutions = items.Count(r => r.Status == "ASSIGNED");
        var pendingRequests = items.Count(r => r.Status == "PENDING");
        var unassignedClasses = items.Count(r => r.Status == "UNASSIGNED");
        var failedRequests = items.Count(r => r.Status == "UNASSIGNED" || r.Status == "CANCELLED");
        var emergencySubstitutions = items.Count(r => r.RequestType == "EMERGENCY");
        var plannedSubstitutions = items.Count(r => r.RequestType == "PLANNED");
        var resubstitutionCount = items.Count(r => r.RequestType == "RESUBSTITUTION");

        var acceptedWithTime = items.Where(r => r.AcceptedAt.HasValue).ToList();
        double avgAcceptanceSeconds = acceptedWithTime.Count > 0
            ? Math.Round(acceptedWithTime.Average(r => Math.Max(0, (r.AcceptedAt!.Value - r.CreatedAt).TotalSeconds)), 1)
            : 0;

        // Admin interventions from Substitution_History
        var histQuery = _db.SubstitutionHistory.AsQueryable();
        if (from.HasValue) histQuery = histQuery.Where(h => h.SubstitutionDate >= from.Value);
        if (to.HasValue) histQuery = histQuery.Where(h => h.SubstitutionDate <= to.Value);
        var adminInterventionCount = await histQuery.CountAsync(h =>
            h.Action == "MANUAL_ASSIGNED" || h.Action == "OVERRIDDEN" || h.Action == "UNASSIGNED_ESCALATED");

        // 1. Daily activity
        var dailyActivity = items
            .GroupBy(r => r.SubstitutionDate)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                date = g.Key.ToString("yyyy-MM-dd"),
                label = g.Key.ToString("dd MMM"),
                total = g.Count(),
                assigned = g.Count(x => x.Status == "ASSIGNED"),
                emergency = g.Count(x => x.RequestType == "EMERGENCY"),
                planned = g.Count(x => x.RequestType == "PLANNED")
            })
            .ToList();

        // 2. Weekly trends
        var weeklyTrends = items
            .GroupBy(r =>
            {
                var dt = r.SubstitutionDate.ToDateTime(TimeOnly.MinValue);
                var diff = (7 + (dt.DayOfWeek - DayOfWeek.Monday)) % 7;
                return DateOnly.FromDateTime(dt.AddDays(-diff));
            })
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                weekStart = g.Key.ToString("dd MMM"),
                total = g.Count(),
                assigned = g.Count(x => x.Status == "ASSIGNED")
            })
            .ToList();

        // 3. Monthly statistics
        var monthlyStats = items
            .GroupBy(r => new { r.SubstitutionDate.Year, r.SubstitutionDate.Month })
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Month)
            .Select(g => new
            {
                month = new DateTime(g.Key.Year, g.Key.Month, 1).ToString("MMM yyyy", CultureInfo.InvariantCulture),
                total = g.Count(),
                assigned = g.Count(x => x.Status == "ASSIGNED"),
                unsuccessful = g.Count(x => x.Status == "UNASSIGNED" || x.Status == "CANCELLED")
            })
            .ToList();

        // 4. Planned vs Emergency (plus Re-substitution)
        var plannedVsEmergency = new[]
        {
            new { label = "Planned", count = plannedSubstitutions },
            new { label = "Emergency", count = emergencySubstitutions },
            new { label = "Re-substitution", count = resubstitutionCount }
        };

        // 5. Department-wise distribution
        var byDepartment = items
            .GroupBy(r => r.ClassRoom!.Department!.Code)
            .Select(g => new { department = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        // 6. Teacher-wise substitution count (assigned substitutes)
        var byTeacher = items
            .Where(r => r.AssignedTeacher != null)
            .GroupBy(r => r.AssignedTeacher!.User!.FullName)
            .Select(g => new { teacherName = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToList();

        // 7. Successful vs Unsuccessful requests
        var successVsUnsuccessful = new[]
        {
            new { label = "Successful (Assigned)", count = successfulSubstitutions },
            new { label = "Pending", count = pendingRequests },
            new { label = "Unsuccessful", count = items.Count(r => r.Status != "ASSIGNED" && r.Status != "PENDING") }
        };

        // Insights
        var topSubjects = items
            .GroupBy(r => r.Subject!.SubjectName)
            .Select(g => new { subjectName = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .Take(5)
            .ToList();

        var topPeriods = items
            .GroupBy(r => r.PeriodNumber)
            .Select(g => new { periodNumber = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count)
            .Take(5)
            .ToList();

        var records = items.Select(r => new
        {
            substitutionId = r.Id,
            originalTeacher = r.OriginalTeacher!.User!.FullName,
            substituteTeacher = r.AssignedTeacher != null ? r.AssignedTeacher.User!.FullName : "-",
            previousSubstitute = r.PreviousSubstitute != null ? r.PreviousSubstitute.User!.FullName : null,
            department = r.ClassRoom!.Department!.Code,
            className = r.ClassRoom!.ClassName,
            subjectName = r.Subject!.SubjectName,
            date = r.SubstitutionDate.ToString("yyyy-MM-dd"),
            period = r.PeriodNumber,
            startTime = r.StartTime.ToString(@"hh\:mm"),
            endTime = r.EndTime.ToString(@"hh\:mm"),
            substitutionType = r.RequestType,
            assignmentStatus = r.Status,
            acceptanceTimestamp = r.AcceptedAt.HasValue ? r.AcceptedAt.Value.ToString("yyyy-MM-dd HH:mm:ss") : "-",
            reason = r.Reason ?? "-"
        }).ToList();

        return new
        {
            dateRangeLabel = dateLabel,
            summary = new
            {
                totalSubstitutions,
                successfulSubstitutions,
                pendingRequests,
                failedRequests,
                emergencySubstitutions,
                plannedSubstitutions,
                resubstitutionCount,
                unassignedClasses,
                avgAcceptanceSeconds,
                adminInterventionCount
            },
            charts = new
            {
                dailyActivity,
                weeklyTrends,
                monthlyStats,
                plannedVsEmergency,
                byDepartment,
                byTeacher,
                successVsUnsuccessful
            },
            insights = new
            {
                topSubjects,
                topDepartments = byDepartment.Take(5).ToList(),
                topPeriods,
                topTeachers = byTeacher.Take(5).ToList(),
                avgAssignmentTimeSeconds = avgAcceptanceSeconds,
                adminInterventionCount
            },
            records
        };
    }

    public async Task<object> GetTeacherActivityAsync(string? preset, DateOnly? startDate, DateOnly? endDate, int? departmentId)
    {
        var (from, to, dateLabel) = ResolveDateRange(preset, startDate, endDate);

        var teachersQuery = _db.Teachers
            .Include(t => t.User)
            .Include(t => t.Department)
            .Where(t => t.User!.IsActive);

        if (departmentId.HasValue)
            teachersQuery = teachersQuery.Where(t => t.DepartmentId == departmentId.Value);

        var teachers = await teachersQuery.OrderBy(t => t.User!.FullName).ToListAsync();

        var respQuery = _db.SubstitutionResponses
            .Include(r => r.SubstitutionRequest)
            .AsQueryable();
        if (from.HasValue) respQuery = respQuery.Where(r => r.SubstitutionRequest!.SubstitutionDate >= from.Value);
        if (to.HasValue) respQuery = respQuery.Where(r => r.SubstitutionRequest!.SubstitutionDate <= to.Value);
        var responses = await respQuery.ToListAsync();

        var assignQuery = _db.SubstitutionAssignments.AsQueryable();
        if (from.HasValue) assignQuery = assignQuery.Where(a => a.SubstitutionDate >= from.Value);
        if (to.HasValue) assignQuery = assignQuery.Where(a => a.SubstitutionDate <= to.Value);
        var assignments = await assignQuery.ToListAsync();

        var reqTypes = await _db.SubstitutionRequests
            .Select(r => new { r.Id, r.RequestType })
            .ToDictionaryAsync(r => r.Id, r => r.RequestType);

        var rows = teachers.Select(t =>
        {
            var tResps = responses.Where(r => r.TeacherId == t.Id).ToList();
            var tAssigns = assignments.Where(a => a.SubstituteTeacherId == t.Id &&
                (a.AssignmentStatus == "ASSIGNED" || a.AssignmentStatus == "COMPLETED")).ToList();

            var responded = tResps.Where(r => r.RespondedAt.HasValue &&
                (r.ResponseStatus == "ACCEPTED" || r.ResponseStatus == "REJECTED")).ToList();

            double avgRespSec = responded.Count > 0
                ? Math.Round(responded.Average(r => Math.Max(0, (r.RespondedAt!.Value - r.NotifiedAt).TotalSeconds)), 1)
                : 0;

            return new
            {
                teacherId = t.Id,
                teacherName = t.User!.FullName,
                employeeCode = t.EmployeeCode,
                department = t.Department!.Code,
                requestsReceived = tResps.Count,
                acceptedRequests = tResps.Count(r => r.ResponseStatus == "ACCEPTED"),
                rejectedRequests = tResps.Count(r => r.ResponseStatus == "REJECTED"),
                completedSubstitutions = tAssigns.Count,
                emergencyHandled = tAssigns.Count(a => reqTypes.TryGetValue(a.SubstitutionRequestId, out var rt) && rt == "EMERGENCY"),
                avgResponseTimeSeconds = avgRespSec
            };
        }).ToList();

        return new { dateRangeLabel = dateLabel, teachers = rows };
    }

    public async Task<object> GetEnhancedHistoryAsync(
        string? search, string? requestType, string? status, string? action,
        string? preset, DateOnly? startDate, DateOnly? endDate,
        string? sortBy, string? sortDir)
    {
        var (from, to, dateLabel) = ResolveDateRange(preset, startDate, endDate);

        var query = _db.SubstitutionHistory
            .Include(h => h.OriginalTeacher!).ThenInclude(t => t.User)
            .Include(h => h.SubstituteTeacher!).ThenInclude(t => t.User)
            .Include(h => h.PreviousTeacher!).ThenInclude(t => t.User)
            .Include(h => h.ClassRoom)
            .Include(h => h.Subject)
            .AsQueryable();

        if (from.HasValue) query = query.Where(h => h.SubstitutionDate >= from.Value);
        if (to.HasValue) query = query.Where(h => h.SubstitutionDate <= to.Value);
        if (!string.IsNullOrWhiteSpace(requestType)) query = query.Where(h => h.RequestType == requestType);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(h => h.Action == action);

        var rawList = await query.OrderByDescending(h => h.ActionTimestamp).Take(500).ToListAsync();

        var reqStatuses = await _db.SubstitutionRequests
            .Select(r => new { r.Id, r.Status, r.AcceptedAt })
            .ToDictionaryAsync(r => r.Id, r => new { r.Status, r.AcceptedAt });

        var mapped = rawList.Select(h =>
        {
            reqStatuses.TryGetValue(h.SubstitutionRequestId, out var reqInfo);
            return new
            {
                id = h.Id,
                substitutionRequestId = h.SubstitutionRequestId,
                date = h.SubstitutionDate.ToString("yyyy-MM-dd"),
                period = h.PeriodNumber,
                className = h.ClassRoom!.ClassName,
                subjectName = h.Subject!.SubjectName,
                originalTeacher = h.OriginalTeacher!.User!.FullName,
                assignedSubstitute = h.SubstituteTeacher != null ? h.SubstituteTeacher.User!.FullName : "-",
                previousSubstitute = h.PreviousTeacher != null ? h.PreviousTeacher.User!.FullName : "-",
                requestType = h.RequestType,
                assignmentStatus = reqInfo?.Status ?? "UNKNOWN",
                assignmentTimestamp = h.ActionTimestamp.ToString("yyyy-MM-dd HH:mm:ss"),
                action = h.Action,
                details = h.Details ?? ""
            };
        });

        if (!string.IsNullOrWhiteSpace(status))
            mapped = mapped.Where(x => x.assignmentStatus.Equals(status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLowerInvariant();
            mapped = mapped.Where(x =>
                x.originalTeacher.ToLowerInvariant().Contains(s) ||
                x.assignedSubstitute.ToLowerInvariant().Contains(s) ||
                x.previousSubstitute.ToLowerInvariant().Contains(s) ||
                x.className.ToLowerInvariant().Contains(s) ||
                x.subjectName.ToLowerInvariant().Contains(s) ||
                x.action.ToLowerInvariant().Contains(s) ||
                x.details.ToLowerInvariant().Contains(s));
        }

        bool desc = !string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
        mapped = (sortBy?.ToLowerInvariant()) switch
        {
            "date" => desc ? mapped.OrderByDescending(x => x.date).ThenByDescending(x => x.period) : mapped.OrderBy(x => x.date).ThenBy(x => x.period),
            "period" => desc ? mapped.OrderByDescending(x => x.period) : mapped.OrderBy(x => x.period),
            "type" => desc ? mapped.OrderByDescending(x => x.requestType) : mapped.OrderBy(x => x.requestType),
            "status" => desc ? mapped.OrderByDescending(x => x.assignmentStatus) : mapped.OrderBy(x => x.assignmentStatus),
            _ => desc ? mapped.OrderByDescending(x => x.assignmentTimestamp) : mapped.OrderBy(x => x.assignmentTimestamp)
        };

        return new { dateRangeLabel = dateLabel, items = mapped.ToList() };
    }

    public async Task<byte[]> GenerateExcelAsync(ReportFilter filter)
    {
        var analyticsJson = await GetAnalyticsAsync(filter);
        var json = System.Text.Json.JsonSerializer.SerializeToElement(analyticsJson);

        using var wb = new XLWorkbook();

        // Sheet 1: Summary
        var wsSummary = wb.Worksheets.Add("Summary");
        wsSummary.Cell(1, 1).Value = "Smart Class Substitution Management System - Analytics Report";
        wsSummary.Cell(1, 1).Style.Font.Bold = true;
        wsSummary.Cell(1, 1).Style.Font.FontSize = 14;
        wsSummary.Cell(2, 1).Value = "Date Range:";
        wsSummary.Cell(2, 2).Value = json.GetProperty("dateRangeLabel").GetString();
        wsSummary.Cell(3, 1).Value = "Generated At:";
        wsSummary.Cell(3, 2).Value = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

        var sum = json.GetProperty("summary");
        var metrics = new (string Label, string Prop)[]
        {
            ("Total Substitutions", "totalSubstitutions"),
            ("Successful Substitutions", "successfulSubstitutions"),
            ("Pending Requests", "pendingRequests"),
            ("Failed / Unassigned Requests", "failedRequests"),
            ("Emergency Substitutions", "emergencySubstitutions"),
            ("Planned Substitutions", "plannedSubstitutions"),
            ("Re-substitutions", "resubstitutionCount"),
            ("Average Acceptance Time (sec)", "avgAcceptanceSeconds"),
            ("Admin Interventions", "adminInterventionCount")
        };

        int row = 5;
        wsSummary.Cell(row, 1).Value = "Metric";
        wsSummary.Cell(row, 2).Value = "Value";
        wsSummary.Range(row, 1, row, 2).Style.Font.Bold = true;
        wsSummary.Range(row, 1, row, 2).Style.Fill.BackgroundColor = XLColor.LightSteelBlue;
        row++;
        foreach (var (label, prop) in metrics)
        {
            wsSummary.Cell(row, 1).Value = label;
            wsSummary.Cell(row, 2).Value = sum.GetProperty(prop).ToString();
            row++;
        }
        wsSummary.Columns().AdjustToContents();

        // Sheet 2: Detailed Records (All 11 required columns)
        var ws = wb.Worksheets.Add("Substitution Records");
        var headers = new[]
        {
            "Substitution ID", "Original Teacher", "Substitute Teacher", "Department",
            "Class", "Subject", "Date", "Period", "Substitution Type",
            "Assignment Status", "Acceptance Timestamp"
        };
        for (int c = 0; c < headers.Length; c++)
        {
            ws.Cell(1, c + 1).Value = headers[c];
            ws.Cell(1, c + 1).Style.Font.Bold = true;
            ws.Cell(1, c + 1).Style.Fill.BackgroundColor = XLColor.DarkBlue;
            ws.Cell(1, c + 1).Style.Font.FontColor = XLColor.White;
        }

        int rIdx = 2;
        foreach (var rec in json.GetProperty("records").EnumerateArray())
        {
            ws.Cell(rIdx, 1).Value = rec.GetProperty("substitutionId").GetInt32();
            ws.Cell(rIdx, 2).Value = rec.GetProperty("originalTeacher").GetString();
            ws.Cell(rIdx, 3).Value = rec.GetProperty("substituteTeacher").GetString();
            ws.Cell(rIdx, 4).Value = rec.GetProperty("department").GetString();
            ws.Cell(rIdx, 5).Value = rec.GetProperty("className").GetString();
            ws.Cell(rIdx, 6).Value = rec.GetProperty("subjectName").GetString();
            ws.Cell(rIdx, 7).Value = rec.GetProperty("date").GetString();
            ws.Cell(rIdx, 8).Value = rec.GetProperty("period").GetInt32();
            ws.Cell(rIdx, 9).Value = rec.GetProperty("substitutionType").GetString();
            ws.Cell(rIdx, 10).Value = rec.GetProperty("assignmentStatus").GetString();
            ws.Cell(rIdx, 11).Value = rec.GetProperty("acceptanceTimestamp").GetString();
            rIdx++;
        }
        ws.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
