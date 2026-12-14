using System.Threading.RateLimiting;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SicakSoguk.Api.Data;
using SicakSoguk.Api.Data.Entities;
using SicakSoguk.Api.Engine;
using SicakSoguk.Api.Hubs;
using SicakSoguk.Api.Middleware;
using SicakSoguk.Api.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("DefaultConnection bağlantı dizesi bulunamadı.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<WalletService>();
builder.Services.AddSingleton<MapCatalogService>();
builder.Services.AddSingleton<LcaEngine>();
builder.Services.AddSingleton<SmartBotEngine>();
builder.Services.AddSingleton<RoomManagerService>();

var jwtSection = builder.Configuration.GetSection("Jwt");
var secretKey = jwtSection["SecretKey"]
    ?? throw new InvalidOperationException("Jwt:SecretKey ayarı eksik.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/game"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSignalR();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var redisConnection = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379,abortConnect=false";
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(redisConnection));
builder.Services.AddSingleton<RateLimiterService>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("strict-api", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    service = "SicakSoguk.Api",
    version = "1.0.0-backend",
    utc = DateTimeOffset.UtcNow
}));

// 1. Cihaz Kimliği ile Misafir Girişi / Kayıt
app.MapPost("/api/auth/guest", async (
    GuestLoginRequest request,
    RateLimiterService rateLimiter,
    AppDbContext db,
    JwtTokenService jwtService,
    WalletService walletService,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length > 128)
        return Results.BadRequest(new { errorCode = "INVALID_DEVICE_ID", message = "Geçersiz cihaz kimliği." });

    await rateLimiter.EnsureAllowedAsync($"rl:guest_login:{request.DeviceId.Trim()}", maxRequests: 10, windowSeconds: 60);

    var cleanName = string.IsNullOrWhiteSpace(request.DisplayName)
        ? $"Oyuncu_{Random.Shared.Next(1000, 9999)}"
        : request.DisplayName.Trim();

    if (cleanName.Length > 32)
        cleanName = cleanName[..32];

    var user = await db.Users
        .Include(u => u.Wallet)
        .FirstOrDefaultAsync(u => u.DeviceId == request.DeviceId, ct);

    if (user is null)
    {
        user = new UserProfile
        {
            DeviceId = request.DeviceId.Trim(),
            DisplayName = cleanName,
            PreferredLocale = string.IsNullOrWhiteSpace(request.PreferredLocale) ? "tr" : request.PreferredLocale.Trim(),
            Wallet = new TicketWallet
            {
                TicketsRemaining = GameConstants.FreeTicketsPerDay,
                LastResetDateUtc = DateOnly.FromDateTime(DateTime.UtcNow)
            }
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
    }

    var walletDto = await walletService.GetOrRefreshWalletAsync(user.Id, ct);
    var token = jwtService.GenerateToken(user);

    return Results.Ok(new AuthResponse(user.Id, user.DisplayName, token, walletDto));
});

// 2. Korumalı Cüzdan Sorgulama
app.MapGet("/api/wallet/me", async (
    ClaimsPrincipal principal,
    WalletService walletService,
    CancellationToken ct) =>
{
    var userIdStr = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!Guid.TryParse(userIdStr, out var userId))
        return Results.Unauthorized();

    var wallet = await walletService.GetOrRefreshWalletAsync(userId, ct);
    return Results.Ok(wallet);
}).RequireAuthorization();

// 3. Test Amaçlı 1 Bilet Harcama
app.MapPost("/api/wallet/consume-test", async (
    ClaimsPrincipal principal,
    WalletService walletService,
    CancellationToken ct) =>
{
    var userIdStr = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!Guid.TryParse(userIdStr, out var userId))
        return Results.Unauthorized();

    bool consumed = await walletService.TryConsumeTicketAsync(userId, ct);
    if (!consumed)
        return Results.BadRequest(new { errorCode = "INSUFFICIENT_TICKETS", message = "Yetersiz bilet hakkı." });

    var wallet = await walletService.GetOrRefreshWalletAsync(userId, ct);
    return Results.Ok(wallet);
}).RequireAuthorization();

// 3.5 Ödüllü Reklam Sonrası Bilet Ekleme
app.MapPost("/api/wallet/ad-reward", async (
    ClaimsPrincipal principal,
    System.Text.Json.JsonElement? body,
    WalletService walletService,
    CancellationToken ct) =>
{
    var userIdStr = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!Guid.TryParse(userIdStr, out var userId))
        return Results.Unauthorized();

    int ticketsGranted = 2;
    if (body is { ValueKind: System.Text.Json.JsonValueKind.Object } obj)
    {
        if ((obj.TryGetProperty("ticketsGranted", out var prop) || obj.TryGetProperty("TicketsGranted", out prop)) &&
            prop.TryGetInt32(out var parsed))
        {
            ticketsGranted = parsed;
        }
    }

    var wallet = await walletService.GrantAdRewardAsync(userId, ticketsGranted, ct);
    return Results.Ok(wallet);
}).RequireAuthorization().RequireRateLimiting("strict-api");

