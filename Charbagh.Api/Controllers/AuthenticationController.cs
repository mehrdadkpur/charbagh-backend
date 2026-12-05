using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Authentication.CreateUser;
using Charbagh.Application.Authentication.Login;
using Charbagh.Application.Authentication.Logout;
using Charbagh.Application.Authentication.RefreshToken;
using Charbagh.Application.Users.Create;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers.Identity;

[ApiController]
[Route("api/auth")]
public sealed class AuthenticationController : ControllerBase
{
    private readonly ISender _sender;
    private readonly ICurrentUser _currentUser;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IUserRepository _userRepository;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

    public AuthenticationController(ISender sender, ICurrentUser currentUser,
        IUserBranchRepository userBranchRepository, IUserRepository userRepository,
        IJwtTokenGenerator jwtTokenGenerator)
    {
        _sender = sender;
        _currentUser = currentUser;
        _userBranchRepository = userBranchRepository;
        _userRepository = userRepository;
        _jwtTokenGenerator = jwtTokenGenerator;
    }

    [HttpPost("register")]
    public async Task<ActionResult<CreateUserResponse>> Register( [FromBody] CreateUserCommand command, CancellationToken cancellationToken)
    {
        var result = await _sender.Send(command, cancellationToken);

        return Ok(result);
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login( [FromBody] LoginCommand command, CancellationToken cancellationToken)
    {
        var ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = Request.Headers["User-Agent"].ToString();
        if (userAgent.Length > 500)
            userAgent = userAgent[..500];

        var result = await _sender.Send(
            command with { IpAddress = ipAddress, UserAgent = userAgent },
            cancellationToken);

        return Ok(result);
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me()
    {
        return Ok(new
        {
            UserId = _currentUser.UserId,
            Mobile = _currentUser.Mobile,
            FullName = _currentUser.FullName,
            IsAuthenticated = _currentUser.IsAuthenticated
        });
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh(
    [FromBody] RefreshTokenCommand command,
    CancellationToken cancellationToken)
    {
        var response = await _sender.Send(
            command,
            cancellationToken);

        return Ok(response);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(
    [FromBody] LogoutCommand command,
    CancellationToken cancellationToken)
    {
        await _sender.Send(
            command,
            cancellationToken);

        return NoContent();
    }

    [Authorize]
    [HttpGet("contexts")]
    public async Task<IActionResult> GetAvailableContexts(CancellationToken cancellationToken)
    {
        var branches = await _userBranchRepository.GetActiveWithRolesByUserIdAsync(
            _currentUser.UserId, cancellationToken);

        var contexts = branches
            .SelectMany(branch => branch.UserBranchRoles
                .Where(assignment => assignment.IsActive && assignment.Role.IsActive)
                .Select(assignment => new
                {
                    BranchId = branch.BranchId,
                    BranchName = branch.Branch.Name,
                    UserBranchRoleId = assignment.Id,
                    RoleId = assignment.RoleId,
                    RoleName = assignment.Role.DisplayName,
                    IsDefaultBranch = branch.IsDefault
                }))
            .OrderBy(context => context.BranchName)
            .ThenBy(context => context.RoleName)
            .ToList();

        return Ok(contexts);
    }

    [Authorize]
    [HttpPost("active-context")]
    public async Task<IActionResult> SwitchActiveContext(
        [FromBody] SwitchActiveContextRequest request,
        CancellationToken cancellationToken)
    {
        if (request.BranchId == Guid.Empty || request.UserBranchRoleId == Guid.Empty)
            return BadRequest(new { message = "A valid branch and role selection is required." });

        var branches = await _userBranchRepository.GetActiveWithRolesByUserIdAsync(
            _currentUser.UserId, cancellationToken);

        var selectedBranch = branches.FirstOrDefault(branch =>
            branch.BranchId == request.BranchId);

        var selectedAssignment = selectedBranch?.UserBranchRoles.FirstOrDefault(assignment =>
            assignment.Id == request.UserBranchRoleId &&
            assignment.IsActive &&
            assignment.Role.IsActive);

        if (selectedBranch is null || selectedAssignment is null)
            return Forbid();

        var user = await _userRepository.GetByIdAsync(_currentUser.UserId, cancellationToken);
        if (user is null || user.Status != Charbagh.Domain.Enums.UserStatus.Active)
            return Unauthorized();

        var accessToken = _jwtTokenGenerator.GenerateToken(
            user.Id, selectedBranch.BranchId, selectedAssignment.Id,
            user.Mobile, user.FullName, user.SecurityStamp);

        return Ok(new
        {
            AccessToken = accessToken,
            BranchId = selectedBranch.BranchId,
            ActiveRoleId = selectedAssignment.Id
        });
    }

    [HttpGet("current-branch")]
    public IActionResult GetCurrentBranch(
    [FromServices] ICurrentBranch currentBranch)
    {
        return Ok(new
        {
            currentBranch.BranchId,
            currentBranch.HasBranch
        });
    }
}
public sealed record SwitchActiveContextRequest(Guid BranchId, Guid UserBranchRoleId);
