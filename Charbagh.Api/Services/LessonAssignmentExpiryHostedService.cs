using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Enums;
using System.Data;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Services;

public sealed class LessonAssignmentExpiryHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<LessonAssignmentExpiryHostedService> _logger;

    public LessonAssignmentExpiryHostedService(IServiceScopeFactory scopeFactory, ILogger<LessonAssignmentExpiryHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do
        {
            try { await ExpireUnstartedAssignmentsAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { _logger.LogError(exception, "Lesson assignment expiry processing failed."); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        try { return TimeZoneInfo.ConvertTimeFromUtc(normalized, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
    }

    private async Task ExpireUnstartedAssignmentsAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<CharbaghDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var cutoff = DateTime.UtcNow.AddMonths(-1);
        var assignments = await context.LessonAssignments
            .Where(x => (x.Status == LessonAssignmentStatus.PendingTeacherApproval ||
                         x.Status == LessonAssignmentStatus.AwaitingPricing ||
                         x.Status == LessonAssignmentStatus.AwaitingInitialPayment) &&
                        (x.UpdatedAt ?? x.CreatedAt) <= cutoff)
            .ToListAsync(cancellationToken);
        if (assignments.Count == 0) { await transaction.CommitAsync(cancellationToken); return; }

        foreach (var assignment in assignments)
        {
            if (assignment.Status == LessonAssignmentStatus.AwaitingInitialPayment)
            {
                var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
                var invoice = await context.Invoices.FirstOrDefaultAsync(x =>
                    x.Description != null && x.Description.Contains(marker), cancellationToken);
                if (invoice is not null && invoice.PaidAmount == 0 && invoice.Status != InvoiceStatus.Cancelled)
                    invoice.Cancel();
            }
            assignment.Expire(DateOnly.FromDateTime(ToTehranLocal(DateTime.UtcNow)));
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Expired {Count} lesson assignments that were not started within one month.", assignments.Count);
    }
}
