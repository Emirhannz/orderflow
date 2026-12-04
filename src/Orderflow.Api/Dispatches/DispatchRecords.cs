using Microsoft.EntityFrameworkCore;

namespace Orderflow.Dispatches;

public enum DispatchState { Pending, NeedsReview, Completed }

public sealed class Dispatch
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public string Payload { get; set; } = "";
    public DispatchState State { get; set; }
    public string? WarehouseReference { get; set; }
    public DateTimeOffset? ShippedAt { get; set; }
    public string? LastResult { get; set; }
}

public sealed class DispatchJob
{
    public Guid DispatchId { get; set; }
    public bool Active { get; set; } = true;
    public DateTimeOffset AvailableAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
    public Guid? LeaseToken { get; set; }
    public int Failures { get; set; }
}

public sealed class DispatchAttempt
{
    public Guid Id { get; set; }
    public Guid DispatchId { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Result { get; set; } = "Started";
}

public sealed record DispatchAttemptView(DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string Result);
public sealed record DispatchView(Guid Id, Guid OrderId, DispatchState State, string? WarehouseReference,
    DateTimeOffset? ShippedAt, string? LastResult, DateTimeOffset? NextAttemptAt, IReadOnlyList<DispatchAttemptView> Attempts);

internal static class DispatchMappings
{
    public static void ConfigureDispatches(this ModelBuilder model)
    {
        var dispatch = model.Entity<Dispatch>();
        dispatch.ToTable("dispatches");
        dispatch.Property(d => d.Payload).HasColumnType("jsonb");
        dispatch.Property(d => d.State).HasConversion<string>().HasMaxLength(20);
        dispatch.Property(d => d.WarehouseReference).HasMaxLength(80);
        dispatch.Property(d => d.LastResult).HasMaxLength(40);
        dispatch.HasOne<Data.Order>().WithOne().HasForeignKey<Dispatch>(d => d.OrderId).OnDelete(DeleteBehavior.Restrict);

        var job = model.Entity<DispatchJob>();
        job.ToTable("dispatch_jobs");
        job.HasKey(j => j.DispatchId);
        job.HasOne<Dispatch>().WithOne().HasForeignKey<DispatchJob>(j => j.DispatchId);
        job.HasIndex(j => new { j.AvailableAt, j.DispatchId }).HasFilter(""" "Active" """);

        var attempt = model.Entity<DispatchAttempt>();
        attempt.ToTable("dispatch_attempts");
        attempt.Property(a => a.Result).HasMaxLength(40);
        attempt.HasOne<Dispatch>().WithMany().HasForeignKey(a => a.DispatchId);
        attempt.HasIndex(a => new { a.DispatchId, a.StartedAt, a.Id });
    }
}
