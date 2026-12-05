using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SmartClassSubstitution.Web.Controllers;

public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated != true)
            return RedirectToAction("Login", "Account");

        if (User.IsInRole("ADMIN")) return RedirectToAction("Dashboard", "Admin");
        if (User.IsInRole("TEACHER")) return RedirectToAction("Dashboard", "Teacher");
        if (User.IsInRole("STUDENT")) return RedirectToAction("Dashboard", "Student");

        return RedirectToAction("Login", "Account");
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}
