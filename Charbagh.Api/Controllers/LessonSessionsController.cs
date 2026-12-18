using MediatR;
using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Application.LessonSessions.Create;
using Charbagh.Application.LessonSessions.GetById;
using Charbagh.Application.LessonSessions.GetAll;
using Charbagh.Application.LessonSessions.GetByAssignment;
using Charbagh.Application.LessonSessions.Update;
using Charbagh.Application.LessonSessions.Complete;
using Charbagh.Application.LessonSessions.Cancel;
using Charbagh.Application.LessonSessions.StudentAbsent;
using Charbagh.Application.LessonSessions.TeacherAbsent;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Domain.Entities.Finance;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class LessonSessionsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;

    public LessonSessionsController(IMediator mediator, CharbaghDbContext context)
    {
        _mediator = mediator;
        _context = context;
    }

    [HttpPost]
    public async Task<IActionResult> Create( CreateLessonSessionCommand command, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction( nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        var result =await _mediator.Send(new GetAllLessonSessionsQuery(), cancellationToken);

        return Ok(result);
    }

    [HttpGet("assignment/{lessonAssignmentId:guid}")]
    public async Task<IActionResult> GetByAssignment(Guid lessonAssignmentId, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new GetLessonSessionsByAssignmentQuery(lessonAssignmentId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            var result = await _mediator.Send(new GetLessonSessionByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [Authorize]
    [HttpPatch("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var result = await _mediator.Send(new SetTeachingLessonSessionCommand(id), cancellationToken);

        var session = await _context.LessonSessions
            .Include(x => x.LessonAssignment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (session is null)
            return NotFound();

        var assignment = session.LessonAssignment;
        var isPaidInitialSession = assignment.Status == LessonAssignmentStatus.AwaitingFirstSession;
        if (isPaidInitialSession)
        {
            assignment.ActivateAfterFirstSession();
            await _context.SaveChangesAsync(cancellationToken);
        }
        else if (assignment.Status == LessonAssignmentStatus.Active && assignment.PaymentPlan == PaymentPlanType.PerSession)
        {
            if (assignment.SessionFee <= 0)
                return Conflict(new { message = "هزینه هر جلسه برای این تخصیص تعیین نشده است؛ فاکتور صادر نشد." });

            var marker = "CB-SESSION:" + session.Id.ToString("D");
            var alreadyExists = await _context.Invoices
                .AnyAsync(x => x.StudentId == assignment.StudentId &&
                               x.Description != null &&
                               x.Description.Contains(marker), cancellationToken);

            if (!alreadyExists)
            {
                var invoice = Invoice.Create(
                    assignment.StudentId,
                    DateTime.UtcNow,
                    "شهریه جلسه آموزشی | " + marker);

                var item = InvoiceItem.Create(
                    invoice.Id,
                    null,
                    InvoiceItemType.Other,
                    "هزینه یک جلسه آموزشی",
                    assignment.SessionFee,
                    1);

                invoice.AddItem(item);
                invoice.Confirm();
                await _context.Invoices.AddAsync(invoice, cancellationToken);
                await _context.SaveChangesAsync(cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new CancelLessonSessionCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/student-absent")]
    public async Task<IActionResult> StudentAbsent(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new StudentAbsentLessonSessionCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/teacher-absent")]
    public async Task<IActionResult> TeacherAbsent(Guid id, CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(new TeacherAbsentLessonSessionCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id,UpdateLessonSessionCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
        {
            return BadRequest();
        }
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}