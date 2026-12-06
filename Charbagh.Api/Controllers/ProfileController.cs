using Charbagh.Application.Profile.ChangeMyPassword;
using Charbagh.Application.Profile.GetMyProfile;
using Charbagh.Application.Profile.UpdateMyProfile;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.LessonAssignments.Common;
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
    private readonly ILessonAssignmentRepository _lessonAssignments;
    private readonly ICurrentUser _currentUser;

    public ProfileController(
        ISender sender,
        IUserRepository users,
        ILessonAssignmentRepository lessonAssignments,
        ICurrentUser currentUser)
    {
        _sender = sender;
        _users = users;
        _lessonAssignments = lessonAssignments;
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

        var result = new List<LessonAssignmentDto>();
        var studentId = user.Student?.Id;
        var teacherId = user.Teacher?.Id;

        if (studentId.HasValue)
        {
            var studentAssignments = await _lessonAssignments.GetAllByStudentIdAsync(
                studentId.Value,
                cancellationToken);
            result.AddRange(studentAssignments.Select(assignment => assignment.ToDto()));
        }

        if (teacherId.HasValue)
        {
            var teacherAssignments = await _lessonAssignments.GetByTeacherIdAsync(
                teacherId.Value,
                cancellationToken);
            result.AddRange(teacherAssignments.Select(assignment => assignment.ToDto()));
        }

        return Ok(result
            .DistinctBy(assignment => assignment.Id)
            .OrderByDescending(assignment => assignment.StartDate));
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
