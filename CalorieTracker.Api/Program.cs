using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using CalorieTracker.Api;
using CalorieTracker.Api.Services;
using CalorieTracker.Shared;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
var builder = WebApplication.CreateBuilder(args);

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"]
    ?? throw new InvalidOperationException("Jwt:Key setting not found. Add it using 'dotnet user-secrets set \"Jwt:Key\" \"...\"'.");
var jwtIssuer = jwtSection["Issuer"] ?? "CalorieTracker.Api";
var jwtAudience = jwtSection["Audience"] ?? "CalorieTracker.Client";

var jwtExpireDays = double.TryParse(jwtSection["ExpireDays"], out var d) ? d : 30;
var refreshGraceDays = double.TryParse(jwtSection["RefreshGraceDays"], out var g) ? g : 365;

// Must stay below the mobile client's timeout, so the server never saves a meal the client has already given up on.
builder.Services.AddHttpClient<GeminiService>(client => client.Timeout = TimeSpan.FromSeconds(30));

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,

            ValidateAudience = true,
            ValidAudience = jwtAudience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),

            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("GeminiLimit", context =>
    {
        var key = context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: key,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.AddPolicy("WriteLimit", context =>
    {
        var key = context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: key,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.AddPolicy("TokenLimit", context =>
    {
        // Render is behind Cloudflare: RemoteIpAddress is the proxy, and X-Forwarded-For can be forged by the client.
        var key = context.Request.Headers["CF-Connecting-IP"].FirstOrDefault()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: key,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.RejectionStatusCode = 429;
});

var app = builder.Build();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
// After authentication, because the per-user limits read the user id from the token.
app.UseRateLimiter();

app.MapPost("/api/token", () =>
{

    var newUserId = Guid.NewGuid().ToString();

    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, newUserId)
    };

    var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
    var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    var expires = DateTime.UtcNow.AddDays(jwtExpireDays);

    var token = new JwtSecurityToken(
        issuer: jwtIssuer,
        audience: jwtAudience,
        claims: claims,
        expires: expires,
        signingCredentials: creds
    );

    return Results.Ok(new AuthResponseDto
    {
        Token = new JwtSecurityTokenHandler().WriteToken(token),
        UserId = newUserId,
        ExpiresAtUtc = expires
    });
}).RequireRateLimiting("TokenLimit");

app.MapPost("/api/refresh-token", (
    [FromBody] string oldToken) =>
{
    var tokenHandler = new JwtSecurityTokenHandler();
    var key = Encoding.UTF8.GetBytes(jwtKey);

    try
    {
        var principal = tokenHandler.ValidateToken(oldToken, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(key),
            ValidateLifetime = false 
        }, out var validatedToken);

        if (validatedToken.ValidTo.AddDays(refreshGraceDays) < DateTime.UtcNow) return Results.Unauthorized();

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        var creds = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddDays(jwtExpireDays);

        var newToken = new JwtSecurityToken(jwtIssuer, jwtAudience, claims, expires: expires, signingCredentials: creds);

        return Results.Ok(new AuthResponseDto
        {
            Token = tokenHandler.WriteToken(newToken),
            UserId = userId,
            ExpiresAtUtc = expires
        });
    }
    catch
    {
        return Results.Unauthorized();
    }
}).RequireRateLimiting("TokenLimit");

app.MapPost("/api/analyze-food", async (
    [FromBody] string userInput,
    [FromQuery] string? date,
    GeminiService geminiService,
    AppDbContext dbContext,
    ClaimsPrincipal principal,
    ILoggerFactory loggerFactory,
    CancellationToken cancellationToken) =>
{
    var logger = loggerFactory.CreateLogger("AnalyzeFood");
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userId == null) return Results.Unauthorized();

    if (string.IsNullOrWhiteSpace(userInput)) return Results.BadRequest("Cannot be empty.");

    var targetDate = DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
        ? parsed.Date
        : DateTime.Today;

    try
    {
        var result = await geminiService.AnalyzeFoodAsync(userInput, cancellationToken);
        if (result != null && result.Count > 0)
        {
            foreach (var food in result)
            {
                food.ConsumedDate = targetDate;
                food.UserId = userId;
            }

            dbContext.FoodItems.AddRange(result);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        return Results.Ok(result);
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(ex.Message);
    }
    catch (GeminiException ex)
    {
        logger.LogWarning(ex, "Gemini request failed. UserId: {UserId}", userId);
        return Results.Problem(ex.Message, statusCode: ex.StatusCode);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "AnalyzeFood operation failed. UserId: {UserId}", userId);
        return Results.Problem("An error occurred while processing the request. Please try again.", statusCode: 500);
    }
}).RequireRateLimiting("GeminiLimit").RequireAuthorization();

