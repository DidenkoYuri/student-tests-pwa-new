using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Claims;
using StudentTests.Api.Data;
using StudentTests.Api.Models;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var keyDirectory = Path.Combine(builder.Environment.ContentRootPath, "private-keys");
Directory.CreateDirectory(keyDirectory);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory))
    .SetApplicationName("StudentTests");
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "ПрофПрактика API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http, Scheme = "bearer",
        Description = "Access token мобильного приложения"
    });
    options.OperationFilter<AuthorizedOperationFilter>();
    options.OperationFilter<ApiContractFilter>();
    options.SupportNonNullableReferenceTypes();
    options.SchemaFilter<RequestFieldsFilter>();
});
var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? Environment.GetEnvironmentVariable("DATABASE_URL")
    ?? "Host=localhost;Port=5432;Database=student_tests;Username=student_tests;Password=student_tests_dev";

var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.EnableDynamicJson();
var dataSource = dataSourceBuilder.Build();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(dataSource));
builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = "SessionOrMobile";
    options.DefaultChallengeScheme = "SessionOrMobile";
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignOutScheme = CookieAuthenticationDefaults.AuthenticationScheme;
}).AddPolicyScheme("SessionOrMobile", null, options =>
{
    options.ForwardDefaultSelector = context => context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        ? MobileTokens.Scheme : CookieAuthenticationDefaults.AuthenticationScheme;
}).AddScheme<AuthenticationSchemeOptions, MobileBearerHandler>(MobileTokens.Scheme, _ => { })
.AddCookie(options =>
{
    options.Cookie.Name = "student-tests-session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.Events.OnValidatePrincipal = async context =>
    {
        var claim = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(claim, out var userId))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await db.Users.AnyAsync(user => user.Id == userId, context.HttpContext.RequestAborted))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    };
    options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
});
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Teacher", policy => policy.RequireRole("teacher"));
    options.AddPolicy("Supervisor", policy => policy.RequireRole("teacher", "faculty_head", "group_head"));
    options.AddPolicy("Developer", policy => policy.RequireRole("developer"));
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();
// Protect both the Swagger UI and its OpenAPI document.
var swaggerUser = app.Configuration["Swagger:Username"];
var swaggerPassword = app.Configuration["Swagger:Password"];
if (!app.Environment.IsDevelopment() && (string.IsNullOrWhiteSpace(swaggerUser) || string.IsNullOrWhiteSpace(swaggerPassword)))
    app.Logger.LogWarning("Swagger credentials are not configured; documentation is disabled.");
app.Use(async (context, next) =>
{
    if (!context.Request.Path.StartsWithSegments("/api/swagger")) { await next(); return; }
    if (string.IsNullOrWhiteSpace(swaggerUser) || string.IsNullOrWhiteSpace(swaggerPassword))
    {
        if (app.Environment.IsDevelopment()) { await next(); return; }
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    var header = context.Request.Headers.Authorization.ToString();
    var valid = false;
    if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
    {
        try
        {
            var supplied = Convert.FromBase64String(header[6..].Trim());
            var expected = System.Text.Encoding.UTF8.GetBytes(swaggerUser + ":" + swaggerPassword);
            valid = CryptographicOperations.FixedTimeEquals(SHA256.HashData(supplied), SHA256.HashData(expected));
        }
        catch (FormatException) { }
    }
    if (!valid)
    {
        context.Response.Headers.WWWAuthenticate = "Basic realm=\"Swagger\", charset=\"UTF-8\"";
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    context.Response.Headers.CacheControl = "no-store";
    await next();
});
app.UseSwagger(options =>
{
    options.RouteTemplate = "api/swagger/{documentName}/swagger.json";
    options.PreSerializeFilters.Add((document, request) =>
    {
        document.Servers = [
            new OpenApiServer { Url = "https://profpractica.ru", Description = "Рабочий VPS" },
            new OpenApiServer { Url = "http://localhost:5080", Description = "Локальный API" }
        ];
    });
});
app.UseSwaggerUI(options =>
{
    options.RoutePrefix = "api/swagger";
    options.SwaggerEndpoint("/api/swagger/v1/swagger.json", "ПрофПрактика API v1");
    options.DocumentTitle = "ПрофПрактика API";
});
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = 500;
    await context.Response.WriteAsJsonAsync(new ApiError("internal_error", "Ошибка сервера"));
}));
app.UseStatusCodePages(async status =>
{
    var response = status.HttpContext.Response;
    var code = response.StatusCode switch
    {
        400 => "invalid_request", 401 when status.HttpContext.Request.Path == "/api/auth/mobile/refresh" => "invalid_refresh_token",
        401 => "unauthorized", 403 => "forbidden", 404 => "not_found", 413 => "payload_too_large",
        415 => "unsupported_media_type", _ => "http_error"
    };
    await response.WriteAsJsonAsync(new ApiError(code, Microsoft.AspNetCore.WebUtilities.ReasonPhrases.GetReasonPhrase(response.StatusCode)));
});
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    if ((context.Request.Path.StartsWithSegments("/api/uploads") || context.Request.Path.StartsWithSegments("/uploads"))
        && context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }
    if (context.Request.Path.Value?.EndsWith("/memory-pool.json", StringComparison.OrdinalIgnoreCase) == true)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next();
});
Directory.CreateDirectory(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "uploads"));
app.UseStaticFiles();
// The web proxy forwards /api/ to the API container. Serve uploaded images there too.
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(
        Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "uploads")),
    RequestPath = "/api/uploads"
});
AndroidRelease.Map(app);
GradeScale.Map(app);
AnswerVisibility.Map(app);
SecureQuiz.Map(app);
Invitations.Map(app);
AccessHierarchy.Map(app);
Assignments.Map(app);
MemorySettings.Map(app);

HealthEndpoints.Map(app);
AuthEndpoints.Map(app);
MemoryEndpoints.Map(app);
TopicsEndpoints.Map(app);
AttemptsEndpoints.Map(app);
TeacherEndpoints.Map(app);
AnalyticsEndpoints.Map(app);

await SeedData.InitializeAsync(app);
using (var scope = app.Services.CreateScope())
{
    await GradeScale.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}
await AuthSetup.InitializeAsync(app);
using (var scope = app.Services.CreateScope())
{
    await AnswerVisibility.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await SecureQuiz.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await Assignments.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await MemorySettings.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    await AccessHierarchy.Initialize(scope.ServiceProvider.GetRequiredService<AppDbContext>());
}
app.Run();



