using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace SmartClassSubstitution.Api.Hubs;

[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var role = Context.User?.FindFirst(ClaimTypes.Role)?.Value;
        var classId = Context.User?.FindFirst("class_id")?.Value;

        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(role))
        {
            Context.Abort();
            return;
        }

        // Strictly assign groups from verified server-side JWT claims only.
        // No client-invokable group subscription methods are exposed.
        await Groups.AddToGroupAsync(Context.ConnectionId, $"user_{userId}");
        await Groups.AddToGroupAsync(Context.ConnectionId, $"role_{role}");

        if (role == "STUDENT" && !string.IsNullOrEmpty(classId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"class_{classId}");
        }

        await base.OnConnectedAsync();
    }
}
