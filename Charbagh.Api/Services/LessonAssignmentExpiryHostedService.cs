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
        try { await ExpireUnstartedAssignmentsAsync(stoppingToken); }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
        catch (Exception exception) { _logger.LogError(exception, "Initial lesson assignment expiry processing failed."); }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await ExpireUnstartedAssignmentsAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { _logger.LogError(exception, "Lesson assignment expiry processing failed."); }
        }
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
                        x.CreatedAt <= cutoff)
            .ToListAsync(cancellationToken);
        if (assignments.Count == 0) { await transaction.CommitAsync(cancellationToken); return; }

        var expiredCount = 0;
        var paymentReviewCount = 0;
        foreach (var assignment in assignments)
        {
            if (assignment.Status == LessonAssignmentStatus.AwaitingInitialPayment)
            {
                var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
                var invoice = await context.Invoices.FirstOrDefaultAsync(x =>
                    x.Description != null && x.Description.Contains(marker), cancellationToken);
                if (invoice is not null && invoice.PaidAmount > 0)
                {
                    // A partial/received payment needs manual reconciliation; never strand received funds by auto-expiring it.
                    paymentReviewCount++;
                    continue;
                }
                if (invoice is not null && invoice.Status != InvoiceStatus.Cancelled)
                    invoice.Cancel();
            }

            assignment.Expire(DateOnly.FromDateTime(ToTehranLocal(DateTime.UtcNow)));
            expiredCount++;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        _logger.LogInformation("Expired {Count} lesson assignments based on their original issue date.", expiredCount);
        if (paymentReviewCount > 0)
            _logger.LogWarning("{Count} unstarted assignments have received partial payments and require manual reconciliation.", paymentReviewCount);
    }
}
