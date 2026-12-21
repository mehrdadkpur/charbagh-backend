using Charbagh.Application.TeacherInstruments.Activate;
using Charbagh.Application.TeacherInstruments.Create;
using Charbagh.Application.TeacherInstruments.Deactivate;
using Charbagh.Application.TeacherInstruments.GetAll;
using Charbagh.Application.TeacherInstruments.GetById;
using Charbagh.Application.TeacherInstruments.GetByInstrumentId;
using Charbagh.Application.TeacherInstruments.GetByTeacherId;
using Charbagh.Application.TeacherInstruments.Update;
using MediatR;
using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Application.Abstractions.Security;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers.People;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class TeacherInstrumentsController : ControllerBase
{
    private readonly ISender _sender;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly ICurrentBranch _currentBranch;

    public TeacherInstrumentsController(ISender sender, TeacherOwnershipGuard ownershipGuard, ICurrentBranch currentBranch)
    {
        _sender = sender;
        _ownershipGuard = ownershipGuard;
        _currentBranch = currentBranch;
    }

    [HttpPost]
    [HasPermission("Teachers", PermissionAction.Create)]
    public async Task<IActionResult> Create(
        CreateTeacherInstrumentCommand command,
        CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessTeacherAsync(command.TeacherId, cancellationToken)) return NotFound();
        var result = await _sender.Send(
            command,
            cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessTeacherInstrumentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _sender.Send(
            new GetTeacherInstrumentByIdQuery(id),
            cancellationToken);

        return Ok(result);
    }

    [HttpGet]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken)) return Forbid();
        var result = await _sender.Send(
            new GetAllTeacherInstrumentsQuery(),
            cancellationToken);
        var branchTeacherIds = await _ownershipGuard.GetBranchTeacherIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchTeacherIds.Contains(x.TeacherId)).ToList());
    }

    [HttpGet("teacher/{teacherId:guid}")]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetByTeacherId(
        Guid teacherId,
        CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessTeacherAsync(teacherId, cancellationToken)) return NotFound();
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) &&
            !await _ownershipGuard.CanAccessTeacherAsync(teacherId, cancellationToken)) return NotFound();
        var result = await _sender.Send(
            new GetTeacherInstrumentsByTeacherIdQuery(teacherId),
            cancellationToken);

        return Ok(result);
    }

    [HttpGet("instrument/{instrumentId:guid}")]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetByInstrumentId(
        Guid instrumentId,
        CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken)) return Forbid();
        var result = await _sender.Send(
            new GetTeacherInstrumentsByInstrumentIdQuery(instrumentId),
            cancellationToken);
        var branchTeacherIds = await _ownershipGuard.GetBranchTeacherIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchTeacherIds.Contains(x.TeacherId)).ToList());
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Teachers", PermissionAction.Update)]
    public async Task<IActionResult> Update(
        Guid id,
        UpdateTeacherInstrumentCommand command,
        CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();
        if (!await _ownershipGuard.CanAccessTeacherInstrumentAsync(id, cancellationToken)) return NotFound();

        var result = await _sender.Send(
            command,
            cancellationToken);

        return Ok(result);
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Activate(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessTeacherInstrumentAsync(id, cancellationToken)) return NotFound();
        var result = await _sender.Send(
            new ActivateTeacherInstrumentCommand(id),
            cancellationToken);

        return Ok(result);
    }

    [HttpPatch("{id:guid}/deactivate")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Deactivate(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessTeacherInstrumentAsync(id, cancellationToken)) return NotFound();
        var result = await _sender.Send(
            new DeactivateTeacherInstrumentCommand(id),
            cancellationToken);

        return Ok(result);
    }
}