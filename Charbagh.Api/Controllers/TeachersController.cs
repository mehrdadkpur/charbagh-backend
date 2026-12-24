using Charbagh.Api.Authorization;
using Charbagh.Application.Teachers.Activate;
using Charbagh.Application.Teachers.Block;
using Charbagh.Application.Teachers.Create;
using Charbagh.Application.Teachers.GetAll;
using Charbagh.Application.Teachers.GetById;
using Charbagh.Application.Teachers.Suspend;
using Charbagh.Application.Teachers.Unblock;
using Charbagh.Application.Teachers.Update;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Domain.Enums;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class TeachersController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public TeachersController(IMediator mediator, TeacherOwnershipGuard ownershipGuard, CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch)
    {
        _mediator = mediator;
        _ownershipGuard = ownershipGuard;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }


    [Authorize]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken))
            return Forbid();

        var profile = await _context.Teachers.AsNoTracking()
            .Where(x => x.UserId == _currentUser.UserId &&
                x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => new
            {
                x.Id,
                x.PersonnelCode,
                x.EmploymentDate,
                Education = (int?)x.Education,
                x.ExperienceYears,
                x.Biography,
                Status = (int)x.Status,
                FirstName = x.User.FirstName,
                LastName = x.User.LastName,
                Instruments = x.TeacherInstruments.Where(i => i.IsActive)
                    .Select(i => new
                    {
                        i.InstrumentId,
                        InstrumentName = i.Instrument.Name,
                        TeachingLevel = (int)i.TeachingLevel,
                        i.StartTeachingDate
                    }).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        return profile is null ? NotFound() : Ok(profile);
    }

    [HttpPost]
    [HasPermission("Teachers", PermissionAction.Create)]
    public async Task<IActionResult> Create( [FromBody] CreateTeacherCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result);
    }

    [HttpGet]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllTeachersQuery(), cancellationToken);
        var branchTeacherIds = await _ownershipGuard.GetBranchTeacherIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchTeacherIds.Contains(x.Id)).ToList());
    }

    // Public website endpoints expose only active teacher profile fields.
    [HttpGet("public")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublicTeachers(CancellationToken cancellationToken)
    {
        var teachers = await _mediator.Send(new GetAllTeachersQuery(), cancellationToken);

        return Ok(teachers
            .Where(teacher => teacher.Status == TeacherStatus.Active)
            .Select(teacher => new
            {
                teacher.Id,
                teacher.FirstName,
                teacher.LastName,
                teacher.ProfileImageUrl,
                teacher.Education,
                teacher.ExperienceYears,
                teacher.Biography,
                teacher.Status
            }));
    }

    [HttpGet("public/instrument/{instrumentId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublicTeachersForInstrument(Guid instrumentId, CancellationToken cancellationToken)
    {
        var instrumentExists = await _context.Instruments.AnyAsync(x => x.Id == instrumentId && x.IsActive, cancellationToken);
        if (!instrumentExists) return NotFound();

        var teachers = await _context.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active &&
                x.TeacherInstruments.Any(i => i.InstrumentId == instrumentId && i.IsActive))
            .OrderBy(x => x.User.FirstName)
            .ThenBy(x => x.User.LastName)
            .Select(x => new
            {
                x.Id,
                FirstName = x.User.FirstName,
                LastName = x.User.LastName,
                x.User.ProfileImageUrl,
                x.ExperienceYears,
                x.Biography
            })
            .ToListAsync(cancellationToken);

        return Ok(teachers);
    }

    [HttpGet("public/{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublicTeacher(Guid id, CancellationToken cancellationToken)
    {
        var teacher = await _mediator.Send(new GetTeacherByIdQuery(id), cancellationToken);

        if (teacher.Status != TeacherStatus.Active)
            return NotFound();

        return Ok(new
        {
            teacher.Id,
            teacher.FirstName,
            teacher.LastName,
            teacher.ProfileImageUrl,
            teacher.Education,
            teacher.ExperienceYears,
            teacher.Biography,
            teacher.Status
        });
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Teachers", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            if (!await _ownershipGuard.CanAccessTeacherAsync(id, User, cancellationToken)) return NotFound();
            var result = await _mediator.Send(new GetTeacherByIdQuery(id), cancellationToken);
            return Ok(result);

        }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Activate(Guid id , CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessTeacherAsync(id, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new ActivateTeacherCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/suspend")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessTeacherAsync(id, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new SuspendTeacherCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/block")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Block(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessTeacherAsync(id, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new BlockTeacherCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/unblock")]
    [HasPermission("Teachers", PermissionAction.Manage)]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessTeacherAsync(id, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new UnblockTeacherCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Teachers", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id,UpdateTeacherCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (id != command.Id)
        {
            return BadRequest();
        }
        if (!await _ownershipGuard.CanAccessTeacherAsync(id, cancellationToken)) return NotFound();
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}