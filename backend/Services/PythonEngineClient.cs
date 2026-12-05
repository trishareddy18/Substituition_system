using System.Net.Http.Json;
using System.Text.Json;

namespace SmartClassSubstitution.Api.Services;

public class PythonEngineClient
{
    private readonly HttpClient _http;
    private readonly string _internalApiKey;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public PythonEngineClient(HttpClient http, IConfiguration config)
    {
        _http = http;
        _internalApiKey = Environment.GetEnvironmentVariable("INTERNAL_API_KEY")
                          ?? config["PythonService:ApiKey"]
                          ?? string.Empty;
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string path, object? payload = null)
    {
        var req = new HttpRequestMessage(method, path);
        if (!string.IsNullOrEmpty(_internalApiKey))
            req.Headers.Add("X-Internal-Api-Key", _internalApiKey);
        if (payload != null)
            req.Content = JsonContent.Create(payload);
        return req;
    }

    public async Task<JsonElement> GetAvailabilityAsync(DateOnly date, int periodNumber, int? subjectId = null, int? excludeTeacherId = null)
    {
        var url = $"/api/engine/availability?target_date={date:yyyy-MM-dd}&period_number={periodNumber}";
        if (subjectId.HasValue) url += $"&subject_id={subjectId.Value}";
        if (excludeTeacherId.HasValue) url += $"&exclude_teacher_id={excludeTeacherId.Value}";
        using var req = CreateRequest(HttpMethod.Get, url);
        var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
    }

    public async Task<JsonElement> PostAsync(string path, object payload)
    {
        using var req = CreateRequest(HttpMethod.Post, path, payload);
        var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<JsonElement>(JsonOpts);
    }

    public async Task<byte[]> PostBytesAsync(string path, object payload)
    {
        using var req = CreateRequest(HttpMethod.Post, path, payload);
        var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadAsByteArrayAsync();
    }
}
