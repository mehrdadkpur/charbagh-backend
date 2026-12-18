using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Domain.Entities.People;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class EnrollmentRequestsController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IStudentCodeGenerator _studentCodeGenerator;
    private readonly ICurrentBranch _currentBranch;

    public EnrollmentRequestsController(
        CharbaghDbContext context,
        ICurrentUser currentUser,
        IStudentCodeGenerator studentCodeGenerator,
        ICurrentBranch currentBranch)
    {
        _context = context;
        _currentUser = currentUser;
        _studentCodeGenerator = studentCodeGenerator;
        _currentBranch = currentBranch;
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateEnrollmentRequestBody body,
        CancellationToken cancellationToken)
    {
        if (body.InstrumentId == Guid.Empty)
            return BadRequest(new { message = "ساز انتخاب‌شده معتبر نیست." });

        var instrumentExists = await _context.Instruments
            .AnyAsync(x => x.Id == body.InstrumentId && x.IsActive, cancellationToken);
        if (!instrumentExists)
            return NotFound(new { message = "ساز موردنظر پیدا نشد." });

        var applicant = await _context.Users
            .FirstOrDefaultAsync(x => x.Id == _currentUser.UserId && x.Status == UserStatus.Active && x.MobileConfirmed, cancellationToken);
        if (applicant is null)
            return Unauthorized();
        if (!applicant.BirthDate.HasValue)
            return Conflict(new { message = "ابتدا تاریخ تولد و اطلاعات پایه پروفایل خود را تکمیل کنید." });

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var age = today.Year - applicant.BirthDate.Value.Year;
        if (applicant.BirthDate.Value > today.AddYears(-age)) age--;
        if (age < 18 && (!applicant.GuardianMobileVerifiedAt.HasValue ||
            string.IsNullOrWhiteSpace(applicant.GuardianMobile)))
            return Conflict(new { message = "برای ثبت درخواست، تأیید پیامکی والد یا سرپرست قانونی الزامی است." });

        var student = await _context.Students
            .FirstOrDefaultAsync(x => x.UserId == _currentUser.UserId, cancellationToken);

        if (student is null)
        {
            var studentCode = await _studentCodeGenerator.GenerateAsync(cancellationToken);
            student = Student.Create(
                _currentUser.UserId,
                studentCode,
                today);
            await _context.Students.AddAsync(student, cancellationToken);
        }

        if (student.Status is StudentStatus.Blocked or StudentStatus.Suspended)
            return Forbid();

        if (!_currentBranch.HasBranch ||
            !await _context.UserBranches.AnyAsync(x =>
                x.UserId == _currentUser.UserId &&
                x.BranchId == _currentBranch.BranchId &&
                x.IsActive && x.Branch.IsActive, cancellationToken))
            return Forbid();

        var hasOpenRequest = await _context.EnrollmentRequests.AnyAsync(x =>
            x.StudentId == student.Id &&
            x.InstrumentId == body.InstrumentId &&
            (x.Status == EnrollmentRequestStatus.Pending ||
             x.Status == EnrollmentRequestStatus.Reviewing ||
             x.Status == EnrollmentRequestStatus.Approved ||
             x.Status == EnrollmentRequestStatus.NeedsRevision),
            cancellationToken);

        if (hasOpenRequest)
            return Conflict(new { message = "برای این ساز قبلاً درخواست ثبت‌نام ارسال کرده‌اید و هنوز امکان ثبت درخواست جدید وجود ندارد." });

        var hasOngoingAssignment = await _context.LessonAssignments.AnyAsync(x =>
            x.StudentId == student.Id && x.InstrumentId == body.InstrumentId &&
            x.Status != LessonAssignmentStatus.Completed && x.Status != LessonAssignmentStatus.Cancelled &&
            x.Status != LessonAssignmentStatus.Expired,
            cancellationToken);
        if (hasOngoingAssignment)
            return Conflict(new { message = "برای این ساز هنوز تخصیص آموزشی فعال یا معلق دارید؛ پس از پایان آن می‌توانید درخواست جدید ثبت کنید." });

        EnrollmentRequest request;
        try
        {
            request = EnrollmentRequest.Create(
                student.Id,
                body.InstrumentId,
                null,
                body.ExperienceLevel,
                body.PreferredSchedule,
                body.Notes);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }

        await _context.EnrollmentRequests.AddAsync(request, cancellationToken);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "برای این ساز درخواست فعالی ثبت شده است." });
        }

        return CreatedAtAction(
            nameof(GetMine),
            null,
            new
            {
                request.Id,
                request.StudentId,
                request.InstrumentId,
                request.TeacherId,
                request.Status,
                student.StudentCode,
                request.CreatedAt
            });
    }

    [HttpPatch("{id:guid}/revise")]
    public async Task<IActionResult> Revise(
        Guid id,
        [FromBody] ReviseEnrollmentRequestBody body,
        CancellationToken cancellationToken)
    {
        var request = await _context.EnrollmentRequests
            .Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (request is null)
            return NotFound();

        if (request.Student.UserId != _currentUser.UserId)
            return Forbid();

        try
        {
            request.ReviseApplicantDetails(body.ExperienceLevel, body.PreferredSchedule, body.Notes);
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { request.Id, request.Status, request.CreatedAt });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        var requests = await _context.EnrollmentRequests
            .AsNoTracking()
            .Where(x => x.Student.UserId == _currentUser.UserId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                x.TeacherId,
                TeacherName = x.Teacher == null ? null : x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.ExperienceLevel,
                x.PreferredSchedule,
                x.Notes,
                x.Status,
                x.LessonAssignmentId,
                x.ReviewNotes,
                x.CreatedAt,
                x.ReviewedAt,
                StudentCode = x.Student.StudentCode
            })
            .ToListAsync(cancellationToken);

        return Ok(requests);
    }

    [HttpGet]
    [HasPermission("EnrollmentRequests", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch)
            return Forbid();

        var requests = await _context.EnrollmentRequests
            .AsNoTracking()
            .Where(x => x.Student.User.UserBranches.Any(branch =>
                branch.BranchId == _currentBranch.BranchId &&
                branch.IsActive && branch.Branch.IsActive))
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                StudentCode = x.Student.StudentCode,
                x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                x.TeacherId,
                TeacherName = x.Teacher == null ? null : x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.ExperienceLevel,
                x.PreferredSchedule,
                x.Notes,
                x.Status,
                x.LessonAssignmentId,
                x.ReviewNotes,
                x.CreatedAt,
                x.ReviewedAt
            })
            .ToListAsync(cancellationToken);

        return Ok(requests);
    }

    [HttpPatch("{id:guid}/review")]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> Review(
        Guid id,
        [FromBody] ReviewEnrollmentRequestBody body,
        CancellationToken cancellationToken)
    {
        var request = await _context.EnrollmentRequests
            .Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (request is null)
            return NotFound();

        if (!_currentBranch.HasBranch ||
            !await _context.UserBranches.AnyAsync(x =>
                x.UserId == request.Student.UserId &&
                x.BranchId == _currentBranch.BranchId &&
                x.IsActive && x.Branch.IsActive, cancellationToken))
            return Forbid();

        if (!Enum.IsDefined(typeof(EnrollmentRequestStatus), body.Status))
            return BadRequest(new { message = "وضعیت انتخاب‌شده معتبر نیست." });

        try
        {
            var newStatus = (EnrollmentRequestStatus)body.Status;
            request.Review(newStatus, body.ReviewNotes, _currentUser.UserId);
            if (newStatus == EnrollmentRequestStatus.Approved && request.Student.Status == StudentStatus.Pending)
                request.Student.Activate();
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = "برای این ساز درخواست فعال دیگری ثبت شده است؛ درخواست جدیدتر را بررسی کنید." });
        }

        return Ok(new { request.Id, request.Status, request.ReviewNotes, request.ReviewedAt });
    }
}

public sealed record CreateEnrollmentRequestBody(
    Guid InstrumentId,
    Guid? TeacherId,
    string? ExperienceLevel,
    string? PreferredSchedule,
    string? Notes);

public sealed record ReviewEnrollmentRequestBody(int Status, string? ReviewNotes);
public sealed record ReviseEnrollmentRequestBody(string? ExperienceLevel, string? PreferredSchedule, string? Notes);
