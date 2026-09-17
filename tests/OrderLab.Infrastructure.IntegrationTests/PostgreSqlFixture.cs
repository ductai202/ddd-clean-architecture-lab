using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace OrderLab.Infrastructure.IntegrationTests;

public static class PostgreSqlFixture
{
    public static DbContextOptions<TContext> CreateOptions<TContext>()
        where TContext : DbContext
    {
        var connectionString = new ConfigurationBuilder()
            .AddUserSecrets<Program>()
            .Build()
            .GetConnectionString("OrderLab");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:OrderLab is required in User Secrets.");
        }

        return new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(connectionString)
            .Options;
    }

    public static Task EnsureCatalogSchema(CancellationToken cancellationToken = default) =>
        Migrate<Catalog.Infrastructure.Persistence.CatalogDbContext>(
            "catalog",
            "products",
            "20260917095815_InitialCatalog",
            cancellationToken);

    public static Task EnsureOrderingSchema(CancellationToken cancellationToken = default) =>
        Migrate<Ordering.Infrastructure.Persistence.OrderingDbContext>(
            "ordering",
            "orders",
            "20260917095824_InitialOrdering",
            cancellationToken);

    public static Task EnsurePaymentSchema(CancellationToken cancellationToken = default) =>
        Migrate<Payment.Infrastructure.Persistence.PaymentDbContext>(
            "payment",
            "payments",
            "20260917095831_InitialPayment",
            cancellationToken);

    public static Task EnsureInventorySchema(CancellationToken cancellationToken = default) =>
        Migrate<Inventory.Infrastructure.Persistence.InventoryDbContext>(
            "inventory",
            "stock_items",
            "20260917095839_InitialInventory",
            cancellationToken);

    private static async Task Migrate<TContext>(
        string schema,
        string table,
        string initialMigrationId,
        CancellationToken cancellationToken)
        where TContext : DbContext
    {
        await using var database = (TContext)Activator.CreateInstance(typeof(TContext), CreateOptions<TContext>())!;
        await database.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
                "MigrationId" character varying(150) NOT NULL,
                "ProductVersion" character varying(32) NOT NULL,
                CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
            );
            """,
            cancellationToken);

        var tableExists = await database.Database
            .SqlQuery<bool>($"""
                SELECT EXISTS (
                    SELECT 1
                    FROM information_schema.tables
                    WHERE table_schema = {schema} AND table_name = {table})
                AS "Value"
                """)
            .SingleAsync(cancellationToken);

        if (tableExists)
        {
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                SELECT {initialMigrationId}, '10.0.0'
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM "__EFMigrationsHistory"
                    WHERE "MigrationId" = {initialMigrationId})
                """,
                cancellationToken);
        }

        await database.Database.MigrateAsync(cancellationToken);
    }

}