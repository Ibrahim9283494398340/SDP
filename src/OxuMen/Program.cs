using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OxuMen.Data;
using OxuMen.Repositories;
using OxuMen.Security;
using OxuMen.Services;

var builder = WebApplication.CreateBuilder(args);

// Numbers and dates are always read and written with "." as the decimal
// separator, whatever language the server or browser is set to (an
// Azerbaijani or Russian system uses "," and would break "0.01").
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

builder.Services.AddControllersWithViews(options =>
{
    // Validation and model-binding messages in Azerbaijani.
    options.ModelMetadataDetailsProviders.Add(new AzValidationMetadataProvider());
    AzModelBindingMessages.Apply(options);
});

// SQLite database in App_Data, next to the old JSON files.
var dataDirectory = Path.Combine(
    builder.Environment.ContentRootPath,
    "App_Data");

Directory.CreateDirectory(dataDirectory);

var connection = new SqliteConnectionStringBuilder(
    builder.Configuration.GetConnectionString("OxuMen")
    ?? "Data Source=App_Data/oxumen.db");

// Resolve a relative path against the project folder, not the
// folder the app happens to be started from.
if (!Path.IsPathRooted(connection.DataSource))
{
    connection.DataSource = Path.Combine(
        builder.Environment.ContentRootPath,
        connection.DataSource);
}

builder.Services.AddDbContext<OxuMenDbContext>(options =>
    options.UseSqlite(connection.ToString()));

builder.Services.AddScoped<IStudentRepository, EfStudentRepository>();
builder.Services.AddScoped<IReadingAssessmentRepository, EfReadingAssessmentRepository>();
builder.Services.AddScoped<IGroupTaskRepository, EfGroupTaskRepository>();
builder.Services.AddScoped<IUserRepository, EfUserRepository>();
builder.Services.AddScoped<IParentRepository, EfParentRepository>();
builder.Services.AddScoped<IMessageRepository, EfMessageRepository>();

// Which classes the signed-in teacher may see.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IClassAccess, ClassAccess>();
builder.Services.AddScoped<AssessmentOverviewService>();

// Speech-to-text for children's reading, with the Gemini API.
// The key comes from user-secrets or the Gemini__ApiKey environment
// variable, never from a file in the repository.
builder.Services.Configure<GeminiOptions>(
    builder.Configuration.GetSection("Gemini"));

builder.Services.AddHttpClient<ISpeechTranscriber, GeminiTranscriber>(client =>
{
    client.Timeout = TimeSpan.FromMinutes(3);
});

// Sign-in with a cookie. API calls get 401/403 instead of a redirect
// to the login page.
static bool IsApiRequest(HttpRequest request) =>
    request.Path.StartsWithSegments("/api");

var authentication = builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme);

authentication.AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";

        options.Cookie.Name = "OxuMen.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Events.OnValidatePrincipal = AppClaims.ValidatePrincipalAsync;

        options.Events.OnRedirectToLogin = context =>
        {
            if (IsApiRequest(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            }
            else
            {
                context.Response.Redirect(context.RedirectUri);
            }

            return Task.CompletedTask;
        };

        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (IsApiRequest(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            }
            else
            {
                context.Response.Redirect(context.RedirectUri);
            }

            return Task.CompletedTask;
        };
    });

// "Sign in with Google", only when a client ID and secret are set (from
// user-secrets or the Authentication__Google__ClientId / ClientSecret
// environment variables). Google's answer is first kept in a short-lived
// cookie; GoogleController then signs in to the linked OxuMen account.
var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];

if (!string.IsNullOrWhiteSpace(googleClientId) &&
    !string.IsNullOrWhiteSpace(googleClientSecret))
{
    authentication.AddCookie(GoogleSignIn.ExternalScheme, options =>
    {
        options.Cookie.Name = "OxuMen.External";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(15);
        options.SlidingExpiration = false;
    });

    authentication.AddGoogle(GoogleSignIn.Scheme, options =>
    {
        options.ClientId = googleClientId;
        options.ClientSecret = googleClientSecret;
        options.SignInScheme = GoogleSignIn.ExternalScheme;
        options.CallbackPath = "/signin-google";

        // Google answers with a normal redirect, so Lax works and also
        // lets sign-in work on http://localhost.
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;

        // "Cancel" on Google's page, or any other failure: back to the
        // sign-in page with a message instead of an error page.
        options.Events.OnRemoteFailure = context =>
        {
            context.Response.Redirect("/Account/Login?google=failed");
            context.HandleResponse();
            return Task.CompletedTask;
        };
    });
}

builder.Services.AddAuthorization(options =>
{
    // Every page needs a signed-in user unless it is marked
    // [AllowAnonymous]. Role checks are added per controller.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Slows down password guessing: 10 login attempts per minute per address.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Each transcription costs Gemini usage: 20 a minute per teacher.
    options.AddPolicy("transcribe", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.Identity?.Name ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();

// Create the database on first run and bring in any old JSON data.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<OxuMenDbContext>();

    await db.Database.EnsureCreatedAsync();

    // Adds the Users table to a database created before logins existed.
    await UserSetup.EnsureUsersTableAsync(db);
    await UserSetup.EnsureTeacherClassesTableAsync(db);
    await UserSetup.EnsureParentTablesAsync(db);
    await UserSetup.EnsureExternalLoginsTableAsync(db);

    await JsonDataImporter.ImportAsync(
        db,
        dataDirectory,
        app.Logger);

    await UserSetup.SeedAccountsAsync(
        scope.ServiceProvider,
        app.Configuration,
        app.Logger);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(CultureInfo.InvariantCulture),
    SupportedCultures = new[] { CultureInfo.InvariantCulture },
    SupportedUICultures = new[] { CultureInfo.InvariantCulture }
});

app.UseStaticFiles();

app.UseRouting();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// "/" sends admins to the teacher list, teachers to their classes and
// students to their own page.
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Start}/{id?}");

app.Run();
