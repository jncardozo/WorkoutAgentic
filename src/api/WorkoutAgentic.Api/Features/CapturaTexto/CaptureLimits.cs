using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WorkoutAgentic.Api.Data;

namespace WorkoutAgentic.Api.Features.CapturaTexto;

public sealed class CaptureLimitsOptions
{
    public int MaxTextLength { get; set; } = 8000;
    public int RequestsPerMinute { get; set; } = 30;
    public int DailyRequestsPerStudent { get; set; } = 100;
    public int DailyRequestsGlobal { get; set; } = 500;
    public int MaxConcurrentRequests { get; set; } = 4;
    public int MaxExercisesPerMessage { get; set; } = 5;
}

public sealed class CaptureUsage
{
    public string Scope { get; set; } = "";
    public DateTime DayUtc { get; set; }
    public int Requests { get; set; }
}

internal sealed class CaptureQuota(CapturasDbContext db, IOptions<CaptureLimitsOptions> options)
{
    public async Task<bool> TryReserveAsync(int studentId, CancellationToken cancellationToken)
    {
        var day = DateTime.UtcNow.Date;
        var student = $"student:{studentId}";
        var limits = options.Value;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // First write serializes SQLite reservations across scopes and app restarts.
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO CaptureUsage (Scope, DayUtc, Requests) VALUES ({"global"}, {day}, 0) ON CONFLICT (Scope, DayUtc) DO NOTHING", cancellationToken);
        var global = await db.CaptureUsage.Where(u => u.Scope == "global" && u.DayUtc == day && u.Requests < limits.DailyRequestsGlobal)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.Requests, u => u.Requests + 1), cancellationToken);
        if (global != 1) return false;
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO CaptureUsage (Scope, DayUtc, Requests) VALUES ({student}, {day}, 0) ON CONFLICT (Scope, DayUtc) DO NOTHING", cancellationToken);
        var personal = await db.CaptureUsage.Where(u => u.Scope == student && u.DayUtc == day && u.Requests < limits.DailyRequestsPerStudent)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.Requests, u => u.Requests + 1), cancellationToken);
        if (personal != 1) return false;
        await db.CaptureUsage.Where(u => u.DayUtc < day.AddDays(-7)).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        // Failed provider calls still consume a reservation, preventing unlimited retry abuse.
        return true;
    }
}

// Process-wide concurrency only; daily budgets above are durable and shared by the DB.
internal sealed class CaptureConcurrency(IOptions<CaptureLimitsOptions> options)
{
    private readonly HashSet<int> _students = [];
    private readonly object _gate = new();

    public IDisposable? TryAcquire(int studentId)
    {
        lock (_gate)
        {
            if (_students.Count >= options.Value.MaxConcurrentRequests || !_students.Add(studentId)) return null;
            return new Lease(this, studentId);
        }
    }

    private sealed class Lease(CaptureConcurrency owner, int studentId) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate) owner._students.Remove(studentId);
        }
    }
}
