using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using ShopCoreBatchImportApi.Infrastructure;

namespace ShopCoreBatchImportApi.Tests.Endpoints;

/// <summary>
/// Arranca la API real sustituyendo Npgsql por SQLite en memoria (una conexión abierta por instancia).
/// </summary>
public sealed class ProductImportApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public ProductImportApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ShopCoreDbContext>>();

            // EF Core 9+ registra IDbContextOptionsConfiguration<TContext> (tipo no público) con la config de Npgsql.
            foreach (var descriptor in services
                .Where(d => d.ServiceType.IsGenericType
                    && d.ServiceType.Name.StartsWith("IDbContextOptionsConfiguration", StringComparison.Ordinal)
                    && d.ServiceType.GenericTypeArguments[0] == typeof(ShopCoreDbContext))
                .ToList())
            {
                services.Remove(descriptor);
            }

            services.RemoveAll<ShopCoreDbContext>();

            services.AddDbContext<ShopCoreDbContext>(options => options
                .UseSqlite(_connection)
                .AddInterceptors(new ThrowOnSaveInterceptor(() => ThrowOnSave)));
        });
    }

    /// <summary>
    /// Si es true, <c>SaveChangesAsync</c> lanza <see cref="DbUpdateException"/> (simula la carrera en el índice único de sku).
    /// </summary>
    public bool ThrowOnSave { get; set; }

    private sealed class ThrowOnSaveInterceptor(Func<bool> shouldThrow) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (shouldThrow())
            {
                throw new DbUpdateException("Violación simulada del índice único ix_products_sku.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        using var scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ShopCoreDbContext>().Database.EnsureCreated();

        return host;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
