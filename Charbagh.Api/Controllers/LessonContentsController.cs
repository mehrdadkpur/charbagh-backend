using Charbagh.Api.Authorization;
using Charbagh.Application.LessonContents.Create;
using Charbagh.Application.LessonContents.GetAll;
using Charbagh.Application.LessonContents.GetById;
using Charbagh.Application.LessonContents.GetByLessonSession;
using Charbagh.Application.LessonContents.SetTeaching;
using Charbagh.Application.LessonContents.SetPractice;
using Charbagh.Application.LessonContents.SetPerformance;
using Charbagh.Application.LessonContents.SetReview;
using Charbagh.Application.LessonContents.Update;
using Charbagh.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class LessonContentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public LessonContentsController(IMediator mediator, TeacherOwnershipGuard ownershipGuard)
    {
        _mediator = mediator;
        _ownershipGuard = ownershipGuard;
    }

    [HttpPost]
    [HasPermission("LessonContents", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateLessonContentCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(command.LessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(command.LessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllLessonContentsQuery(), cancellationToken);
        var branchContentIds = await _ownershipGuard.GetBranchLessonContentIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchContentIds.Contains(x.Id)).ToList());
    }

    [HttpGet("session/{lessonSessionId:guid}")]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetByLessonSession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetLessonContentsBySessionQuery(lessonSessionId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new GetLessonContentByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-teaching")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetTeaching(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetTeachingLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-practice")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetPractice(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPracticeLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-performance")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetPerformance(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPerformanceLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-review")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetReview(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetReviewLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateLessonContentCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();

        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return Ok(result);
    }
}
