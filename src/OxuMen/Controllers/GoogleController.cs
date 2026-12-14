using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OxuMen.Models;
using OxuMen.Repositories;
using OxuMen.Security;
using OxuMen.ViewModels;

namespace OxuMen.Controllers;

// "Sign in with Google".
// - A Google account linked to an OxuMen account signs straight in.
// - The first time, a new student or parent creates their account here
//   (a parent still needs the child's parent code).
// - Teachers, admins and anyone with an existing account sign in with
//   their password once and link Google under "Google sign-in".
// Accounts are matched by Google's permanent account ID, never by e-mail.
public class GoogleController : Controller
{
    private const string ModeKey = "oxumen-mode";
    private const string UserKey = "oxumen-user";
    private const string LinkMode = "link";

    private readonly IUserRepository _users;
    private readonly IStudentRepository _students;
    private readonly IParentRepository _parents;
    private readonly IAuthenticationSchemeProvider _schemes;
    private readonly ILogger<GoogleController> _logger;

    public GoogleController(
        IUserRepository users,
        IStudentRepository students,
        IParentRepository parents,
        IAuthenticationSchemeProvider schemes,
        ILogger<GoogleController> logger)
    {
        _users = users;
        _students = students;
        _parents = parents;
        _schemes = schemes;
        _logger = logger;
    }

