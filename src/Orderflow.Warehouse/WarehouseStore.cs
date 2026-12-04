using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using Orderflow.WarehouseContract;

namespace Orderflow.Warehouse;

internal sealed class WarehouseStore(NpgsqlDataSource dataSource)
{
    public async Task Initialize(CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand("""
            CREATE TABLE IF NOT EXISTS warehouse_dispatches (
                id uuid PRIMARY KEY,
                fingerprint text NOT NULL,
                warehouse_reference text NOT NULL UNIQUE,
                shipped_at timestamptz NOT NULL DEFAULT clock_timestamp()
            )
            """);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<(WarehouseReceipt Receipt, bool Created)?> Accept(Guid id, WarehouseRequest request, CancellationToken ct)
    {
        var normalized = request with { Lines = request.Lines.OrderBy(l => l.Sku, StringComparer.Ordinal).ToArray() };
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized)));
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO warehouse_dispatches (id, fingerprint, warehouse_reference)
            VALUES ($1, $2, $3) ON CONFLICT (id) DO NOTHING
            """, connection, transaction);
        insert.Parameters.Add(new() { Value = id });
        insert.Parameters.Add(new() { Value = fingerprint });
        insert.Parameters.Add(new() { Value = $"WH-{id:N}" });
        var created = await insert.ExecuteNonQueryAsync(ct) == 1;

        var stored = await Read(connection, transaction, id, ct)
            ?? throw new InvalidOperationException("Dispatch was not persisted.");
        await transaction.CommitAsync(ct);
        return stored.Fingerprint == fingerprint ? (stored.Receipt, created) : null;
    }

    public async Task<WarehouseReceipt?> Get(Guid id, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var stored = await Read(connection, null, id, ct);
        return stored?.Receipt;
    }

    private static async Task<(WarehouseReceipt Receipt, string Fingerprint)?> Read(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, Guid id, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT warehouse_reference, shipped_at, fingerprint FROM warehouse_dispatches WHERE id = $1
            """, connection, transaction);
        command.Parameters.Add(new() { Value = id });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
            return null;
        return (new(id, reader.GetString(0), reader.GetFieldValue<DateTimeOffset>(1), "Shipped"), reader.GetString(2));
    }
}
