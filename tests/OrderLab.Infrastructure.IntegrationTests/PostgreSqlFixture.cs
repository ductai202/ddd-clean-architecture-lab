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
        EnsureSchema<Catalog.Infrastructure.Persistence.CatalogDbContext>("catalog", "products", cancellationToken);

    public static Task EnsureOrderingSchema(CancellationToken cancellationToken = default) =>
        EnsureSchema<Ordering.Infrastructure.Persistence.OrderingDbContext>("ordering", "orders", cancellationToken);

    public static async Task EnsurePaymentSchema(CancellationToken cancellationToken = default)
    {
        await EnsureSchema<Payment.Infrastructure.Persistence.PaymentDbContext>("payment", "payments", cancellationToken);
        await using var database = new Payment.Infrastructure.Persistence.PaymentDbContext(
            CreateOptions<Payment.Infrastructure.Persistence.PaymentDbContext>());
        await database.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS payment.outbox_messages (
                "Id" uuid NOT NULL PRIMARY KEY,
                "EventId" uuid NOT NULL,
                "EventType" character varying(1024) NOT NULL,
                "Payload" jsonb NOT NULL,
                "OccurredAt" timestamp with time zone NOT NULL,
                "AttemptCount" integer NOT NULL,
                "NextAttemptAt" timestamp with time zone NOT NULL,
                "ProcessedAt" timestamp with time zone NULL,
                "FailedAt" timestamp with time zone NULL,
                "LastError" character varying(512) NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_outbox_messages_ProcessedAt_FailedAt_NextAttemptAt"
                ON payment.outbox_messages ("ProcessedAt", "FailedAt", "NextAttemptAt");
            CREATE INDEX IF NOT EXISTS "IX_outbox_messages_EventId"
                ON payment.outbox_messages ("EventId");
            CREATE TABLE IF NOT EXISTS payment.inbox_messages (
                "EventId" uuid NOT NULL,
                "Consumer" character varying(512) NOT NULL,
                "ProcessedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_inbox_messages" PRIMARY KEY ("EventId", "Consumer")
            );
            ALTER TABLE payment.payments ADD COLUMN IF NOT EXISTS "VoidOperationId" uuid NULL;
            CREATE TABLE IF NOT EXISTS payment.reservation_workflows (
                "Id" uuid NOT NULL PRIMARY KEY,
                "PaymentId" uuid NOT NULL,
                "OrderId" uuid NOT NULL UNIQUE,
                "IsFailed" boolean NOT NULL DEFAULT FALSE
            );
            ALTER TABLE payment.reservation_workflows ADD COLUMN IF NOT EXISTS "IsFailed" boolean NOT NULL DEFAULT FALSE;
            CREATE TABLE IF NOT EXISTS payment.reservation_expectations (
                "Id" uuid NOT NULL PRIMARY KEY,
                workflow_id uuid NOT NULL REFERENCES payment.reservation_workflows ("Id") ON DELETE CASCADE,
                "Sku" character varying(64) NOT NULL,
                "Quantity" integer NOT NULL,
                CONSTRAINT "IX_reservation_expectations_workflow_id_Sku" UNIQUE (workflow_id, "Sku")
            );
            CREATE TABLE IF NOT EXISTS payment.received_reservations (
                "Id" uuid NOT NULL PRIMARY KEY,
                workflow_id uuid NOT NULL REFERENCES payment.reservation_workflows ("Id") ON DELETE CASCADE,
                "ReservationId" uuid NOT NULL UNIQUE,
                "Sku" character varying(64) NOT NULL,
                "Quantity" integer NOT NULL
            );
            """,
            cancellationToken);
    }

    public static async Task EnsureInventorySchema(CancellationToken cancellationToken = default)
    {
        await EnsureSchema<Inventory.Infrastructure.Persistence.InventoryDbContext>("inventory", "stock_items", cancellationToken);
        await using var database = new Inventory.Infrastructure.Persistence.InventoryDbContext(
            CreateOptions<Inventory.Infrastructure.Persistence.InventoryDbContext>());
        await database.Database.ExecuteSqlRawAsync(
            """
            ALTER TABLE inventory.stock_items ADD COLUMN IF NOT EXISTS "Version" integer NOT NULL DEFAULT 0;
            CREATE TABLE IF NOT EXISTS inventory.outbox_messages (
                "Id" uuid NOT NULL PRIMARY KEY,
                "EventId" uuid NOT NULL,
                "EventType" character varying(1024) NOT NULL,
                "Payload" jsonb NOT NULL,
                "OccurredAt" timestamp with time zone NOT NULL,
                "AttemptCount" integer NOT NULL,
                "NextAttemptAt" timestamp with time zone NOT NULL,
                "ProcessedAt" timestamp with time zone NULL,
                "FailedAt" timestamp with time zone NULL,
                "LastError" character varying(512) NULL
            );
            CREATE INDEX IF NOT EXISTS "IX_outbox_messages_ProcessedAt_FailedAt_NextAttemptAt"
                ON inventory.outbox_messages ("ProcessedAt", "FailedAt", "NextAttemptAt");
            CREATE INDEX IF NOT EXISTS "IX_outbox_messages_EventId"
                ON inventory.outbox_messages ("EventId");
            CREATE TABLE IF NOT EXISTS inventory.inbox_messages (
                "EventId" uuid NOT NULL,
                "Consumer" character varying(512) NOT NULL,
                "ProcessedAt" timestamp with time zone NOT NULL,
                CONSTRAINT "PK_inbox_messages" PRIMARY KEY ("EventId", "Consumer")
            );
            """,
            cancellationToken);
    }

    private static async Task EnsureSchema<TContext>(
        string schema,
        string table,
        CancellationToken cancellationToken)
        where TContext : DbContext
    {
        await using var database = (TContext)Activator.CreateInstance(typeof(TContext), CreateOptions<TContext>())!;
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
            return;
        }

        var createScript = database.Database.GenerateCreateScript()
            .Replace($"CREATE SCHEMA {schema};", $"CREATE SCHEMA IF NOT EXISTS {schema};", StringComparison.Ordinal);
        await database.Database.ExecuteSqlRawAsync(createScript, cancellationToken);
    }

}