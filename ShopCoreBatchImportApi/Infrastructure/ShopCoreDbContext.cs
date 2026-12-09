using Microsoft.EntityFrameworkCore;
using ShopCoreBatchImportApi.Domain;

namespace ShopCoreBatchImportApi.Infrastructure;

public sealed class ShopCoreDbContext(DbContextOptions<ShopCoreDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShopCoreDbContext).Assembly);
    }
}
