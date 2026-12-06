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
    private readonly ITeachingPlanRepository _teachingPlans;
    private readonly ILessonSessionRepository _lessonSessions;
    private readonly ICurrentUser _currentUser;

    public ProfileController(
        ISender sender,
        IUserRepository users,
        ILessonAssignmentRepository lessonAssignments,
        ITeachingPlanRepository teachingPlans,
        ILessonSessionRepository lessonSessions,
        ICurrentUser currentUser)
    {
        _sender = sender;
        _users = users;
        _lessonAssignments = lessonAssignments;
        _teachingPlans = teachingPlans;
        _lessonSessions = lessonSessions;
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

    [HttpGet("learning/{assignmentId:guid}")]
    public async Task<IActionResult> GetMyLearningDetails(
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        var user = await _users.GetDetailsByIdAsync(_currentUser.UserId, cancellationToken);
        if (user is null)
            return NotFound();

        var assignment = await _lessonAssignments.GetByIdAsync(assignmentId, cancellationToken);
        if (assignment is null)
            return NotFound();

        var isOwnAssignment =
            (user.Student is not null && assignment.StudentId == user.Student.Id) ||
            (user.Teacher is not null && assignment.TeacherId == user.Teacher.Id);

        if (!isOwnAssignment)
            return NotFound();

        var plans = await _teachingPlans.GetByLessonAssignmentIdAsync(assignmentId, cancellationToken);
        var sessions = await _lessonSessions.GetByLessonAssignmentIdAsync(assignmentId, cancellationToken);

        return Ok(new
        {
            assignment = assignment.ToDto(),
            plans = plans.Select(plan => new
            {
                plan.Id,
                plan.LessonAssignmentId,
                plan.BookId,
                plan.StartBookItemId,
                plan.TargetBookItemId,
                plan.StartDate,
                plan.EndDate,
                plan.Status,
                plan.DisplayOrder,
                plan.Objective,
                plan.Notes
            }),
            sessions = sessions.Select(session => new
            {
                session.Id,
                session.LessonAssignmentId,
                session.SessionDate,
                session.StartTime,
                session.EndTime,
                session.DurationMinutes,
                session.Status,
                session.TeacherNote
            })
        });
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
