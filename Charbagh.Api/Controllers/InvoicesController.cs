using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Charbagh.Application.Invoices.AddInvoiceItem;
using Charbagh.Application.Invoices.CancelInvoice;
using Charbagh.Application.Invoices.ConfirmInvoice;
using Charbagh.Application.Invoices.Create;
using Charbagh.Application.Invoices.GetAll;
using Charbagh.Application.Invoices.GetById;
using Charbagh.Application.Invoices.GetByStudentId;
using Charbagh.Application.Invoices.Update;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class InvoicesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public InvoicesController(IMediator mediator, CharbaghDbContext context, ICurrentUser currentUser)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
    }

    [HasPermission("Invoices", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create( CreateInvoiceCommand command, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [Authorize]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty)
            return Unauthorized();

        var invoices = await _context.Invoices
            .AsNoTracking()
            .Where(x => x.Student.UserId == _currentUser.UserId ||
                x.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active))
            .OrderByDescending(x => x.InvoiceDate)
            .Select(x => new
            {
                x.Id,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                x.InvoiceDate,
                x.Subtotal,
                x.DiscountAmount,
                x.TotalAmount,
                x.PaidAmount,
                x.RemainingAmount,
                Status = (int)x.Status,
                x.Description,
                Items = x.Items.Select(item => new
                {
                    item.Id,
                    item.Description,
                    item.UnitPrice,
                    item.Quantity,
                    item.TotalAmount
                }),
                Payments = x.Payments
                    .OrderByDescending(payment => payment.PaymentDate)
                    .Select(payment => new
                    {
                        payment.Id,
                        payment.Amount,
                        payment.PaymentDate,
                        PaymentMethod = payment.PaymentMethod.Name,
                        payment.ReferenceNumber,
                        Transactions = payment.Transactions
                            .OrderByDescending(transaction => transaction.TransactionDate)
                            .Select(transaction => new
                            {
                                transaction.Id,
                                Type = (int)transaction.Type,
                                Status = (int)transaction.Status,
                                transaction.Amount,
                                transaction.TransactionDate,
                                transaction.ReferenceNumber,
                                transaction.Description
                            })
                    })
            })
            .ToListAsync(cancellationToken);

        return Ok(invoices);
    }

    [HasPermission("Invoices", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        var result =await _mediator.Send(new GetAllInvoicesQuery(), cancellationToken);

        return Ok(result);
    }

    [HasPermission("Invoices", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetInvoiceByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [HasPermission("Invoices", PermissionAction.View)]
    [HttpGet("student/{studentId:guid}")]
    public async Task<IActionResult> GetByStudentId(Guid studentId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetAllInvoicesByStudentIdQuery(studentId), cancellationToken);
        return Ok(result);
    }

    [HasPermission("Invoices", PermissionAction.Delete)]
    [HttpPatch("{id:guid}/cancel")]
    public async Task<IActionResult> CancelInvoice(Guid id  , CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new CancelInvoiceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("Invoices", PermissionAction.Approve)]
    [HttpPatch("{id:guid}/confirm")]
    public async Task<IActionResult> ConfirmInvoice(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new ConfirmInvoiceCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("Invoices", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id,UpdateInvoiceCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
        {
            return BadRequest();
        }
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}