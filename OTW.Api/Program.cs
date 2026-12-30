using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using OTW.Api;

var builder = WebApplication.CreateBuilder(args);
var configuredDatabasePath = Environment.GetEnvironmentVariable("OTW_DATABASE_PATH");
var databasePath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredDatabasePath)
    ? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OnTheWay",
        "otw.db")
    : configuredDatabasePath);
var dataDirectory = Path.GetDirectoryName(databasePath)!;
Directory.CreateDirectory(dataDirectory);
if (string.IsNullOrWhiteSpace(configuredDatabasePath) && !OperatingSystem.IsWindows())
{
    File.SetUnixFileMode(
        dataDirectory,
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
}
var keyDirectory = Path.Combine(dataDirectory, "keys");
Directory.CreateDirectory(keyDirectory);

builder.Services
    .AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keyDirectory))
    .SetApplicationName("OnTheWay.Api");

builder.Services.AddSingleton(new AppDatabase(databasePath));
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = builder.Environment.IsDevelopment() ? "otw-dev" : "__Host-otw";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("PlatformAdmin", policy =>
        policy.RequireAuthenticatedUser().RequireRole("PlatformAdmin"));
    options.AddPolicy("TenantMember", policy =>
        policy.RequireAuthenticatedUser().RequireClaim(AuthClaims.OrganizationId));
    options.AddPolicy("DistrictAdmin", policy =>
        policy.RequireAuthenticatedUser()
            .RequireRole("DistrictAdmin")
            .RequireClaim(AuthClaims.OrganizationId));
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.Authentication, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

var app = builder.Build();
app.Services.GetRequiredService<AppDatabase>().Initialize();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
var unknownAccountHash = PasswordHash.Create(Guid.NewGuid().ToString());

app.MapGet("/health", (AppDatabase database) =>
    database.IsHealthy()
        ? Results.Ok(new { status = "ok" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.MapPost("/api/bootstrap", (BootstrapRequest request, AppDatabase database) =>
{
    if (!RequestValidation.IsValidPerson(request.AdministratorName)
        || !RequestValidation.IsValidEmail(request.Email)
        || !RequestValidation.IsValidPassword(request.Password))
    {
        return Results.BadRequest(new { error = "Provide a valid administrator name, email, and password (12-128 characters)." });
    }

    return database.TryCreatePlatformAdmin(
        request.AdministratorName.Trim(),
        RequestValidation.NormalizeEmail(request.Email),
        PasswordHash.Create(request.Password))
        ? Results.Created("/api/auth/login", new { message = "Platform administrator created. Sign in to add a district." })
        : Results.Conflict(new { error = "Initial setup has already been completed." });
}).RequireRateLimiting(RateLimitPolicies.Authentication);

app.MapPost("/api/auth/login", async (
    LoginRequest request,
    AppDatabase database,
    HttpContext context) =>
{
    if (!RequestValidation.IsValidEmail(request.Email)
        || string.IsNullOrEmpty(request.Password)
        || request.Password.Length > 128)
    {
        return Results.Unauthorized();
    }

    var account = database.FindAccount(RequestValidation.NormalizeEmail(request.Email));
    var validPassword = PasswordHash.Verify(
        request.Password,
        account?.PasswordHash ?? unknownAccountHash);
    if (account is null || !validPassword)
    {
        return Results.Unauthorized();
    }

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, account.UserId),
        new(ClaimTypes.Name, account.DisplayName),
        new(ClaimTypes.Email, account.Email),
        new(ClaimTypes.Role, account.Role)
    };
    if (account.OrganizationId is not null)
    {
        claims.Add(new Claim(AuthClaims.OrganizationId, account.OrganizationId));
    }

    await context.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
        new AuthenticationProperties { IsPersistent = false });

    return Results.Ok(new
    {
        account.DisplayName,
        account.Role,
        organizationId = account.OrganizationId
    });
}).RequireRateLimiting(RateLimitPolicies.Authentication);

app.MapPost("/api/auth/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.NoContent();
}).RequireAuthorization();

app.MapGet("/api/auth/me", (ClaimsPrincipal user) => Results.Ok(new
{
    userId = user.FindFirstValue(ClaimTypes.NameIdentifier),
    displayName = user.Identity?.Name,
    email = user.FindFirstValue(ClaimTypes.Email),
    role = user.FindFirstValue(ClaimTypes.Role),
    organizationId = user.FindFirstValue(AuthClaims.OrganizationId)
})).RequireAuthorization();

app.MapPost("/api/organizations", (CreateOrganizationRequest request, AppDatabase database) =>
{
    if (!RequestValidation.IsValidOrganizationName(request.Name)
        || !RequestValidation.IsValidPerson(request.AdministratorName)
        || !RequestValidation.IsValidEmail(request.AdministratorEmail)
        || !RequestValidation.IsValidPassword(request.AdministratorPassword))
    {
        return Results.BadRequest(new { error = "Provide valid organization and administrator details; passwords must be 12-128 characters." });
    }

    try
    {
        var organization = database.CreateOrganization(
            request.Name.Trim(),
            request.AdministratorName.Trim(),
            RequestValidation.NormalizeEmail(request.AdministratorEmail),
            PasswordHash.Create(request.AdministratorPassword));
        return Results.Created($"/api/organizations/{organization.Id}", organization);
    }
    catch (Microsoft.Data.Sqlite.SqliteException exception)
        when (exception.SqliteErrorCode == SqliteErrorCodes.Constraint)
    {
        return Results.Conflict(new { error = "The organization name or administrator email is already in use." });
    }
}).RequireAuthorization("PlatformAdmin");

app.MapGet("/api/organizations/current", (ClaimsPrincipal user, AppDatabase database) =>
{
    var organizationId = user.FindFirstValue(AuthClaims.OrganizationId)!;
    var organization = database.FindOrganization(organizationId);
    return organization is null ? Results.NotFound() : Results.Ok(organization);
}).RequireAuthorization("TenantMember");

app.MapGet("/api/schools", (ClaimsPrincipal user, AppDatabase database) =>
    Results.Ok(database.ListSchools(user.FindFirstValue(AuthClaims.OrganizationId)!)))
    .RequireAuthorization("TenantMember");

app.MapPost("/api/schools", (CreateSchoolRequest request, ClaimsPrincipal user, AppDatabase database) =>
{
    if (!RequestValidation.IsValidSchoolName(request.Name))
    {
        return Results.BadRequest(new { error = "School name must be between 1 and 120 characters." });
    }

    try
    {
        var school = database.CreateSchool(
            user.FindFirstValue(AuthClaims.OrganizationId)!,
            request.Name.Trim());
        return Results.Created($"/api/schools/{school.Id}", school);
    }
    catch (Microsoft.Data.Sqlite.SqliteException exception)
        when (exception.SqliteErrorCode == SqliteErrorCodes.Constraint)
    {
        return Results.Conflict(new { error = "A school with that name already exists in this organization." });
    }
}).RequireAuthorization("DistrictAdmin");

app.Run();

public partial class Program;
