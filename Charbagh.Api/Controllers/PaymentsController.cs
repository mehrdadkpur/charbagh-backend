using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Transactions.Create;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using System.Data;
using Charbagh.Application.Payments.Create;
using Charbagh.Application.Payments.GetAll;
using Charbagh.Application.Payments.GetById;
using Charbagh.Application.Payments.GetByInvoiceId;
using Charbagh.Application.Payments.Update;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class PaymentsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public PaymentsController(ISender sender, CharbaghDbContext context, ICurrentUser currentUser)
    {
        _sender = sender;
        _context = context;
        _currentUser = currentUser;
    }

    [HasPermission("Payments", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create(
        CreatePaymentCommand command,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            command,
            cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result);
    }

    [HasPermission("Payments", PermissionAction.Create)]
    [HasPermission("Transactions", PermissionAction.Create)]
    [HttpPost("with-receipt")]
    public async Task<IActionResult> CreateWithReceipt(
        [FromBody] CreatePaymentWithReceiptRequest request,
        CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty)
            return Unauthorized();

        await using var dbTransaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var payment = await _sender.Send(
            new CreatePaymentCommand(
                request.InvoiceId,
                request.PaymentMethodId,
                _currentUser.UserId,
                request.Amount,
                request.PaymentDate,
                request.ReferenceNumber,
                request.Note),
            cancellationToken);

        var transaction = await _sender.Send(
            new CreateTransactionCommand(
                payment.Id,
                _currentUser.UserId,
                TransactionType.PaymentReceived,
                payment.Amount,
                payment.PaymentDate,
                payment.ReferenceNumber,
                "ثبت دریافت وجه از جزئیات فاکتور؛ در انتظار تأیید وصول"),
            cancellationToken);

        await dbTransaction.CommitAsync(cancellationToken);

        return Ok(new { Payment = payment, Transaction = transaction });
    }

    [Authorize]
    [HttpGet("mine/methods")]
    public async Task<IActionResult> GetMyPaymentMethods(CancellationToken cancellationToken)
    {
        var methods = await _context.PaymentMethods.AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);
        return Ok(methods);
    }

    [Authorize]
    [HttpPost("mine/with-receipt")]
    public async Task<IActionResult> CreateMyPaymentWithReceipt(
        [FromBody] CreatePaymentWithReceiptRequest request,
        CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty) return Unauthorized();
        if (request.Amount <= 0 || request.InvoiceId == Guid.Empty || request.PaymentMethodId == Guid.Empty)
            return BadRequest(new { message = "مبلغ، فاکتور و روش پرداخت معتبر نیست." });

        await using var dbTransaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var invoice = await _context.Invoices.FirstOrDefaultAsync(x =>
            x.Id == request.InvoiceId && (x.Student.UserId == _currentUser.UserId ||
                x.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active)), cancellationToken);
        if (invoice is null) return NotFound(new { message = "فاکتور متعلق به حساب شما نیست یا پیدا نشد." });
        if (invoice.Status is InvoiceStatus.Draft or InvoiceStatus.Cancelled or InvoiceStatus.Paid)
            return Conflict(new { message = "این فاکتور در حال حاضر قابل پرداخت نیست." });
        const string initialMarker = "CB-INITIAL-ASSIGNMENT:";
        if (invoice.Description is string description)
        {
            var markerIndex = description.IndexOf(initialMarker, StringComparison.Ordinal);
            if (markerIndex >= 0 && Guid.TryParse(description[(markerIndex + initialMarker.Length)..].Trim(), out var assignmentId))
            {
                var expired = await _context.LessonAssignments.AnyAsync(x => x.Id == assignmentId && x.Status == LessonAssignmentStatus.Expired, cancellationToken);
                if (expired) return Conflict(new { message = "مهلت این تخصیص پایان یافته و فاکتور جلسه اول دیگر قابل پرداخت نیست." });
            }
        }
        if (await _context.Payments.AnyAsync(payment => payment.InvoiceId == invoice.Id &&
            payment.Transactions.Any(transaction => transaction.Type == TransactionType.PaymentReceived &&
                transaction.Status == TransactionStatus.Pending), cancellationToken))
            return Conflict(new { message = "یک پرداخت برای این فاکتور در انتظار تأیید است؛ تا تعیین نتیجه، پرداخت دیگری ثبت نکنید." });
                if (request.Amount > invoice.RemainingAmount)
            return BadRequest(new { message = "مبلغ پرداخت از مانده فاکتور بیشتر است." });
        if (invoice.Description?.Contains("CB-INITIAL-ASSIGNMENT:", StringComparison.Ordinal) == true &&
            request.Amount != invoice.RemainingAmount)
            return BadRequest(new { message = "برای فعال شدن رزرو جلسه اول، پرداخت کامل مبلغ همان جلسه الزامی است." });
        if (!await _context.PaymentMethods.AnyAsync(x => x.Id == request.PaymentMethodId && x.IsActive, cancellationToken))
            return BadRequest(new { message = "روش پرداخت انتخاب‌شده فعال نیست." });

        var payment = await _sender.Send(new CreatePaymentCommand(
            request.InvoiceId, request.PaymentMethodId, _currentUser.UserId,
            request.Amount, request.PaymentDate == default ? DateTime.UtcNow : request.PaymentDate,
            request.ReferenceNumber, request.Note), cancellationToken);
        var transaction = await _sender.Send(new CreateTransactionCommand(
            payment.Id, _currentUser.UserId, TransactionType.PaymentReceived,
            payment.Amount, payment.PaymentDate, payment.ReferenceNumber,
            "ثبت دریافت وجه توسط هنرجو؛ در انتظار تأیید وصول"), cancellationToken);
        await dbTransaction.CommitAsync(cancellationToken);
        return Ok(new { Payment = payment, Transaction = transaction });
    }

    [HasPermission("Payments", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetPaymentByIdQuery(id),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Payments", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetAllPaymentsQuery(),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Payments", PermissionAction.View)]
    [HttpGet("invoice/{invoiceId:guid}")]
    public async Task<IActionResult> GetByInvoice(
        Guid invoiceId,
        CancellationToken cancellationToken)
    {
        var result = await _sender.Send(
            new GetPaymentsByInvoiceQuery(invoiceId),
            cancellationToken);

        return Ok(result);
    }

    [HasPermission("Payments", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        UpdatePaymentCommand command,
        CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();

        var result = await _sender.Send(
            command,
            cancellationToken);

        return Ok(result);
    }
}
public sealed record CreatePaymentWithReceiptRequest(
    Guid InvoiceId,
    Guid PaymentMethodId,
    decimal Amount,
    DateTime PaymentDate,
    string? ReferenceNumber,
    string? Note);
