using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Users.GetAll;
using Charbagh.Application.UserBranches.Activate;
using Charbagh.Application.UserBranches.Assign;
using Charbagh.Application.UserBranches.GetAll;
using Charbagh.Application.UserBranches.GetByBranchId;
using Charbagh.Application.UserBranches.GetById;
using Charbagh.Application.UserBranches.GetByUserId;
using Charbagh.Application.UserBranches.RemoveUserFromBranch;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class UserBranchesController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICurrentBranch _currentBranch;

    public UserBranchesController(ISender sender, ICurrentBranch currentBranch)
    {
        _sender = sender;
        _currentBranch = currentBranch;
    }

    private bool IsActiveBranch(Guid branchId) =>
        _currentBranch.HasBranch && branchId == _currentBranch.BranchId;

    [HttpPost("branch/{branchId:guid}")]
    [HasPermission("UserBranches", PermissionAction.Create)]
    public async Task<IActionResult> Assign(
        Guid branchId,
        [FromBody] AssignUserToBranchRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsActiveBranch(branchId))
            return Forbid();

        var command = new AssignUserToBranchCommand(
            request.UserId,
            branchId,
            request.IsDefault);

        var result = await _sender.Send(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet("branch/{branchId:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetByBranchId(Guid branchId, CancellationToken cancellationToken)
    {
        if (!IsActiveBranch(branchId))
            return Forbid();

        var memberships = await _sender.Send(
            new GetUserBranchesByBranchIdQuery(branchId),
            cancellationToken);
        var users = await _sender.Send(new GetAllUsersQuery(), cancellationToken);
        var usersById = users.ToDictionary(user => user.Id);

        var result = memberships
            .Where(membership => usersById.ContainsKey(membership.UserId))
            .Select(membership =>
            {
                var user = usersById[membership.UserId];
                return new
                {
                    id = membership.Id,
                    userBranchId = membership.Id,
                    userId = membership.UserId,
                    firstName = user.FirstName,
                    lastName = user.LastName,
                    fullName = user.FullName,
                    mobile = user.Mobile,
                    email = user.Email,
                    isActive = membership.IsActive,
                    isDefault = membership.IsDefault,
                    joinedAt = membership.AssignedAt
                };
            })
            .ToList();

        return Ok(result);
    }

    [HttpGet("branch/{branchId:guid}/available-users")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetAvailableUsers(Guid branchId, CancellationToken cancellationToken)
    {
        if (!IsActiveBranch(branchId))
            return Forbid();

        var memberships = await _sender.Send(
            new GetUserBranchesByBranchIdQuery(branchId),
            cancellationToken);
        var activeMemberIds = memberships
            .Where(membership => membership.IsActive)
            .Select(membership => membership.UserId)
            .ToHashSet();

        var users = await _sender.Send(new GetAllUsersQuery(), cancellationToken);
        var result = users
            .Where(user => user.Status == UserStatus.Active && !activeMemberIds.Contains(user.Id))
            .OrderBy(user => user.LastName)
            .ThenBy(user => user.FirstName)
            .ToList();

        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetUserBranchByIdQuery(id), cancellationToken);
        if (!IsActiveBranch(result.BranchId))
            return Forbid();

        return Ok(result);
    }

    [HttpGet]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return Forbid();

        var result = await _sender.Send(new GetAllUserBranchesQuery(), cancellationToken);
        return Ok(result.Where(membership => membership.BranchId == _currentBranch.BranchId));
    }

    [HttpGet("user/{userId:guid}")]
    [HasPermission("UserBranches", PermissionAction.View)]
    public async Task<IActionResult> GetByUserId(Guid userId, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return Forbid();

        var result = await _sender.Send(
            new GetUserBranchesByUserIdQuery(userId),
            cancellationToken);
        return Ok(result.Where(membership => membership.BranchId == _currentBranch.BranchId));
    }

    [HttpPatch("{id:guid}/activate")]
    [HasPermission("UserBranches", PermissionAction.Update)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new ActivateUserBranchCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/remove")]
    [HasPermission("UserBranches", PermissionAction.Delete)]
    public async Task<IActionResult> RemoveUserFromBranch(Guid id, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new RemoveUserFromBranchCommand(id), cancellationToken);
        return Ok(result);
    }
}

public sealed record AssignUserToBranchRequest(Guid UserId, bool IsDefault = false);