namespace SmartClassSubstitution.Api.Services;

public class FallbackMonitorService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<FallbackMonitorService> _logger;

    public FallbackMonitorService(IServiceProvider services, ILogger<FallbackMonitorService> logger)
    {
        _services = services;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
                using var scope = _services.CreateScope();
                var engine = scope.ServiceProvider.GetRequiredService<PythonEngineClient>();
                var dispatcher = scope.ServiceProvider.GetRequiredService<SignalRDispatchService>();
                var res = await engine.PostAsync("/api/engine/fallback-check", new { });
                await dispatcher.DispatchFromEngineResultAsync(res);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Fallback monitor tick skipped (Python engine may still be starting).");
            }
        }
    }
}
