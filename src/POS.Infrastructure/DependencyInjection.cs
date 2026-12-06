using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Persistence;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Import;
using POS.Infrastructure.Auth;
using POS.Infrastructure.Cache;
using POS.Infrastructure.Import;
using POS.Infrastructure.Persistence;
using POS.Infrastructure.Persistence.Repositories;
using StackExchange.Redis;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Extensions.Http;
using POS.Application.Abstractions.Payments;
using POS.Application.Abstractions.Notifications;
using POS.Application.UseCases.Payments.DTOs;
using POS.Infrastructure.Payments;
using POS.Infrastructure.Notifications;
using POS.Infrastructure.AI.Groq;

namespace POS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddGroqAi(configuration);

        // ---- PostgreSQL ----
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

        services.AddDbContext<AppDbContext>(options =>
        {
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName));
            options.ConfigureWarnings(w =>
                w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        });

        // ---- Redis ----
        var redisConnectionString = configuration["Redis:ConnectionString"]
            ?? throw new InvalidOperationException("Redis:ConnectionString is not configured.");

        var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
        redisOptions.AbortOnConnectFail = false;

        services.AddSingleton<IConnectionMultiplexer>(_ =>
            ConnectionMultiplexer.Connect(redisOptions));

        services.AddScoped<ICacheService, RedisCacheService>();

        // ---- Repositories / UnitOfWork / Migration ----
        services.AddScoped<IStoreRepository, StoreRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ISupplierRepository, SupplierRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IMemberTierRepository, MemberTierRepository>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IAuditLogRepository, AuditLogRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPosRegisterRepository, PosRegisterRepository>();
        services.AddScoped<IShiftRepository, ShiftRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IMigrationService, MigrationService>();

        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ISkuRepository, SkuRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IPromotionRepository, PromotionRepository>();
        services.AddScoped<IVoucherRepository, VoucherRepository>();
        services.AddScoped<IStockEntryRepository, StockEntryRepository>();
        services.AddScoped<IStockTransactionRepository, StockTransactionRepository>();
        services.AddScoped<IStockBatchRepository, StockBatchRepository>();
        services.AddScoped<IStockInVoucherRepository, StockInVoucherRepository>();
        services.AddScoped<IStockTakeRepository, StockTakeRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IVoucherUsageRepository, VoucherUsageRepository>();
        services.AddScoped<IUnitConversionRepository, UnitConversionRepository>();
        services.AddScoped<IPriceListRepository, PriceListRepository>();
        services.AddScoped<ISystemConfigRepository, SystemConfigRepository>();
        services.AddScoped<ITranslationRepository, TranslationRepository>();
        services.AddScoped<IStoreLayoutRepository, StoreLayoutRepository>();
        services.AddScoped<IAiOrderProposalRepository, AiOrderProposalRepository>();
        if (configuration.GetValue<bool>("StoreLayouts:AiToolsEnabled"))
            POS.Application.UseCases.AI.Tools.StoreLayouts.StoreLayoutAiToolRegistration.AddStoreLayoutAiTools(services);
        if (configuration.GetValue<bool>("AiOrders:Enabled"))
            POS.Application.UseCases.AI.Tools.Orders.AiOrderToolRegistration.AddAiOrderTool(services);
        services.AddScoped<IProductPlacementRepository, ProductPlacementRepository>();
        services.AddScoped<IPickingOrderRepository, PickingOrderRepository>();

        // ---- Excel Services (Reusable Import / Export) ----
        services.AddScoped<POS.Application.Abstractions.Excel.IExcelReader, POS.Infrastructure.Excel.ClosedXmlExcelReader>();
        services.AddScoped<POS.Application.Abstractions.Excel.IExcelExporter, POS.Infrastructure.Excel.ClosedXmlExcelExporter>();
        services.AddScoped<IExcelImportParser, ClosedXmlExcelImportParser>();

        // ---- Reports & Export Job Store ----
        services.AddOptions<POS.Infrastructure.Reports.ReceiptOptions>()
            .Bind(configuration.GetSection(POS.Infrastructure.Reports.ReceiptOptions.SectionName))
            .Validate(o => o.DefaultPaperWidth is 58 or 80, "Receipt paper width must be 58 or 80.")
            .Validate(o => o.FontFamily == "Noto Sans Mono", "Receipt font must be the embedded Noto Sans Mono family.")
            .Validate(o => o.RenderMode is "Raster" or "Text", "Receipt mode must be Raster or Text.")
            .Validate(o => o.CodePage == 1258 && o.PrinterCodePage is >= 0 and <= 255, "Invalid receipt code page.")
            .ValidateOnStart();
        services.AddSingleton(sp => new POS.Application.Abstractions.Reports.ReceiptSettings(
            sp.GetRequiredService<IOptions<POS.Infrastructure.Reports.ReceiptOptions>>().Value.DefaultPaperWidth));
        services.AddSingleton<POS.Application.Abstractions.Reports.IInvoicePdfRenderer, POS.Infrastructure.Reports.QuestPdfInvoiceRenderer>();
        services.AddSingleton<POS.Application.Abstractions.Reports.IThermalReceiptRenderer, POS.Infrastructure.Reports.EscPosReceiptRenderer>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddSingleton<POS.Application.Abstractions.Reports.IReportExportJobStore, POS.Infrastructure.Reports.ReportExportJobStore>();


        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        // ---- Auth ----
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IPinLookupHasher, PinLookupHasher>();
        services.AddScoped<ITokenService, TokenService>();
        services.AddScoped<IPinLoginRateLimiter, PinLoginRateLimiter>();

        // ---- Configuration ----
        services.Configure<JwtOptions>(configuration.GetSection("Jwt"));

        // TODO T58: replace options source with SystemConfigs; keep secrets outside source control.
        services.Configure<MomoOptions>(configuration.GetSection("Payments:MoMo"));
        services.AddOptions<SePayOptions>().Bind(configuration.GetSection("Payments:SePay"))
            .Configure<Microsoft.Extensions.Hosting.IHostEnvironment>((o, env) =>
            {
                // Test-mode payloads must never mutate the production application database.
                if (env.EnvironmentName == "Production" && o.Mode != "Production") o.Enabled = false;
            });
        services.AddOptions<QrPaymentOptions>().Bind(configuration.GetSection("Payments:Qr"))
            .Validate(o => o.LifetimeMinutes is >= 1 and <= 120).ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<QrPaymentOptions>>().Value);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWebhookSignatureVerifier, MomoWebhookSignatureVerifier>();
        services.AddScoped<IWebhookSignatureVerifier, SePayWebhookSignatureVerifier>();
        services.AddHttpClient<MoMoPaymentAdapter>((sp, client) =>
        {
            var endpoint = new Uri(sp.GetRequiredService<IOptions<MomoOptions>>().Value.ApiBaseUrl);
            if (endpoint.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("MoMo requires HTTPS.");
            client.BaseAddress = endpoint;
            client.Timeout = TimeSpan.FromSeconds(30);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddPolicyHandler(HttpPolicyExtensions.HandleTransientHttpError()
            .WaitAndRetryAsync(2, attempt => TimeSpan.FromMilliseconds(200 * attempt)));
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<MoMoPaymentAdapter>());
        services.AddHttpClient<SePayAdapter>(client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<SePayAdapter>());
        services.AddScoped<SePayInbox>();
        services.AddScoped<ISePayInbox>(sp => sp.GetRequiredService<SePayInbox>());
        services.AddScoped<SePaySettlementService>();
        services.AddScoped<ISePayManagement, SePayManagement>();
        services.AddHttpClient<SePayReconciliationService>(client => client.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHostedService<SePayWorker>();
        services.AddScoped<IRealtimeEventPublisher, NoOpRealtimeEventPublisher>();

        return services;
    }
}
