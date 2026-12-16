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
