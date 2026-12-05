using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using SmartClassSubstitution.Api.Hubs;

namespace SmartClassSubstitution.Api.Services;

public class SignalRDispatchService
{
    private readonly IHubContext<NotificationHub> _hub;

    public SignalRDispatchService(IHubContext<NotificationHub> hub)
    {
        _hub = hub;
    }

    public async Task DispatchFromEngineResultAsync(JsonElement engineResult, int? updatedClassId = null)
    {
        if (engineResult.TryGetProperty("notifications", out var notifs) && notifs.ValueKind == JsonValueKind.Array)
        {
            foreach (var n in notifs.EnumerateArray())
            {
                if (!n.TryGetProperty("user_id", out var uidEl)) continue;
                var userId = uidEl.GetInt32();
                var payload = new
                {
                    title = n.TryGetProperty("title", out var t) ? t.GetString() : "Notification",
                    message = n.TryGetProperty("message", out var m) ? m.GetString() : "",
                    notificationType = n.TryGetProperty("notification_type", out var nt) ? nt.GetString() : "INFO",
                    priority = n.TryGetProperty("priority", out var p) ? p.GetString() : "NORMAL",
                    relatedRequestId = n.TryGetProperty("related_request_id", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : (int?)null,
                    createdAt = DateTime.UtcNow
                };
                await _hub.Clients.Group($"user_{userId}").SendAsync("ReceiveNotification", payload);
            }
        }

        if (updatedClassId.HasValue)
        {
            await _hub.Clients.Group($"class_{updatedClassId.Value}").SendAsync("TimetableUpdated", new { classId = updatedClassId.Value });
        }
        await _hub.Clients.Group("role_ADMIN").SendAsync("DashboardUpdated");
        await _hub.Clients.Group("role_TEACHER").SendAsync("RequestsUpdated");
    }
}
