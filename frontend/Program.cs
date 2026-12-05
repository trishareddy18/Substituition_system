using Microsoft.AspNetCore.Authentication.Cookies;
using SmartClassSubstitution.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

var forceSecureCookie = string.Equals(Environment.GetEnvironmentVariable("ENABLE_HTTPS"), "true", StringComparison.OrdinalIgnoreCase);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = forceSecureCookie ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    });

var apiBaseUrl = Environment.GetEnvironmentVariable("API_BASE_URL")
                 ?? builder.Configuration["ApiBaseUrl"]
                 ?? "http://127.0.0.1:5100";

builder.Services.AddHttpClient<ApiClientService>(client =>
{
    client.BaseAddress = new Uri(apiBaseUrl);
    client.Timeout = TimeSpan.FromSeconds(20);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (app.Environment.IsProduction())
    {
        app.UseHsts();
        if (forceSecureCookie)
            app.UseHttpsRedirection();
    }
}

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "dotnet_mvc" }));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
