using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Charbagh.Api.Services;

public sealed class ExpenseRecurrenceHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ExpenseRecurrenceHostedService> _logger;

    public ExpenseRecurrenceHostedService(
        IServiceScopeFactory scopeFactory,
        ILogger<ExpenseRecurrenceHostedService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try
            {
                await GenerateDueExpensesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Automatic recurring expense generation failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task GenerateDueExpensesAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<CharbaghDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var today = DateTime.UtcNow.Date;
        var templates = await context.ExpenseRecurrences
            .Where(x => x.IsActive && x.NextDueDate <= today)
            .OrderBy(x => x.NextDueDate)
            .ToListAsync(cancellationToken);

        var generatedCount = 0;
        foreach (var template in templates)
        {
            var safety = 0;
            while (template.IsActive && template.NextDueDate <= today && safety++ < 24)
            {
                var periodKey = template.NextDueDate.ToString("yyyyMMdd");
                var exists = await context.Expenses.AnyAsync(x =>
                    x.RecurrenceId == template.Id && x.RecurrencePeriodKey == periodKey,
                    cancellationToken);

                if (!exists)
                {
                    var expense = Expense.Create(template.BranchId, template.Title,
                        template.Category, template.Amount, template.NextDueDate,
                        template.CreatedByUserId, template.Description);
                    expense.SetRecurrenceSource(template.Id, periodKey);
                    expense.Submit();
                    context.Expenses.Add(expense);
                    generatedCount++;
                }

                template.Advance();
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (generatedCount > 0)
            _logger.LogInformation("Generated {Count} recurring expenses awaiting approval.", generatedCount);
    }
}
