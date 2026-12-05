using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartClassSubstitution.Web.Services;

namespace SmartClassSubstitution.Web.Controllers;

public class AccountController : Controller
{
    private readonly ApiClientService _api;

    public AccountController(ApiClientService api)
    {
        _api = api;
    }

    [HttpGet]
    [AllowAnonymous]
    public IActionResult Login()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");
        return View();
    }

    [HttpPost]
    [AllowAnonymous]
    public async Task<IActionResult> Login(string username, string password)
    {
        var (ok, data, error) = await _api.SendAsync(HttpMethod.Post, "/api/auth/login", new { username, password });
        if (!ok)
        {
            ViewBag.Error = error ?? "Invalid credentials.";
            return View();
        }

        var token = data.GetProperty("token").GetString()!;
        var userId = data.GetProperty("userId").GetInt32().ToString();
        var fullName = data.GetProperty("fullName").GetString()!;
        var role = data.GetProperty("role").GetString()!;

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId),
            new(ClaimTypes.Name, data.GetProperty("username").GetString()!),
            new(ClaimTypes.Role, role),
            new("full_name", fullName),
            new("jwt", token)
        };

        if (data.TryGetProperty("teacherId", out var tid) && tid.ValueKind == System.Text.Json.JsonValueKind.Number)
            claims.Add(new Claim("teacher_id", tid.GetInt32().ToString()));
        if (data.TryGetProperty("studentId", out var sid) && sid.ValueKind == System.Text.Json.JsonValueKind.Number)
            claims.Add(new Claim("student_id", sid.GetInt32().ToString()));
        if (data.TryGetProperty("classId", out var cid) && cid.ValueKind == System.Text.Json.JsonValueKind.Number)
            claims.Add(new Claim("class_id", cid.GetInt32().ToString()));
        if (data.TryGetProperty("className", out var cname) && cname.ValueKind == System.Text.Json.JsonValueKind.String)
            claims.Add(new Claim("class_name", cname.GetString()!));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();
}
