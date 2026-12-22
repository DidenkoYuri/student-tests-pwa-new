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

internal static class HealthEndpoints
{
    public static void Map(WebApplication app)
    {
        var routes = app.MapGroup("").WithTags("Состояние");
        routes.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
        {
            var databaseAvailable = await db.Database.CanConnectAsync(ct);
            return Results.Ok(new { status = "ok", database = databaseAvailable ? "connected" : "unavailable" });
        }).WithSummary("Состояние сервера").Produces<HealthInfo>(200).Produces<ApiError>(500);
    }
}
