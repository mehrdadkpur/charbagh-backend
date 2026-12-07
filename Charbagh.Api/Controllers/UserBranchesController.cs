using Charbagh.Api.Authorization;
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

    public UserBranchesController(ISender sender)
    {
        _sender = sender;
    }

    [HttpPost("branch/{branchId:guid}")]
    [HasPermission("UserBranches", PermissionAction.Create)]
    public async Task<IActionResult> Assign(
        Guid branchId,
        [FromBody] AssignUserToBranchRequest request,
        CancellationToken cancellationToken)
    {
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
        var result = await _sender.Send(
            new GetUserBranchesByBranchIdQuery(branchId),
            cancellationToken);
        return Ok(result);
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
        var result = await _sender.Send(
            new GetUserBranchesByUserIdQuery(userId),
            cancellationToken);
        return Ok(result);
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