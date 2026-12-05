using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace SmartClassSubstitution.Web.Services;

public class ApiClientService
{
    private readonly HttpClient _http;
    private readonly IHttpContextAccessor _httpContext;

    public ApiClientService(HttpClient http, IHttpContextAccessor httpContext)
    {
        _http = http;
        _httpContext = httpContext;
    }

    private void AttachJwt(HttpRequestMessage req)
    {
        var token = _httpContext.HttpContext?.User?.FindFirst("jwt")?.Value;
        if (!string.IsNullOrEmpty(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    public async Task<(bool Ok, JsonElement Data, string? Error)> SendAsync(HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var req = new HttpRequestMessage(method, path);
            AttachJwt(req);
            if (body != null)
                req.Content = JsonContent.Create(body);

            var resp = await _http.SendAsync(req);
            var raw = await resp.Content.ReadAsStringAsync();
            JsonElement json = default;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try { json = JsonSerializer.Deserialize<JsonElement>(raw); } catch { }
            }

            if (!resp.IsSuccessStatusCode)
            {
                string? msg = null;
                if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("message", out var m))
                    msg = m.GetString();
                return (false, json, msg ?? $"API error ({(int)resp.StatusCode})");
            }
            return (true, json, null);
        }
        catch (HttpRequestException)
        {
            return (false, default, "Backend API is currently unavailable. Please try again shortly.");
        }
        catch (TaskCanceledException)
        {
            return (false, default, "Request to the backend API timed out. Please try again.");
        }
    }

    public async Task<(bool Ok, JsonElement Data, string? Error)> UploadFileAsync(string path, IFormFile file)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, path);
            AttachJwt(req);
            using var content = new MultipartFormDataContent();
            using var stream = file.OpenReadStream();
            content.Add(new StreamContent(stream), "file", file.FileName);
            req.Content = content;

            var resp = await _http.SendAsync(req);
            var raw = await resp.Content.ReadAsStringAsync();
            JsonElement json = default;
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try { json = JsonSerializer.Deserialize<JsonElement>(raw); } catch { }
            }

            if (!resp.IsSuccessStatusCode)
            {
                string? msg = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("message", out var m)
                    ? m.GetString() : $"Upload failed ({(int)resp.StatusCode})";
                return (false, json, msg);
            }
            return (true, json, null);
        }
        catch (HttpRequestException)
        {
            return (false, default, "Backend API is currently unavailable. Upload could not be completed.");
        }
        catch (TaskCanceledException)
        {
            return (false, default, "Upload request timed out.");
        }
    }

    public async Task<(bool Ok, byte[] Bytes, string? Error)> GetBytesAsync(string path)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, path);
            AttachJwt(req);
            var resp = await _http.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return (false, Array.Empty<byte>(), $"Download failed ({(int)resp.StatusCode})");
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            return (true, bytes, null);
        }
        catch (HttpRequestException)
        {
            return (false, Array.Empty<byte>(), "Backend API is currently unavailable. Export failed.");
        }
        catch (TaskCanceledException)
        {
            return (false, Array.Empty<byte>(), "Export request timed out.");
        }
    }
}
