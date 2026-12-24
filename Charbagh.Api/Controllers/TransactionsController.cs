using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Charbagh.Domain.Entities.Identity;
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
    private readonly ICurrentBranch _currentBranch;

    public TransactionsController(ISender sender, CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch)
    {
        _sender = sender;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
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
    [HttpGet("pending-receipts")]
    public async Task<IActionResult> GetPendingReceipts(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return Forbid();

        var receipts = await _context.Transactions
            .AsNoTracking()
            .Where(x => x.Type == TransactionType.PaymentReceived &&
                x.Status == TransactionStatus.Pending &&
                x.Payment.Invoice.Student.User.UserBranches.Any(branch =>
                    branch.BranchId == _currentBranch.BranchId &&
                    branch.IsActive &&
                    branch.Branch.IsActive))
            .OrderBy(x => x.TransactionDate)
            .ThenBy(x => x.CreatedAt)
            .Select(x => new
            {
                TransactionId = x.Id,
                x.PaymentId,
                InvoiceId = x.Payment.InvoiceId,
                StudentId = x.Payment.Invoice.StudentId,
                StudentCode = x.Payment.Invoice.Student.StudentCode,
                StudentName = x.Payment.Invoice.Student.User.FirstName + " " +
                    x.Payment.Invoice.Student.User.LastName,
                InvoiceDescription = x.Payment.Invoice.Description,
                InvoiceDate = x.Payment.Invoice.InvoiceDate,
                InvoiceTotalAmount = x.Payment.Invoice.TotalAmount,
                InvoiceRemainingAmount = x.Payment.Invoice.RemainingAmount,
                PaymentAmount = x.Payment.Amount,
                PaymentDate = x.Payment.PaymentDate,
                PaymentMethodName = x.Payment.PaymentMethod.Name,
                PaymentReferenceNumber = x.Payment.ReferenceNumber,
                PaymentNote = x.Payment.Note,
                TransactionAmount = x.Amount,
                TransactionDate = x.TransactionDate,
                TransactionReferenceNumber = x.ReferenceNumber,
                TransactionDescription = x.Description,
                TransactionStatus = (int)x.Status
            })
            .ToListAsync(cancellationToken);

        return Ok(receipts);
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
        if (!_currentBranch.HasBranch)
                    return Forbid();
        
                var belongsToCurrentBranch = await _context.Transactions
                    .AsNoTracking()
                    .AnyAsync(x => x.Id == id &&
                        x.Payment.Invoice.Student.User.UserBranches.Any(branch =>
                            branch.BranchId == _currentBranch.BranchId &&
                            branch.IsActive &&
                            branch.Branch.IsActive), cancellationToken);
                if (!belongsToCurrentBranch)
                    return NotFound();
        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var wasPendingReceipt = await _context.Transactions.AsNoTracking().AnyAsync(x =>
            x.Id == id && x.Type == TransactionType.PaymentReceived &&
            x.Status == TransactionStatus.Pending, cancellationToken);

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
                    if (assignment is not null &&
                        assignment.Status == LessonAssignmentStatus.AwaitingInitialPayment &&
                        successfulTransaction.Payment.Invoice.RemainingAmount <= 0)
                    {
                        assignment.MarkInitialPaymentConfirmed();
                        await _context.SaveChangesAsync(cancellationToken);
                    }
                }
            }
        }

        if (wasPendingReceipt)
        {
            await QueueReceiptOutcomeNotificationsAsync(
                id,
                "PaymentReceiptApproved",
                "پرداخت شما تأیید شد",
                null,
                cancellationToken);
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
        if (!_currentBranch.HasBranch)
                    return Forbid();
        
                var belongsToCurrentBranch = await _context.Transactions
                    .AsNoTracking()
                    .AnyAsync(x => x.Id == id &&
                        x.Payment.Invoice.Student.User.UserBranches.Any(branch =>
                            branch.BranchId == _currentBranch.BranchId &&
                            branch.IsActive &&
                            branch.Branch.IsActive), cancellationToken);
                if (!belongsToCurrentBranch)
                    return NotFound();
        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var pendingReceipt = await _context.Transactions.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new { x.Type, x.Status })
            .FirstOrDefaultAsync(cancellationToken);
        if (pendingReceipt is null)
            return NotFound();
        if (pendingReceipt.Type == TransactionType.PaymentReceived &&
            pendingReceipt.Status == TransactionStatus.Pending &&
            string.IsNullOrWhiteSpace(description))
            return BadRequest(new { message = "برای رد رسید پرداخت، ثبت دلیل الزامی است." });

        var result = await _sender.Send(
            new MarkTransactionFailedCommand(
                id,
                description),
            cancellationToken);
        if (pendingReceipt.Type == TransactionType.PaymentReceived &&
            pendingReceipt.Status == TransactionStatus.Pending)
        {
            await QueueReceiptOutcomeNotificationsAsync(
                id,
                "PaymentReceiptRejected",
                "رسید پرداخت تأیید نشد",
                description,
                cancellationToken);
        }

        await dbTransaction.CommitAsync(cancellationToken);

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
    private async Task QueueReceiptOutcomeNotificationsAsync(
        Guid transactionId,
        string notificationType,
        string title,
        string? rejectionReason,
        CancellationToken cancellationToken)
    {
        var receipt = await _context.Transactions
            .Include(x => x.Payment)
                .ThenInclude(x => x.Invoice)
                    .ThenInclude(x => x.Student)
                        .ThenInclude(x => x.StudentParents)
                            .ThenInclude(x => x.Parent)
            .FirstOrDefaultAsync(x => x.Id == transactionId, cancellationToken);

        if (receipt is null || receipt.Type != TransactionType.PaymentReceived)
            return;

        var student = receipt.Payment.Invoice.Student;
        var invoiceLabel = string.IsNullOrWhiteSpace(receipt.Payment.Invoice.Description)
            ? "فاکتور آموزشی"
            : receipt.Payment.Invoice.Description
                .Split('|', StringSplitOptions.TrimEntries)[0];

        var message = notificationType == "PaymentReceiptApproved"
            ? $"وصول مبلغ {receipt.Amount:N0} تومان برای {invoiceLabel} تأیید شد."
            : $"رسید پرداخت به مبلغ {receipt.Amount:N0} تومان برای {invoiceLabel} تأیید نشد. دلیل: {rejectionReason?.Trim()}";

        var recipients = student.StudentParents
            .Where(link => link.Parent.Status == ParentStatus.Active)
            .Select(link => link.Parent.UserId)
            .Append(student.UserId)
            .Where(userId => userId != Guid.Empty)
            .Distinct();

        foreach (var recipientId in recipients)
        {
            _context.UserNotifications.Add(UserNotification.Create(
                recipientId,
                notificationType,
                title,
                message,
                "/profile/invoices"));
        }
    }

}