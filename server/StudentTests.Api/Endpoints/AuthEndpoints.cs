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

internal static class AuthEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Авторизация");
        routes.MapGet("/api/auth/me", async (ClaimsPrincipal principal, AppDbContext db, CancellationToken ct) =>
        {
            var id = Guid.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var group = await db.Database.SqlQuery<string>($"""
                SELECT g.name AS "Value" FROM study_groups g
                JOIN "Users" u ON u."StudyGroupId"=g.id WHERE u."Id"={id}
                """).ToListAsync(ct);
            return Results.Ok(new UserDto(id.ToString(), principal.FindFirstValue(ClaimTypes.Name)!,
                principal.FindFirstValue("login") ?? principal.FindFirstValue(ClaimTypes.Email)!,
                principal.FindFirstValue(ClaimTypes.Role)!, group.FirstOrDefault(), group.Count != 0));
        }).RequireAuthorization().WithSummary("Текущий аккаунт").Produces<UserDto>(200).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapGet("/api/auth/password-policy", (IWebHostEnvironment env) => Results.Ok(new
        {
            studentMinLength = env.IsDevelopment() ? 4 : 4
        })).WithSummary("Правила пароля").Produces<PasswordPolicyInfo>(200).Produces<ApiError>(500);

        routes.MapPost("/api/auth/register", (RegisterRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
            RegisterStudent(request, db, http, false, ct))
            .WithSummary("Регистрация").Produces<UserDto>(200).Produces<ApiError>(400).Produces<ApiError>(409).Produces<ApiError>(500);

        routes.MapPost("/api/auth/mobile/register", (RegisterRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
            RegisterStudent(request, db, http, true, ct))
            .WithSummary("Регистрация студента и выдача мобильных токенов")
            .Produces<MobileTokenResponse>(200).Produces<ApiError>(400).Produces<ApiError>(409).Produces<ApiError>(500);

        routes.MapPost("/api/auth/login", async (LoginRequest request, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var login = request.Login.Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(x => x.Login == login || x.Email == login, ct);
            if (user is null || new PasswordHasher<AppUser>().VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
                return Results.Json(new { code = "invalid_credentials", message = "Логин или пароль неверны" }, statusCode: StatusCodes.Status401Unauthorized);
            await SignIn(http, user);
            return Results.Ok(ToUserDto(user));
        }).WithSummary("Вход через браузер").Produces<UserDto>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapPost("/api/auth/logout", async (HttpContext http) => { await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme); return Results.NoContent(); }).RequireAuthorization().WithSummary("Выход из браузера").Produces(204).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapPost("/api/auth/mobile/login", async (LoginRequest request, AppDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Login) || string.IsNullOrEmpty(request.Password))
                return Results.BadRequest(new { code = "invalid_request", message = "Укажите логин и пароль" });
            var login = request.Login.Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(x => x.Login == login || x.Email == login, ct);
            if (user is null || new PasswordHasher<AppUser>().VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
                return Results.Json(new { code = "invalid_credentials", message = "Логин или пароль неверны" }, statusCode: StatusCodes.Status401Unauthorized);
            var (session, response) = MobileTokens.Create(user.Id);
            db.MobileSessions.Add(session);
            await db.SaveChangesAsync(ct);
            return Results.Ok(response);
        }).WithSummary("Вход с телефона. Access действует 15 минут, refresh — 30 дней").Produces<MobileTokenResponse>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapPost("/api/auth/mobile/refresh", async (MobileRefreshRequest request, AppDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrEmpty(request.RefreshToken) || request.RefreshToken.Length != 64) return Results.Unauthorized();
            var hash = MobileTokens.Hash(request.RefreshToken);
            var now = DateTimeOffset.UtcNow;
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var existing = await db.MobileSessions.AsNoTracking().SingleOrDefaultAsync(x => x.RefreshHash == hash && x.RefreshExpiresAt > now, ct);
            if (existing is null) return Results.Unauthorized();
            // Consume the old refresh token once, even when two requests arrive together.
            var removed = await db.MobileSessions.Where(x => x.Id == existing.Id && x.RefreshHash == hash)
                .ExecuteDeleteAsync(ct);
            if (removed != 1) return Results.Unauthorized();
            var (session, response) = MobileTokens.Create(existing.UserId);
            db.MobileSessions.Add(session);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Ok(response);
        }).WithSummary("Однократный обмен refreshToken. Сохраните оба новых токена вместе. Повтор старого токена возвращает 401").Produces<MobileTokenResponse>(200).Produces<ApiError>(400).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapPost("/api/auth/mobile/logout", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return Results.Unauthorized();
            var hash = MobileTokens.Hash(header[7..].Trim());
            await db.MobileSessions.Where(x => x.AccessHash == hash).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization().WithSummary("Отзыв обоих токенов текущей сессии").Produces(204).Produces<ApiError>(401).Produces<ApiError>(500);

        routes.MapPost("/api/auth/mobile/delete", async (HttpContext http, AppDbContext db, CancellationToken ct) =>
        {
            if (!http.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
                !http.User.IsInRole("student") ||
                !Guid.TryParse(http.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
                return Results.Forbid();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var users = await db.Users.FromSqlInterpolated($"""SELECT * FROM "Users" WHERE "Id"={id} FOR UPDATE""").ToListAsync(ct);
            if (users.Count == 0) return Results.Unauthorized();
            if (users[0].Role != "student") return Results.Forbid();
            await db.Attempts.Where(a => a.StudentId == id).ExecuteDeleteAsync(ct);
            // Mobile sessions and other student-owned rows have cascading foreign keys.
            await db.Users.Where(u => u.Id == id && u.Role == "student").ExecuteDeleteAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization().WithSummary("Удалить аккаунт студента и связанные данные, отозвать все мобильные токены")
          .Produces(204).Produces<ApiError>(401).Produces<ApiError>(403).Produces<ApiError>(500);
    }

    internal static async Task<IResult> RegisterStudent(RegisterRequest request, AppDbContext db, HttpContext http, bool mobile, CancellationToken ct)
    {
        var displayName = (request.Login ?? "").Trim();
        var login = displayName.ToLowerInvariant();
        // Keep student password requirements the same locally and in production.
        var minimumPasswordLength = 4;
        if (login.Length is < 3 or > 80 || !Regex.IsMatch(login, @"^[\p{L}\p{N}._@+ -]+$") || string.IsNullOrEmpty(request.Password) || request.Password.Length < minimumPasswordLength || request.Password.Length > 128)
            return Results.BadRequest(new { code = "invalid_request", message = $"Проверьте логин (3–80 символов, буквы, цифры, пробелы или . _ @ + -); пароль должен содержать не менее {minimumPasswordLength} символов" });
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        Guid? groupId = null;
        if (!string.IsNullOrWhiteSpace(request.InviteCode))
        {
            groupId = request.InviteCode.Trim().Length <= 64 ? await Invitations.Resolve(db, request.InviteCode, ct) : null;
            if (groupId == null)
                return Results.BadRequest(new ApiError("invalid_invite", "Код группы неверен или отключён."));
        }
        if (await db.Users.AnyAsync(x => x.Login == login || x.Email == login, ct)) return Results.Conflict(new { code = "conflict", message = "Такой логин уже занят" });
        var user = new AppUser { Id = Guid.NewGuid(), Login = login, Email = login, DisplayName = displayName, StudyGroupId = groupId, Role = "student", CreatedAt = DateTimeOffset.UtcNow };
        user.PasswordHash = new PasswordHasher<AppUser>().HashPassword(user, request.Password);
        db.Users.Add(user);
        MobileTokenResponse? tokens = null;
        if (mobile)
        {
            var issued = MobileTokens.Create(user.Id);
            db.MobileSessions.Add(issued.Session);
            tokens = issued.Response;
        }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: "23505" })
        {
            return Results.Conflict(new ApiError("conflict", "Такой логин уже занят"));
        }
        await transaction.CommitAsync(ct);
        if (tokens != null) return Results.Ok(tokens);
        await SignIn(http, user);
        return Results.Ok(ToUserDto(user));
    }

    internal static UserDto ToUserDto(AppUser user) => new(user.Id.ToString(), user.DisplayName, user.Login, user.Role, HasGroupAccess: user.StudyGroupId.HasValue);
    internal static Task SignIn(HttpContext http, AppUser user) => http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("login", user.Login), new Claim(ClaimTypes.Role, user.Role)
        ], CookieAuthenticationDefaults.AuthenticationScheme)));
}
