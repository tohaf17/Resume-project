using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using ResumeMaker.Application.Interfaces.Services;
using ResumeMaker.Application.Options;
using ResumeMaker.Domain.Entities;
using ResumeMaker.Domain.Enums;
using ResumeMaker.Infrastructure;
using ResumeMaker.Infrastructure.BackgroundServices;
using ResumeMaker.Infrastructure.Persistence;
using ResumeMaker.Infrastructure.Services;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddOutputCache(options => options.AddPolicy("public-content", policy =>
    policy.Expire(TimeSpan.FromMinutes(5)).Tag("public-content")));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<IResumeService, ResumeService>();

builder.Services.Configure<JwtOptions>(
    builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<StripeOptions>(
    builder.Configuration.GetSection(StripeOptions.SectionName));
builder.Services.Configure<OAuthIntegrationsOptions>(
    builder.Configuration.GetSection(OAuthIntegrationsOptions.SectionName));
builder.Services.Configure<AdminAccessOptions>(
    builder.Configuration.GetSection(AdminAccessOptions.SectionName));

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
          ?? throw new InvalidOperationException("Jwt section is missing");

if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException(
        "Jwt:Key is not set. Run: dotnet user-secrets set \"Jwt:Key\" \"<key>\"");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                if (context.Request.Path.StartsWithSegments("/api/account/deletion"))
                    return;

                var sidClaim = context.Principal?.FindFirst("sid")?.Value;
                if (string.IsNullOrWhiteSpace(sidClaim) || !Guid.TryParse(sidClaim, out var sessionId))
                    return;

                var dbContext = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var isRevoked = await dbContext.RefreshTokens
                    .AsNoTracking()
                    .AnyAsync(
                        t => t.Id == sessionId && t.RevokedAt != null,
                        context.HttpContext.RequestAborted);

                if (isRevoked)
                {
                    context.Fail("Сесію було завершено.");
                }
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("ReadAccountDeletionStatus", policy =>
        policy.RequireAuthenticatedUser()
              .RequireClaim(ClaimTypes.NameIdentifier));
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("PublicApiPolicy", policy =>
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (origins.Length == 0 && !builder.Environment.IsDevelopment())
            throw new InvalidOperationException("Cors:AllowedOrigins must be configured outside Development.");

        if (origins.Length == 0)
            policy.AllowAnyOrigin();
        else
            policy.WithOrigins(origins);

        policy.AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("guest-pdf", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("ip-limit", httpContext =>
    {
        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ipAddress,
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });

    options.AddPolicy("admin-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("telegram-verify", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    options.AddPolicy("guest-draft", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.Configure<TelegramBotOptions>(
    builder.Configuration.GetSection(TelegramBotOptions.SectionName));

builder.Services.AddScoped<IAccountDeletionService, AccountDeletionService>();
builder.Services.AddHostedService<AccountDeletionBackgroundService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", builder.Environment.IsDevelopment()))
        await dbContext.Database.MigrateAsync();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

    var adminEmail = builder.Configuration["AdminBootstrap:Email"];
    var adminPassword = builder.Configuration["AdminBootstrap:Password"];
    if (!string.IsNullOrWhiteSpace(adminEmail) &&
        !string.IsNullOrWhiteSpace(adminPassword) &&
        !await dbContext.Users.AnyAsync(u => u.Email == adminEmail))
    {
        dbContext.Users.Add(new User
        {
            Id = Guid.NewGuid(),
            Email = adminEmail,
            PasswordHash = passwordHasher.HashPassword(adminPassword),
            Role = UserRole.Admin,
            CreatedAt = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();
    }

    var requiredFeatures = new (Guid Id, string Code, string Name)[]
    {
        (Guid.Parse("10000000-0000-0000-0000-000000000001"), "EXPORT_DOCX", "Експорт DOCX"),
        (Guid.Parse("10000000-0000-0000-0000-000000000002"), "COLOR_CUSTOMIZATION", "Налаштування кольорів"),
        (Guid.Parse("10000000-0000-0000-0000-000000000003"), "PREMIUM_TEMPLATE", "Premium-шаблони")
    };
    var existingFeatureCodes = await dbContext.Features.Select(f => f.Code).ToListAsync();
    var addedFeatures = false;
    foreach (var (id, code, name) in requiredFeatures)
    {
        if (!existingFeatureCodes.Contains(code, StringComparer.OrdinalIgnoreCase))
        {
            dbContext.Features.Add(new Feature { Id = id, Code = code, Name = name });
            addedFeatures = true;
        }
    }
    if (addedFeatures)
        await dbContext.SaveChangesAsync();

    var templateSeedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    if (!await dbContext.ResumeTemplates.AnyAsync())
    {
        dbContext.ResumeTemplates.AddRange(
            new ResumeTemplate
            {
                Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                Name = "Мінімалістичний класичний",
                Slug = "minimalist-classic",
                Description = "Чистий одноколонковий шаблон, що ідеально проходить ATS-системи.",
                Category = "IT & Tech",
                PreviewImageUrl = "/images/templates/minimalist-classic.png",
                PreviewBlobKey = "",
                LayoutBlobKey = "",
                StructureSchemaJson = "{\"columns\":1,\"theme\":\"light\"}",
                RendererKey = "classic-v1",
                IsPremium = false,
                IsActive = true,
                IsPublished = true,
                CreatedAt = templateSeedDate,
                UpdatedAt = templateSeedDate
            },
            new ResumeTemplate
            {
                Id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                Name = "Сучасний двоколонковий",
                Slug = "modern-two-column",
                Description = "Акцентний шаблон із бічною панеллю для навичок та контактів.",
                Category = "Design & Creative",
                PreviewImageUrl = "/images/templates/modern-two-column.png",
                PreviewBlobKey = "",
                LayoutBlobKey = "",
                StructureSchemaJson = "{\"columns\":2,\"theme\":\"accent-blue\"}",
                RendererKey = "modern-two-column-v1",
                IsPremium = true,
                IsActive = true,
                IsPublished = true,
                CreatedAt = templateSeedDate,
                UpdatedAt = templateSeedDate
            });
        await dbContext.SaveChangesAsync();
    }

    if (!await dbContext.TariffPlans.AnyAsync(p => p.IsActive && p.Price > 0))
    {
        var now = DateTime.UtcNow;
        var allFeatures = await dbContext.Features.ToListAsync();
        var existingPro = await dbContext.TariffPlans
            .Include(p => p.Features)
            .FirstOrDefaultAsync(p => p.Name == "Pro");

        if (existingPro is not null)
        {
            existingPro.IsActive = true;
            existingPro.Price = existingPro.Price > 0 ? existingPro.Price : 199m;
            existingPro.Currency = string.IsNullOrWhiteSpace(existingPro.Currency) ? "UAH" : existingPro.Currency;
            existingPro.DurationDays = existingPro.DurationDays > 0 ? existingPro.DurationDays : 30;
            existingPro.UpdatedAt = now;

            var linkedFeatureIds = existingPro.Features.Select(f => f.FeatureId).ToHashSet();
            foreach (var feature in allFeatures.Where(f => !linkedFeatureIds.Contains(f.Id)))
            {
                existingPro.Features.Add(new TariffPlanFeature
                {
                    TariffPlanId = existingPro.Id,
                    FeatureId = feature.Id,
                    Feature = feature
                });
            }
        }
        else
        {
            var proPlan = new TariffPlan
            {
                Id = Guid.NewGuid(),
                Name = "Pro",
                Price = 199m,
                Currency = "UAH",
                DurationDays = 30,
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };

            dbContext.TariffPlans.Add(proPlan);
            foreach (var feature in allFeatures)
            {
                proPlan.Features.Add(new TariffPlanFeature
                {
                    TariffPlanId = proPlan.Id,
                    FeatureId = feature.Id,
                    Feature = feature
                });
            }
        }

        await dbContext.SaveChangesAsync();
    }
}

app.UseHttpsRedirection();
app.UseCors("PublicApiPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        !HttpMethods.IsGet(context.Request.Method) &&
        !HttpMethods.IsHead(context.Request.Method) &&
        !HttpMethods.IsOptions(context.Request.Method))
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (!path.Equals("/api/account", StringComparison.OrdinalIgnoreCase))
        {
            var userIdClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(userIdClaim, out var userId))
            {
                var dbContext = context.RequestServices.GetRequiredService<AppDbContext>();
                var isDeletionScheduled = await dbContext.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == userId && u.IsDeletionScheduled, context.RequestAborted);

                if (isDeletionScheduled)
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new
                    {
                        message = "Акаунт заплановано до видалення. Створення та зміна записів заблоковані."
                    });
                    return;
                }
            }
        }
    }

    await next();
});

app.UseOutputCache();
app.MapControllers();

app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapGet("/health/ready", async (
    AppDbContext dbContext,
    Microsoft.Extensions.Options.IOptions<TelegramBotOptions> telegramOptions,
    IConfiguration configuration,
    CancellationToken cancellationToken) =>
{
    try
    {
        if (await dbContext.Database.CanConnectAsync(cancellationToken))
        {
            return Results.Ok(new
            {
                status = "ready",
                telegramBotConfigured = TelegramBotWorker.IsTokenConfigured(telegramOptions.Value, configuration),
                telegramBotPolling = TelegramBotWorker.IsPollingActive
            });
        }
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
        throw;
    }
    catch
    {
    }

    return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
});

app.Run();

public partial class Program
{
}
