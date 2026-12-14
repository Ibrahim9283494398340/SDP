using System.Diagnostics;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OxuMen.Models;
using OxuMen.Services;

namespace OxuMen.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly AssessmentOverviewService _overview;

    public HomeController(
        ILogger<HomeController> logger,
        AssessmentOverviewService overview)
    {
        _logger = logger;
        _overview = overview;
    }

    // "/" lands here: send each role to its own start page.
    [HttpGet]
    public async Task<IActionResult> Start()
    {
        if (User.IsInRole(AppRoles.Admin))
        {
            return RedirectToAction("Teachers", "Admin");
        }

        if (User.IsInRole(AppRoles.Teacher))
        {
            return RedirectToAction(nameof(Index));
        }

        if (User.IsInRole(AppRoles.Student))
        {
            return RedirectToAction("Index", "My");
        }

        if (User.IsInRole(AppRoles.Parent))
        {
            return RedirectToAction("Index", "Parent");
        }

        await HttpContext.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return RedirectToAction("Login", "Account");
    }

    // Teacher's home page: real numbers from the teacher's own classes.
    [Authorize(Roles = AppRoles.TeacherOrAdmin)]
    public async Task<IActionResult> Index()
    {
        return View(await _overview.BuildAsync());
    }

    [AllowAnonymous]
    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
