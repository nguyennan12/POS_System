using POS.Application.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;
using POS.Infrastructure.Persistence;

namespace POS.Api.Extensions;

public static class MigrationExtensions
{
    public static async Task ApplySchemaMigrationsAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        using var scope = app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public static async Task ApplyMigrationsAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        using var scope = app.Services.CreateScope();
        var migrationService = scope.ServiceProvider.GetRequiredService<IMigrationService>();
        await migrationService.ExecuteAsync(cancellationToken);
    }
}
