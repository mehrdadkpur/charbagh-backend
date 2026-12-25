using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Branches.Activate;
using Charbagh.Application.Branches.Create;
using Charbagh.Application.Branches.Deactivate;
using Charbagh.Application.Branches.GetAll;
using Charbagh.Application.Branches.GetById;
using Charbagh.Application.Branches.Update;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class BranchesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly CharbaghDbContext _context;

    public BranchesController(ISender sender, CharbaghDbContext context)
    {
        _sender = sender;
        _context = context;
    }

    [HttpPost]
    [HasPermission("Branches", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateBranchCommand command, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("Branches", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var branch = await _context.Branches.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Code,
                x.PhoneNumber,
                x.Address,
                x.IsActive,
                x.CreatedAt,
                x.UpdatedAt,
                UserCount = x.UserBranches.Count,
                ActiveUserCount = x.UserBranches.Count(userBranch => userBranch.IsActive),
                ClassroomCount = x.Classrooms.Count,
                InvoiceCount = x.Invoices.Count,
                PaymentCount = x.Payments.Count
            })
            .FirstOrDefaultAsync(cancellationToken);

        return branch is null ? NotFound() : Ok(branch);
    }

    [HttpGet]
    [HasPermission("Branches", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetAllBranchesQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [HasPermission("Branches", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateBranchCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id) return BadRequest();
        var result = await _sender.Send(command, cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("Branches", PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ActivateBranchCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/deactivate")]
    [HasPermission("Branches", PermissionAction.Update)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new DeactivateBranchCommand(id), cancellationToken);
        return Ok(result);
    }
}
