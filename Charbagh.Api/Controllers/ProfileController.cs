using Charbagh.Application.Profile.ChangeMyPassword;
using Charbagh.Application.Profile.GetMyProfile;
using Charbagh.Application.Profile.UpdateMyProfile;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.LessonAssignments.GetAll;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class ProfileController : ControllerBase
{
    private readonly ISender _sender;
    private readonly IUserRepository _users;
    private readonly ICurrentUser _currentUser;

    public ProfileController(
        ISender sender,
        IUserRepository users,
        ICurrentUser currentUser)
    {
        _sender = sender;
        _users = users;
        _currentUser = currentUser;
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await _sender.Send(new GetMyProfileQuery(), cancellationToken);
        return Ok(result);
    }

    [HttpGet("learning")]
    public async Task<IActionResult> GetMyLearning(CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        var user = await _users.GetDetailsByIdAsync(_currentUser.UserId, cancellationToken);
        if (user is null)
            return NotFound();

        var assignments = await _sender.Send(
            new GetAllLessonAssignmentsQuery(),
            cancellationToken);

        var studentId = user.Student?.Id;
        var teacherId = user.Teacher?.Id;

        var result = assignments
            .Where(assignment =>
                (studentId.HasValue && assignment.StudentId == studentId.Value) ||
                (teacherId.HasValue && assignment.TeacherId == teacherId.Value))
            .ToList();

        return Ok(result);
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangeMyPassword(
        [FromBody] ChangeMyPasswordCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            await _sender.Send(command, cancellationToken);
            return NoContent();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("me")]
    public async Task<IActionResult> UpdateMe(
        [FromBody] UpdateMyProfileCommand command,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _sender.Send(command, cancellationToken);
            return Ok(result);
        }
        catch (ArgumentException exception)
        {
            ModelState.AddModelError("profile", exception.Message);
            return ValidationProblem(ModelState);
        }
    }
}
