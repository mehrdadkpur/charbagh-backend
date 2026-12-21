using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Charbagh.Application.StudentParents.Create;
using Charbagh.Application.StudentParents.GetByParentId;
using Charbagh.Application.StudentParents.UpdateRelationship;
using Charbagh.Application.StudentParents.GetById;
using Charbagh.Application.StudentParents.GetByStudentId;
using Charbagh.Application.StudentParents.Remove;
using Charbagh.Application.Common.Exceptions;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class StudentParentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public StudentParentsController(IMediator mediator, TeacherOwnershipGuard ownershipGuard)
    {
        _mediator = mediator;
        _ownershipGuard = ownershipGuard;
    }

    [HttpPost]
    [HasPermission("StudentParents", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateStudentParentCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentAsync(command.StudentId, User, cancellationToken) ||
            !await _ownershipGuard.CanAccessParentRelationsAsync(command.ParentId, User, cancellationToken)) return NotFound();
        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }
        catch (StudentParentValidationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "اطلاعات اتصال والد معتبر نیست",
                Detail = exception.Message
            });
        }
        catch (DuplicateStudentParentException exception)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "این والد قبلاً به هنرآموز متصل شده است",
                Detail = exception.Message
            });
        }
    }

    [HttpGet("{id:guid}")]
    [HasPermission("StudentParents", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessStudentParentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetStudentParentByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpGet("parent/{parentId:guid}")]
    [HasPermission("StudentParents", PermissionAction.View)]
    public async Task<IActionResult> GetByParentId(Guid parentId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessParentRelationsAsync(parentId, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetStudentParentByParentIdQuery(parentId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("student/{studentId:guid}")]
    [HasPermission("StudentParents", PermissionAction.View)]
    public async Task<IActionResult> GetByStudentId(Guid studentId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessStudentAsync(studentId, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetStudentParentByStudentIdQuery(studentId), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("StudentParents", PermissionAction.Update)]
    public async Task<IActionResult> UpdateRelationShip(Guid id, UpdateStudentParentRelationCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentParentAsync(id, User, cancellationToken)) return NotFound();

        try
        {
            var result = await _mediator.Send(command, cancellationToken);
            return Ok(result);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "نسبت خانوادگی معتبر نیست",
                Detail = exception.Message
            });
        }
    }

    [HttpDelete("{id:guid}")]
    [HasPermission("StudentParents", PermissionAction.Delete)]
    public async Task<IActionResult> RemoveStudentParent(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessStudentParentAsync(id, User, cancellationToken)) return NotFound();
        await _mediator.Send(new RemoveStudentParentCommand(id), cancellationToken);
        return NoContent();
    }
}