// 4. Harita Ağacını Seçilen Dilde Getir
app.MapGet("/api/maps/{difficulty}", (
    Difficulty difficulty,
    string? locale,
    MapCatalogService catalog) =>
{
    var nodes = catalog.GetLocalizedMap(difficulty, locale ?? "tr");
    return Results.Ok(nodes);
});

// 5. LCA Sıcaklık ve Puan Test Endpoint'i
app.MapPost("/api/maps/evaluate-test", (
    LcaTestRequest request,
    MapCatalogService catalog,
    LcaEngine lcaEngine) =>
{
    string secretId = string.IsNullOrWhiteSpace(request.SecretLeafId)
        ? catalog.PickRandomSecretLeaf(request.Difficulty)
        : request.SecretLeafId;

    var eval = lcaEngine.Evaluate(request.Difficulty, secretId, request.GuessLeafId);
    int points = Scoring.PointsFor(eval.Temperature, request.RemainingSeconds);

    return Results.Ok(new
    {
        secretLeafId = secretId,
        guessLeafId = request.GuessLeafId,
        temperature = eval.Temperature.ToString(),
        commonDepth = eval.CommonDepth,
        lcaNodeId = eval.LcaNodeId,
        topCategoryId = eval.TopCategoryId,
        points
    });
});

// 6. Yeni Oda Oluştur
app.MapPost("/api/rooms", async (
    RoomSettingsDto settings,
    ClaimsPrincipal principal,
    RoomManagerService roomManager) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    var displayName = principal.FindFirstValue(ClaimTypes.Name) ?? "Oyuncu";
    if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

    var snapshot = await roomManager.CreateRoomAsync(userId, displayName, settings);
    return Results.Ok(snapshot);
}).RequireAuthorization();

// 7. Mevcut Odaya Katıl
app.MapPost("/api/rooms/{roomCode}/join", async (
    string roomCode,
    ClaimsPrincipal principal,
    RoomManagerService roomManager) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    var displayName = principal.FindFirstValue(ClaimTypes.Name) ?? "Oyuncu";
    if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

    var snapshot = await roomManager.JoinRoomAsync(roomCode, userId, displayName);
    return Results.Ok(snapshot);
}).RequireAuthorization();

// 7b. Odaya Akıllı Bot Ekle
app.MapPost("/api/rooms/{roomCode}/bots", async (
    string roomCode,
    ClaimsPrincipal principal,
    RoomManagerService roomManager) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

    var snapshot = await roomManager.AddBotToRoomAsync(roomCode, userId);
    return Results.Ok(snapshot);
}).RequireAuthorization();

// 8. Oyunu Başlat (Bilet Kontrolü + Tahsilatı ile)
app.MapPost("/api/rooms/{roomCode}/start", async (
    string roomCode,
    ClaimsPrincipal principal,
    RoomManagerService roomManager) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

    var snapshot = await roomManager.StartGameAsync(roomCode, userId);
    return Results.Ok(snapshot);
}).RequireAuthorization();

// 9. Hamleyi Kilitle
app.MapPost("/api/rooms/{roomCode}/lock", async (
    string roomCode,
    LockMoveRequest request,
    ClaimsPrincipal principal,
    RoomManagerService roomManager) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

    var room = roomManager.GetRoomOrThrow(roomCode);
    var reveal = await room.LockMoveAsync(userId, request.LeafNodeId);

    return reveal is null
        ? Results.Ok(new { locked = true, waitingForOthers = true })
        : Results.Ok(new { locked = true, waitingForOthers = false, reveal });
}).RequireAuthorization();

// 10. Oda Durumunu ve Kalan Süreyi Sorgula
app.MapGet("/api/rooms/{roomCode}", async (
    string roomCode,
    RoomManagerService roomManager) =>
{
    var room = roomManager.GetRoomOrThrow(roomCode);
    var (snapshot, remainingSeconds) = await room.GetStateAsync();
    return Results.Ok(new { snapshot, remainingSeconds });
}).RequireAuthorization();

// 11. Kaydedilen Maç Geçmişini Listele
app.MapGet("/api/matches/recent", async (
    AppDbContext db,
    CancellationToken ct) =>
{
    var matches = await db.MatchHistories
        .OrderByDescending(m => m.PlayedAtUtc)
        .Take(10)
        .ToListAsync(ct);

    return Results.Ok(matches);
}).RequireAuthorization();

app.MapHub<GameHub>("/hubs/game");

app.Run();

public sealed record LcaTestRequest(
    Difficulty Difficulty,
    string? SecretLeafId,
    string GuessLeafId,
    int RemainingSeconds = 10);

public sealed record LockMoveRequest(string LeafNodeId);