app.MapGet("/api/get-foods/{dateString}", async (
    string dateString,
    AppDbContext dbContext,
    ClaimsPrincipal principal) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userId == null) return Results.Unauthorized();

    if (!DateTime.TryParse(dateString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var targetDate))
        return Results.BadRequest($"Invalid date format: {dateString}");

    var foods = await dbContext.FoodItems
        .Where(f => f.UserId == userId && f.ConsumedDate == targetDate.Date)
        .ToListAsync();

    return Results.Ok(foods);
}).RequireAuthorization();

app.MapGet("/api/daily-totals/{startString}/{endString}", async (
    string startString,
    string endString,
    AppDbContext dbContext,
    ClaimsPrincipal principal) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userId == null) return Results.Unauthorized();

    if (!DateTime.TryParse(startString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
        || !DateTime.TryParse(endString, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
        return Results.BadRequest("Invalid date format.");
    if (end.Date < start.Date || (end.Date - start.Date).TotalDays > 31)
        return Results.BadRequest("The range must be between 1 and 32 days.");

    var totals = await dbContext.FoodItems
        .Where(f => f.UserId == userId && f.ConsumedDate >= start.Date && f.ConsumedDate <= end.Date)
        .GroupBy(f => f.ConsumedDate)
        .Select(g => new { Date = g.Key, Calories = g.Sum(f => f.Calories) })
        .ToListAsync();

    return Results.Ok(totals.Select(t => new DayTotalDto { Date = DateOnly.FromDateTime(t.Date), Calories = t.Calories }));
}).RequireAuthorization();

app.MapDelete("/api/delete-food/{id}", async (
    int id,
    AppDbContext dbContext,
    ClaimsPrincipal principal) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userId == null) return Results.Unauthorized();

    var food = await dbContext.FoodItems
        .FirstOrDefaultAsync(f => f.Id == id && f.UserId == userId);

    if (food == null) return Results.NotFound();

    dbContext.FoodItems.Remove(food);
    await dbContext.SaveChangesAsync();

    return Results.Ok();
}).RequireRateLimiting("WriteLimit").RequireAuthorization();

app.MapPut("/api/update-food/{id}", async (
    int id,
    [FromBody] FoodItemDto updatedFood,
    AppDbContext dbContext,
    ClaimsPrincipal principal) =>
{
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
    if (userId == null) return Results.Unauthorized();

    if (updatedFood.Calories is < 0 or > 10000)
        return Results.BadRequest("Calories must be between 0 and 10000.");
    if (updatedFood.ProteinGrams < 0 || updatedFood.CarbsGrams < 0 || updatedFood.FatGrams < 0)
        return Results.BadRequest("Macro values cannot be negative.");
    if (updatedFood.ProteinGrams > 10000 || updatedFood.CarbsGrams > 10000 || updatedFood.FatGrams > 10000)
        return Results.BadRequest("Macro values are too high.");
    if (updatedFood.Portion is null || updatedFood.Portion.Length > 200)
        return Results.BadRequest("Portion must be a maximum of 200 characters.");
    if (!Enum.IsDefined(updatedFood.MealType))
        return Results.BadRequest("Invalid meal type.");

    var food = await dbContext.FoodItems
        .FirstOrDefaultAsync(f => f.Id == id && f.UserId == userId);

    if (food == null) return Results.NotFound();

    food.Calories = updatedFood.Calories;
    food.ProteinGrams = updatedFood.ProteinGrams;
    food.CarbsGrams = updatedFood.CarbsGrams;
    food.FatGrams = updatedFood.FatGrams;
    food.Portion = updatedFood.Portion;
    food.MealType = updatedFood.MealType;

    await dbContext.SaveChangesAsync();

    return Results.Ok();
}).RequireRateLimiting("WriteLimit").RequireAuthorization();

app.Run();