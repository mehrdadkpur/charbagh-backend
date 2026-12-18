using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using System.Data;
using Charbagh.Application.Transactions.Cancel;
using Charbagh.Application.Transactions.Create;
using Charbagh.Application.Transactions.GetAll;
using Charbagh.Application.Transactions.GetById;
using Charbagh.Application.Transactions.GetByPayment;
using Charbagh.Application.Transactions.MarkAsFailed;
using Charbagh.Application.Transactions.MarkAsSuccessful;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class TransactionsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public TransactionsController(ISender sender, CharbaghDbContext context, ICurrentUser currentUser)
    {
        _sender = sender;
        _context = context;
        _currentUser = currentUser;
    }

    [HasPermission("Transactions", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create(
        CreateTransactionCommand command,
        CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty)
            return Unauthorized();

        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var result = await _sender.Send(command with { CreatedByUserId = _currentUser.UserId }, cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result);
    }

    [HasPermission("Transactions", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetTransactionByIdQuery(id),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Transactions", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetAllTransactionsQuery(),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Transactions", PermissionAction.View)]
    [HttpGet("payment/{paymentId:guid}")]
    public async Task<IActionResult> GetByPayment(
        Guid paymentId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetTransactionsByPaymentQuery(paymentId),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Transactions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/successful")]
    public async Task<IActionResult> MarkSuccessful(
        Guid id,
        CancellationToken cancellationToken)
    {
        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var result = await _sender.Send(new MarkTransactionSuccessfulCommand(id), cancellationToken);

        var successfulTransaction = await _context.Transactions
            .Include(x => x.Payment).ThenInclude(x => x.Invoice)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (successfulTransaction is not null &&
            successfulTransaction.Type == TransactionType.PaymentReceived &&
            successfulTransaction.Status == TransactionStatus.Successful &&
            successfulTransaction.Payment.Invoice.Description is string invoiceDescription)
        {
            const string markerPrefix = "CB-INITIAL-ASSIGNMENT:";
            var markerIndex = invoiceDescription.IndexOf(markerPrefix, StringComparison.Ordinal);
            if (markerIndex >= 0)
            {
                var rawId = invoiceDescription[(markerIndex + markerPrefix.Length)..].Trim();
                if (Guid.TryParse(rawId, out var assignmentId))
                {
                    var assignment = await _context.LessonAssignments
                        .FirstOrDefaultAsync(x => x.Id == assignmentId, cancellationToken);
                    if (assignment is not null && assignment.Status == LessonAssignmentStatus.AwaitingInitialPayment)
                    {
                        assignment.MarkInitialPaymentConfirmed();
                        await _context.SaveChangesAsync(cancellationToken);
                    }
                }
            }
        }

        await dbTransaction.CommitAsync(cancellationToken);
        return Ok(result);
    }

    [HasPermission("Transactions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/failed")]
    public async Task<IActionResult> MarkFailed(
        Guid id,
        [FromBody] string? description,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new MarkTransactionFailedCommand(
                id,
                description),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Transactions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(
        Guid id,
        [FromBody] string? description,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new CancelTransactionCommand(
                id,
                description),
            cancellationToken);

        return Ok(result);
    }
}