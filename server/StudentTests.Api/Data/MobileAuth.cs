using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using StudentTests.Api.Models;

namespace StudentTests.Api.Data;

public static class MobileTokens
{
    public const string Scheme = "MobileBearer";
    public const int AccessSeconds = 15 * 60;
    public const int RefreshDays = 30;
    public static string Generate() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public static (MobileSession Session, MobileTokenResponse Response) Create(Guid userId)
    {
        var access = Generate();
        var refresh = Generate();
        var now = DateTimeOffset.UtcNow;
        var session = new MobileSession
        {
            Id = Guid.NewGuid(), UserId = userId, AccessHash = Hash(access), RefreshHash = Hash(refresh),
            AccessExpiresAt = now.AddSeconds(AccessSeconds), RefreshExpiresAt = now.AddDays(RefreshDays)
        };
        return (session, new MobileTokenResponse(access, refresh, "Bearer", AccessSeconds, session.RefreshExpiresAt));
    }
}

public sealed record MobileTokenResponse(string AccessToken, string RefreshToken, string TokenType, int ExpiresIn, DateTimeOffset RefreshExpiresAt);

public sealed class MobileBearerHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return AuthenticateResult.NoResult();
        var token = header[7..].Trim();
        if (token.Length != 64) return AuthenticateResult.Fail("Invalid token");
        var hash = MobileTokens.Hash(token);
        var db = Context.RequestServices.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var user = await db.MobileSessions.AsNoTracking().Where(x => x.AccessHash == hash && x.AccessExpiresAt > now)
            .Select(x => x.User).SingleOrDefaultAsync(Context.RequestAborted);
        if (user is null) return AuthenticateResult.Fail("Expired or invalid token");
        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.DisplayName),
            new Claim("login", user.Login), new Claim(ClaimTypes.Role, user.Role)
        ], Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
