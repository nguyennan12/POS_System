using POS.Api.Exceptions;
using POS.Api.Extensions;
using POS.Api.Hubs;
using POS.Api.Middleware;
using POS.Application;
using POS.Infrastructure;
using POS.Infrastructure.Logging;
using POS.Infrastructure.Persistence;
using Prometheus;
using Serilog;

// ---------- 1. Bootstrap Logger ----------
var currentEnv = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
var envLabel = currentEnv.Equals("Development", StringComparison.OrdinalIgnoreCase) ? "dev" : currentEnv.ToLower();
var lokiUrl = Environment.GetEnvironmentVariable("Serilog__LokiUrl");

Log.Logger = SerilogLokiConfiguration
    .Configure(new LoggerConfiguration(), lokiUrl, env: envLabel)
    .CreateLogger();

try
{
    var migrateOnly = args.Contains("--migrate-only", StringComparer.OrdinalIgnoreCase);
    var builder = WebApplication.CreateBuilder(args.Where(arg =>
        !arg.Equals("--migrate-only", StringComparison.OrdinalIgnoreCase)).ToArray());

    // ---------- 2. Serilog Host Integration ----------
    var appEnv = builder.Environment.IsDevelopment() ? "dev" : builder.Environment.EnvironmentName.ToLower();
    builder.Host.UseSerilog((context, services, configuration) =>
        SerilogLokiConfiguration.Configure(
            configuration,
            context.Configuration["Serilog:LokiUrl"],
            env: appEnv));

    // ---------- 3. Exceptions & Problem Details ----------
    builder.Services.AddProblemDetails();
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // ---------- 4. Dependency Injection (Application + Infrastructure) ----------
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddPaymentRealtime(builder.Configuration);
    builder.Services.AddHostedService<POS.Api.Services.SePayMetricsService>();

    // ---------- 5. Authentication & Authorization ----------
    builder.Services.AddPosAuthentication(builder.Configuration);
    builder.Services.AddAuthorization();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddScoped<POS.Api.Auth.CurrentUser>();
    builder.Services.AddScoped<POS.Application.Abstractions.Auth.ICurrentUser>(sp => sp.GetRequiredService<POS.Api.Auth.CurrentUser>());

    // ---------- 6. Controllers & OpenAPI ----------
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        });
    builder.Services.AddOpenApiDocumentation();

    // ---------- 7. Health Checks ----------
    builder.Services.AddHealthChecks()
        .AddNpgSql(builder.Configuration.GetConnectionString("Default")!, name: "postgresql")
        .AddRedis(builder.Configuration["Redis:ConnectionString"]!, name: "redis");

    var app = builder.Build();

    // ---------- 8. Middleware Pipeline ----------
    app.UseExceptionHandler();
    app.UseMiddleware<PaymentWebhookTimingMiddleware>();

    // Prometheus HTTP Metrics (đặt đầu pipeline để bọc toàn bộ request và đo được mọi status code 2xx, 4xx, 5xx)
    app.UseHttpMetrics();

    // Serilog Request Logging
    app.UsePosSerilogRequestLogging();
    app.UseRequestResponseLogging();

    app.MapOpenApiDocumentation();

    // Render terminates TLS at its edge and forwards HTTP to the container.
    if (builder.Configuration.GetValue("Hosting:HttpsRedirectionEnabled", true))
        app.UseHttpsRedirection();
    app.UseMiddleware<PaymentHubOriginMiddleware>();
    app.UseCors();
    app.UseWebSockets();
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapHub<PaymentHub>("/hubs/payment", options => options.CloseOnAuthenticationExpiration = true)
        .RequireCors(PaymentHubExtensions.CorsPolicy);

    // Endpoints: Metrics & Health Checks
    app.MapMetrics();
    app.MapHealthChecks("/health");
    app.MapHealthChecks("/health/db");

    // A one-shot deployment command applies schema changes without starting the API
    // or invoking the development seeders.
    if (migrateOnly)
    {
        await app.ApplySchemaMigrationsAsync();
        return;
    }

    // ---------- 9. Database initialization ----------
    if (app.Environment.IsDevelopment())
    {
        await app.ApplyMigrationsAsync();
    }
    else if (builder.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
    {
        await app.ApplySchemaMigrationsAsync();
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "POS.Api terminated unexpectedly");
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
