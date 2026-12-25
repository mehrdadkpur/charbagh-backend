using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.UserBranches.Activate;
using Charbagh.Application.UserBranches.Assign;
using Charbagh.Application.UserBranches.GetAll;
using Charbagh.Application.UserBranches.GetById;
using Charbagh.Application.UserBranches.GetByUserId;
using Charbagh.Application.UserBranches.RemoveUserFromBranch;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

public sealed record AssignBranchMembershipRequest(Guid UserId, bool IsDefault = false);

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class UserBranchesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public UserBranchesController(
        ISender sender,
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch)
    {
        _sender = sender;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }

    [HttpPost]
    [HasPermission("UserBranches", PermissionAction.Create)]
    public async Task<IActionResult> Assign(AssignUserToBranchCommand command, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(command with { AssignedBy = _currentUser.UserId }, cancellationToken);
        return CreatedAtAction(nameof(Assign), new { id = result.Id }, result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetUserBranchByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpGet]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetAllUserBranchesQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpGet("user/{userId:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetByUserId(Guid userId, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetUserBranchesByUserIdQuery(userId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("branch/{branchId:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetByBranchId(Guid branchId, CancellationToken cancellationToken)
    {
        if (!IsActiveContextBranch(branchId)) return Forbid();

        var memberships = await _context.UserBranches.AsNoTracking()
            .Where(x => x.BranchId == branchId)
            .OrderBy(x => x.User.FirstName).ThenBy(x => x.User.LastName)
            .Select(x => new
            {
                Id = x.Id,
                UserBranchId = x.Id,
                x.UserId,
                x.User.FirstName,
                x.User.LastName,
                FullName = x.User.FirstName + " " + x.User.LastName,
                x.User.Mobile,
                x.User.Email,
                IsActive = x.IsActive,
                Status = (int)x.User.Status,
                JoinedAt = x.AssignedAt,
                CreatedAt = x.CreatedAt,
                x.IsDefault,
                Roles = x.UserBranchRoles.Select(role => new
                {
                    Id = role.Id,
                    DisplayName = role.Role.DisplayName,
                    IsActive = role.IsActive && role.Role.IsActive
                }).ToList()
            })
            .ToListAsync(cancellationToken);

        return Ok(memberships);
    }

    [HttpGet("branch/{branchId:guid}/available-users")]
    [HasPermission("UserBranches", PermissionAction.Create)]
    public async Task<IActionResult> GetAvailableUsers(Guid branchId, CancellationToken cancellationToken)
    {
        if (!IsActiveContextBranch(branchId)) return Forbid();

        var users = await _context.Users.AsNoTracking()
            .Where(user => (int)user.Status == 1 &&
                !user.UserBranches.Any(membership =>
                    membership.BranchId == branchId && membership.IsActive))
            .OrderBy(user => user.FirstName).ThenBy(user => user.LastName)
            .Select(user => new
            {
                Id = user.Id,
                user.FirstName,
                user.LastName,
                FullName = user.FirstName + " " + user.LastName,
                user.Mobile,
                user.Email,
                NationalIdentificationNumber = user.NationalIdentificationNumber,
                Status = (int)user.Status
            })
            .ToListAsync(cancellationToken);

        return Ok(users);
    }

    [HttpPost("branch/{branchId:guid}")]
    [HasPermission("UserBranches", PermissionAction.Create)]
    public async Task<IActionResult> AssignToBranch(
        Guid branchId,
        [FromBody] AssignBranchMembershipRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsActiveContextBranch(branchId)) return Forbid();
        if (request.UserId == Guid.Empty) return BadRequest(new { message = "کاربر معتبری انتخاب نشده است." });

        var branchIsActive = await _context.Branches.AnyAsync(x => x.Id == branchId && x.IsActive, cancellationToken);
        if (!branchIsActive) return NotFound(new { message = "شعبه فعال پیدا نشد." });

        var result = await _sender.Send(new AssignUserToBranchCommand(
            request.UserId, branchId, request.IsDefault, _currentUser.UserId), cancellationToken);

        return Ok(result);
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("UserBranches", PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        var membershipBranchId = await _context.UserBranches.AsNoTracking()
            .Where(x => x.Id == id).Select(x => (Guid?)x.BranchId).FirstOrDefaultAsync(cancellationToken);
        if (!membershipBranchId.HasValue) return NotFound();
        if (!IsActiveContextBranch(membershipBranchId.Value)) return Forbid();

        var result = await _sender.Send(new ActivateUserBranchCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/remove")]
    [HasPermission("UserBranches", PermissionAction.Delete)]
    public async Task<IActionResult> RemoveUserFromBranch(Guid id, CancellationToken cancellationToken)
    {
        var membershipBranchId = await _context.UserBranches.AsNoTracking()
            .Where(x => x.Id == id).Select(x => (Guid?)x.BranchId).FirstOrDefaultAsync(cancellationToken);
        if (!membershipBranchId.HasValue) return NotFound();
        if (!IsActiveContextBranch(membershipBranchId.Value)) return Forbid();

        await _sender.Send(new RemoveUserFromBranchCommand(id), cancellationToken);
        return NoContent();
    }

    private bool IsActiveContextBranch(Guid branchId) =>
        _currentBranch.HasBranch && _currentBranch.BranchId == branchId;
}
