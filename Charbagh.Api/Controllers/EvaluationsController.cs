using Charbagh.Api.Authorization;
using Charbagh.Application.Evaluations.Create;
using Charbagh.Application.Evaluations.GetAll;
using Charbagh.Application.Evaluations.GetById;
using Charbagh.Application.Evaluations.SetComplete;
using Charbagh.Application.Evaluations.SetNotAssigned;
using Charbagh.Application.Evaluations.SetNotComplete;
using Charbagh.Application.Evaluations.SetPartiallyComplete;
using Charbagh.Application.Evaluations.Update;
using Charbagh.Domain.Enums;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class EvaluationsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly ICurrentUser _currentUser;
    private readonly CharbaghDbContext _context;

    public EvaluationsController(IMediator mediator, TeacherOwnershipGuard ownershipGuard, ICurrentUser currentUser, CharbaghDbContext context)
    {
        _mediator = mediator;
        _ownershipGuard = ownershipGuard;
        _currentUser = currentUser;
        _context = context;
    }

    [HttpPost]
    [HasPermission("Evaluations", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateEvaluationCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(command.LessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(command.LessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command with { EvaluatedByUserId = _currentUser.UserId }, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }


    [HasPermission("Evaluations", PermissionAction.View)]
    [HttpGet("session/{lessonSessionId:guid}")]
    public async Task<IActionResult> GetBySession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken))
            return NotFound();

        var result = await _context.Evaluations.AsNoTracking()
            .Where(x => x.LessonSessionId == lessonSessionId)
            .Select(x => new
            {
                x.Id,
                x.LessonSessionId,
                PracticeStatus = (int)x.PracticeStatus,
                x.Score,
                x.Strengths,
                x.Weaknesses,
                x.TeacherComment,
                x.EvaluatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet]
    [HasPermission("Evaluations", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllEvaluationsQuery(), cancellationToken);
        var branchEvaluationIds = await _ownershipGuard.GetBranchEvaluationIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchEvaluationIds.Contains(x.Id)).ToList());
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Evaluations", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new GetEvaluationByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-notassigned")]
    [HasPermission("Evaluations", PermissionAction.Update)]
    public async Task<IActionResult> SetNotAssigned(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetNotAssignedPracticeCompletionStatusEvaluationCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-notcomplete")]
    [HasPermission("Evaluations", PermissionAction.Update)]
    public async Task<IActionResult> SetNotComplete(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetNotCompletePracticeCompletionStatusEvaluationCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-partialycomplete")]
    [HasPermission("Evaluations", PermissionAction.Update)]
    public async Task<IActionResult> SetPartialyComplete(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPartiallyCompletePracticeCompletionStatusEvaluationCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-complete")]
    [HasPermission("Evaluations", PermissionAction.Update)]
    public async Task<IActionResult> SetComplete(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetCompletePracticeCompletionStatusEvaluationCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Evaluations", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateEvaluationCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();

        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessEvaluationAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditEvaluationCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return Ok(result);
    }
}