    // The "Sign in with Google" button on the sign-in page.
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string? returnUrl)
    {
        if (!await _schemes.IsAvailableAsync())
        {
            return RedirectToAction("Login", "Account");
        }

        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(Callback), new { returnUrl })
        };

        return Challenge(properties, GoogleSignIn.Scheme);
    }

    // "Link Google account" for someone already signed in.
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Link()
    {
        if (!await _schemes.IsAvailableAsync())
        {
            return RedirectToAction(nameof(Manage));
        }

        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(Callback))
        };

        properties.Items[ModeKey] = LinkMode;
        properties.Items[UserKey] = User.GetUserId()?.ToString();

        // Always show Google's account chooser, so the right account is linked.
        properties.SetParameter("prompt", "select_account");

        return Challenge(properties, GoogleSignIn.Scheme);
    }

    // Google sends the browser back here (through /signin-google).
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Callback(string? returnUrl)
    {
        var google = await ReadGoogleAccountAsync();

        if (google is null)
        {
            return RedirectToAction("Login", "Account", new { google = "failed" });
        }

        if (google.Mode == LinkMode)
        {
            return await FinishLinkAsync(google);
        }

        var user = await _users.FindByExternalLoginAsync(
            ExternalProviders.Google,
            google.Key);

        if (user is not null)
        {
            await SignInAsync(user);

            return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? LocalRedirect(returnUrl)
                : RedirectToAction("Start", "Home");
        }

        // Not linked yet: keep Google's answer and offer to make an account.
        return RedirectToAction(nameof(Register));
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> Register()
    {
        var google = await ReadGoogleAccountAsync();

        if (google is null)
        {
            return RedirectToAction("Login", "Account");
        }

        return View(new GoogleRegisterViewModel
        {
            Email = google.Email,
            Student = new GoogleStudentRequest
            {
                FirstName = Shorten(google.FirstName),
                LastName = Shorten(google.LastName)
            }
        });
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> RegisterStudent(
        [Bind(Prefix = "Student")] GoogleStudentRequest request)
    {
        var google = await ReadGoogleAccountAsync();

        if (google is null)
        {
            return RedirectToAction("Login", "Account");
        }

        if (await _users.FindByExternalLoginAsync(ExternalProviders.Google, google.Key)
            is not null)
        {
            // Linked in another tab meanwhile: just sign in.
            return await Callback(null);
        }

        var group = (request.ClassGroup ?? string.Empty).Trim().ToUpperInvariant();

        if (!SchoolGroups.All.Contains(group))
        {
            ModelState.AddModelError("Student.ClassGroup", "Sinfinizi seçin.");
        }

        if (ModelState.IsValid && await _users.UserNameExistsAsync(request.UserName))
        {
            ModelState.AddModelError(
                "Student.UserName",
                "Bu istifadəçi adı artıq tutulub. Başqasını yoxlayın.");
        }

        if (!ModelState.IsValid)
        {
            return View(nameof(Register), new GoogleRegisterViewModel
            {
                Email = google.Email,
                Kind = "student",
                Student = request
            });
        }

        // Always a new profile, as with password sign-up.
        var student = await _students.CreateAsync(new Student
        {
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            GradeLevel = group[0] - '0',
            ClassGroup = group
        });

        AppUser user;

        try
        {
            user = await _users.CreateAsync(
                new AppUser
                {
                    UserName = request.UserName,
                    Role = AppRoles.Student,
                    StudentId = student.Id
                },
                password: null);

            await _users.AddExternalLoginAsync(
                user.Id,
                ExternalProviders.Google,
                google.Key,
                google.Email);
        }
        catch (InvalidOperationException)
        {
            // User name taken a moment ago, or this Google account was
            // linked in another tab: undo and show the form again.
            await _users.DeleteForStudentAsync(student.Id);
            await _students.DeleteAsync(student.Id);

            ModelState.AddModelError(
                "Student.UserName",
                "Bu istifadəçi adı artıq tutulub. Başqasını yoxlayın.");

            return View(nameof(Register), new GoogleRegisterViewModel
            {
                Email = google.Email,
                Kind = "student",
                Student = request
            });
        }

        await SignInAsync(user);

        TempData["SuccessMessage"] = "Hesabınız yaradıldı. Xoş gəlmisiniz!";

        return RedirectToAction("Index", "My");
    }

    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> RegisterParent(
        [Bind(Prefix = "Parent")] GoogleParentRequest request)
    {
        var google = await ReadGoogleAccountAsync();

        if (google is null)
        {
            return RedirectToAction("Login", "Account");
        }

        if (await _users.FindByExternalLoginAsync(ExternalProviders.Google, google.Key)
            is not null)
        {
            return await Callback(null);
        }

        Guid? studentId = null;

        if (ModelState.IsValid)
        {
            studentId = await _parents.FindStudentByCodeAsync(request.ChildCode);

            if (studentId is null)
            {
                ModelState.AddModelError(
                    "Parent.ChildCode",
                    "Bu kod heç bir şagirdə uyğun gəlmir. Onu övladınızla " + "və ya onun müəllimi ilə yoxlayın.");
            }
            else if (await _users.UserNameExistsAsync(request.UserName))
            {
                ModelState.AddModelError(
                    "Parent.UserName",
                    "Bu istifadəçi adı artıq tutulub. Başqasını yoxlayın.");
            }
        }

        if (!ModelState.IsValid || studentId is null)
        {
            return View(nameof(Register), new GoogleRegisterViewModel
            {
                Email = google.Email,
                Kind = "parent",
                Parent = request
            });
        }

        AppUser parent;

        try
        {
            parent = await _users.CreateAsync(
                new AppUser
                {
                    UserName = request.UserName,
                    Role = AppRoles.Parent
                },
                password: null);
        }
        catch (InvalidOperationException)
        {
            ModelState.AddModelError(
                "Parent.UserName",
                "Bu istifadəçi adı artıq tutulub. Başqasını yoxlayın.");

            return View(nameof(Register), new GoogleRegisterViewModel
            {
                Email = google.Email,
                Kind = "parent",
                Parent = request
            });
        }

        try
        {
            await _users.AddExternalLoginAsync(
                parent.Id,
                ExternalProviders.Google,
                google.Key,
                google.Email);
        }
        catch (InvalidOperationException)
        {
            // This Google account was linked in another tab meanwhile.
            await _users.DeleteAsync(parent.Id);
            return await Callback(null);
        }

        await _parents.LinkAsync(parent.Id, studentId.Value);
        await SignInAsync(parent);

        TempData["SuccessMessage"] = "Valideyn hesabınız yaradıldı.";

        return RedirectToAction("Index", "Parent");
    }

    // "Google sign-in" page: see, link or remove the linked Google account.
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> Manage()
    {
        var user = await GetSignedInUserAsync();

        if (user is null)
        {
            return Challenge();
        }

        return View(new GoogleManageViewModel
        {
            GoogleAvailable = await _schemes.IsAvailableAsync(),
            Link = await _users.GetExternalLoginAsync(user.Id, ExternalProviders.Google),
            HasPassword = PasswordHashing.HasPassword(user.PasswordHash)
        });
    }

    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlink()
    {
        var user = await GetSignedInUserAsync();

        if (user is null)
        {
            return Challenge();
        }

        // Without a password, removing Google would lock the account out.
        if (!PasswordHashing.HasPassword(user.PasswordHash))
        {
            TempData["ErrorMessage"] =
                "Əvvəlcə şifrə təyin edin, əks halda daxil ola bilməyəcəksiniz.";

            return RedirectToAction(nameof(Manage));
        }

        await _users.RemoveExternalLoginAsync(user.Id, ExternalProviders.Google);

        TempData["SuccessMessage"] = "Google hesabınız ayrıldı.";

        return RedirectToAction(nameof(Manage));
    }

    private async Task<IActionResult> FinishLinkAsync(GoogleAccount google)
    {
        await HttpContext.SignOutAsync(GoogleSignIn.ExternalScheme);

        var userId = User.GetUserId();

        // Must still be the same signed-in person who pressed "Link".
        if (userId is null || google.UserId != userId.ToString())
        {
            return RedirectToAction("Login", "Account");
        }

        var linkedTo = await _users.FindByExternalLoginAsync(
            ExternalProviders.Google,
            google.Key);

        if (linkedTo is not null && linkedTo.Id != userId)
        {
            TempData["ErrorMessage"] =
                "Bu Google hesabı artıq başqa OxuMən hesabına bağlıdır.";

            return RedirectToAction(nameof(Manage));
        }

        if (linkedTo is null)
        {
            try
            {
                await _users.AddExternalLoginAsync(
                    userId.Value,
                    ExternalProviders.Google,
                    google.Key,
                    google.Email);
            }
            catch (InvalidOperationException)
            {
                TempData["ErrorMessage"] =
                    "Hesabınıza artıq Google hesabı bağlıdır. Əvvəlcə onu ayırın.";

                return RedirectToAction(nameof(Manage));
            }
        }

        TempData["SuccessMessage"] =
            $"{google.Email} Google hesabı bağlandı. İndi Google ilə daxil ola bilərsiniz.";

        return RedirectToAction(nameof(Manage));
    }

    private sealed record GoogleAccount(
        string Key,
        string? Email,
        string? FirstName,
        string? LastName,
        string? Mode,
        string? UserId);

    // Google's answer from the short-lived cookie, or null.
    private async Task<GoogleAccount?> ReadGoogleAccountAsync()
    {
        if (!await _schemes.IsAvailableAsync())
        {
            return null;
        }

        var result = await HttpContext.AuthenticateAsync(GoogleSignIn.ExternalScheme);

        var principal = result.Principal;
        var key = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!result.Succeeded || string.IsNullOrEmpty(key))
        {
            return null;
        }

        string? Item(string name) =>
            result.Properties?.Items.TryGetValue(name, out var value) == true
                ? value
                : null;

        return new GoogleAccount(
            key,
            principal?.FindFirst(ClaimTypes.Email)?.Value,
            principal?.FindFirst(ClaimTypes.GivenName)?.Value,
            principal?.FindFirst(ClaimTypes.Surname)?.Value,
            Item(ModeKey),
            Item(UserKey));
    }

    private async Task SignInAsync(AppUser user)
    {
        await HttpContext.SignOutAsync(GoogleSignIn.ExternalScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            AppClaims.CreatePrincipal(user));

        _logger.LogInformation("{UserName} signed in with Google.", user.UserName);
    }

    private async Task<AppUser?> GetSignedInUserAsync()
    {
        var userId = User.GetUserId();

        return userId.HasValue ? await _users.GetByIdAsync(userId.Value) : null;
    }

    private static string Shorten(string? value)
    {
        value = (value ?? string.Empty).Trim();
        return value.Length > 50 ? value[..50] : value;
    }
}
