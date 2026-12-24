using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using SnapPick.API.Auth;
using SnapPick.DAL;
using SnapPick.API.Middleware;
using SnapPick.BLL.Documents;
using SnapPick.BLL.Notifications;
using SnapPick.BLL.Pricing;
using SnapPick.BLL.Services;
using SnapPick.Common.Interfaces;

// Logger: Serilog. Writes to the console and to a daily rolling file in logs/.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, services, cfg) => cfg
        .ReadFrom.Configuration(ctx.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console()
        .WriteTo.File("logs/snappick-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

    // ORM: Entity Framework Core with PostgreSQL, snake_case table and column names.
    builder.Services.AddDbContext<AppDbContext>(o => o
        .UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.EnableRetryOnFailure(3))
        .UseSnakeCaseNamingConvention());

    var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
    if (jwt.Key.Length < 32)
        throw new InvalidOperationException("Jwt:Key must be at least 32 characters. Set it in appsettings.Development.json or the Jwt__Key environment variable.");

    if (!builder.Environment.IsDevelopment() && jwt.Key.StartsWith("dev-only-key"))
        throw new InvalidOperationException("The demo Jwt:Key can't be used outside Development. Set JWT_KEY (Jwt__Key) to a long random secret.");

    builder.Services.AddSingleton(jwt);
    builder.Services.AddSingleton<TokenService>();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<ICurrentUser, CurrentUser>();

    // Business layer (SnapPick.BLL). Pricing uses one strategy per service type.
    builder.Services.AddSingleton<IPricingStrategy, StandardPricing>();
    builder.Services.AddSingleton<IPricingStrategy, ExpressPricing>();
    builder.Services.AddSingleton<IPricingStrategy, EconomyPricing>();
    builder.Services.AddSingleton<IPricingStrategy, ReturnShipmentPricing>();
    builder.Services.AddScoped<PricingService>();
    builder.Services.AddScoped<SettingsService>();
    builder.Services.AddScoped<CapacityService>();
    // Notifications: one strategy per channel; NotificationService uses every channel that can reach a person.
    builder.Services.AddScoped<INotificationChannel, InAppNotificationChannel>();
    builder.Services.AddScoped<INotificationChannel, EmailNotificationChannel>();
    builder.Services.AddSingleton<EmailTemplates>();
    builder.Services.AddSingleton(builder.Configuration.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions());
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
    builder.Services.AddSingleton<EmailOutboxJob>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<EmailOutboxJob>());
    builder.Services.AddScoped<NotificationService>();
    builder.Services.AddScoped<ParcelService>();
    builder.Services.AddScoped<TransferService>();
    builder.Services.AddScoped<ExceptionService>();
    builder.Services.AddScoped<JourneyService>();
    builder.Services.AddScoped<ReportService>();
    builder.Services.AddScoped<DocumentService>();
    builder.Services.AddHostedService<PickupExpiryJob>();
    QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        });
    builder.Services.AddAuthorization();

    // Brute-force protection: log-in and sign-up are limited per client IP.
    builder.Services.AddRateLimiter(o =>
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue("RateLimit:AuthPerMinute", 20),
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
        o.OnRejected = async (ctx, ct) =>
        {
            ctx.HttpContext.Response.ContentType = "application/json";
            await ctx.HttpContext.Response.WriteAsync("{\"title\":\"Too many attempts. Wait a minute and try again.\",\"status\":429}", ct);
        };
    });

    // /health reports whether the API can reach the database (used by Docker and load balancers).
    builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

    // Behind the nginx reverse proxy, trust X-Forwarded-For/Proto so client IPs and HTTPS are seen correctly.
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
    });

    builder.Services.AddControllers()
        .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

    builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
        .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
        .AllowAnyHeader().AllowAnyMethod()));

    // Swagger: interactive API docs at /swagger, with an Authorize button for the JWT token.
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(o =>
    {
        o.SwaggerDoc("v1", new OpenApiInfo
        {
            Title = "Snappick API",
            Version = "v1",
            Description = "Pickup Point Parcel Delivery Management System. Log in with POST /api/auth/login, copy the token, then click Authorize."
        });
        o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste the token from /api/auth/login"
        });
        o.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
        });
        o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
    });

    var app = builder.Build();

    // Startup data tasks, each controlled by configuration (see appsettings*.json and .env.example).
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
            await db.Database.MigrateAsync();
        if (app.Configuration.GetValue("Seed:DemoData", false))
            await DemoSeeder.SeedAsync(db, app.Logger);
        await SettingsService.EnsureDefaults(db);
        await BootstrapAdmin.EnsureAsync(db, app.Configuration, app.Logger);
    }

    app.UseForwardedHeaders();
    app.UseSerilogRequestLogging();
    app.UseMiddleware<ErrorHandlingMiddleware>();
    if (app.Configuration.GetValue("Swagger:Enabled", true))
    {
        app.UseSwagger();
        app.UseSwaggerUI(o => o.DocumentTitle = "Snappick API");
    }
    app.UseCors();
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();
    app.MapControllers();
    app.MapHealthChecks("/health");

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "SnapPick API failed to start");
}
finally
{
    Log.CloseAndFlush();
}

// Lets integration tests start the API with WebApplicationFactory<Program>.
public partial class Program;
