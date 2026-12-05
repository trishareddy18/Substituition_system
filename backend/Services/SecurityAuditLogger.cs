namespace SmartClassSubstitution.Api.Services;

public class SecurityAuditLogger
{
    private readonly ILogger<SecurityAuditLogger> _logger;

    public SecurityAuditLogger(ILogger<SecurityAuditLogger> logger)
    {
        _logger = logger;
    }

    public void LogLoginAttempt(string username, string ipAddress, bool success, string reason)
    {
        if (success)
        {
            _logger.LogInformation(
                "AUDIT_LOGIN_SUCCESS | User={Username} | IP={IP} | Reason={Reason}",
                Sanitize(username), ipAddress, reason);
        }
        else
        {
            _logger.LogWarning(
                "AUDIT_LOGIN_FAILED | User={Username} | IP={IP} | Reason={Reason}",
                Sanitize(username), ipAddress, reason);
        }
    }

    public void LogAuthorizationFailure(string? userId, string? role, string path, string method, string ipAddress)
    {
        _logger.LogWarning(
            "AUDIT_AUTHZ_DENIED | UserId={UserId} | Role={Role} | Method={Method} | Path={Path} | IP={IP}",
            userId ?? "anonymous", role ?? "none", method, path, ipAddress);
    }

    public void LogAdminOperation(string adminUserId, string action, string target, string details)
    {
        _logger.LogInformation(
            "AUDIT_ADMIN_OP | AdminUserId={AdminUserId} | Action={Action} | Target={Target} | Details={Details}",
            adminUserId, action, target, details);
    }

    public void LogSubstitutionEvent(string actorUserId, string role, string action, string details)
    {
        _logger.LogInformation(
            "AUDIT_SUBSTITUTION | ActorUserId={ActorUserId} | Role={Role} | Action={Action} | Details={Details}",
            actorUserId, role, action, details);
    }

    private static string Sanitize(string input)
    {
        return input.Replace("\r", "").Replace("\n", "").Trim();
    }
}
