using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Entities.Branches;
using Charbagh.Domain.Entities.Identity;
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
        if (!await IsCurrentStudentRoleAsync(cancellationToken)) return Forbid();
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

        var today = GetTehranDate();
        var age = today.Year - applicant.BirthDate.Value.Year;
        if (applicant.BirthDate.Value > today.AddYears(-age)) age--;
        if (age < 18 && (!applicant.GuardianMobileVerifiedAt.HasValue ||
            string.IsNullOrWhiteSpace(applicant.GuardianMobile)))
            return Conflict(new { message = "برای ثبت درخواست، تأیید پیامکی والد یا سرپرست قانونی الزامی است." });

        if (body.TeacherId.HasValue)
        {
            var preferredTeacher = await _context.Teachers
                .Include(x => x.TeacherInstruments)
                .FirstOrDefaultAsync(x => x.Id == body.TeacherId.Value && x.Status == TeacherStatus.Active, cancellationToken);
            if (preferredTeacher is null ||
                !preferredTeacher.TeacherInstruments.Any(x => x.InstrumentId == body.InstrumentId && x.IsActive))
                return BadRequest(new { message = "مدرس پیشنهادی فعال نیست یا ساز انتخابی را تدریس نمی‌کند." });
        }

        var student = await _context.Students
            .FirstOrDefaultAsync(x => x.UserId == _currentUser.UserId, cancellationToken);

        if (student is null)
        {
            student = Student.CreatePending(
                _currentUser.UserId,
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
                body.TeacherId,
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
        if (!await IsCurrentStudentRoleAsync(cancellationToken)) return Forbid();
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
        if (!await IsCurrentStudentRoleAsync(cancellationToken)) return Forbid();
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
                x.VisitStartAtUtc,
                x.VisitEndAtUtc,
                VisitClassroomName = x.VisitClassroom == null ? null : x.VisitClassroom.Name,
                x.IntakeCompletedAt,
                PlacementSession = _context.PlacementSessions
                    .Where(session => session.EnrollmentRequestId == x.Id)
                    .OrderByDescending(session => session.CreatedAt)
                    .Select(session => new
                    {
                        session.Id,
                        session.StartAtUtc,
                        session.EndAtUtc,
                        session.Status,
                        session.AssessedLevel,
                        session.AssessmentNotes,
                        session.ReviewNotes,
                        ClassroomName = session.Classroom.Name,
                        TeacherName = session.Teacher.User.FirstName + " " + session.Teacher.User.LastName
                    })
                    .FirstOrDefault(),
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
                x.ReviewedAt,
                x.VisitStartAtUtc,
                x.VisitEndAtUtc,
                VisitClassroomName = x.VisitClassroom == null ? null : x.VisitClassroom.Name,
                x.IntakeCompletedAt,
                PlacementSession = _context.PlacementSessions
                    .Where(session => session.EnrollmentRequestId == x.Id)
                    .OrderByDescending(session => session.CreatedAt)
                    .Select(session => new
                    {
                        session.Id,
                        session.StartAtUtc,
                        session.EndAtUtc,
                        session.Status,
                        session.AssessedLevel,
                        session.AssessmentNotes,
                        session.ReviewNotes,
                        ClassroomName = session.Classroom.Name,
                        TeacherName = session.Teacher.User.FirstName + " " + session.Teacher.User.LastName
                    })
                    .FirstOrDefault(),
                GuardianFirstName = x.Student.User.GuardianFirstName,
                GuardianLastName = x.Student.User.GuardianLastName,
                GuardianMobile = x.Student.User.GuardianMobile,
                GuardianGender = x.Student.User.GuardianGender,
                GuardianRelationship = x.Student.User.GuardianRelationship,
                GuardianMobileVerifiedAt = x.Student.User.GuardianMobileVerifiedAt,
                StudentBirthDate = x.Student.User.BirthDate,
                StudentNationalIdentificationNumber = x.Student.User.NationalIdentificationNumber
            })
            .ToListAsync(cancellationToken);

        return Ok(requests);
    }

    [HttpPost("{id:guid}/schedule-visit")]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> ScheduleVisit(Guid id, [FromBody] ScheduleEnrollmentVisitRequest body, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (!_currentBranch.HasBranch || body.ClassroomId == Guid.Empty || body.StartAtUtc.Offset != TimeSpan.Zero)
            return BadRequest(new { message = "شعبه، اتاق و زمان مراجعه معتبر نیست." });
        var start = body.StartAtUtc.UtcDateTime;
        var end = start.AddMinutes(body.DurationMinutes);
        if (start <= DateTime.UtcNow || body.DurationMinutes is < 15 or > 90)
            return BadRequest(new { message = "زمان مراجعه باید در آینده و مدت آن بین ۱۵ تا ۹۰ دقیقه باشد." });

        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var request = await _context.EnrollmentRequests.Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (request is null) return NotFound();
        if (!await _context.UserBranches.AnyAsync(x => x.UserId == request.Student.UserId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();
        var classroom = await _context.Classrooms.FirstOrDefaultAsync(x => x.Id == body.ClassroomId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Capacity >= 1, cancellationToken);
        if (classroom is null) return BadRequest(new { message = "اتاق انتخاب‌شده فعال یا متعلق به شعبه جاری نیست." });

        var visitConflict = await _context.EnrollmentRequests.AnyAsync(x => x.Id != id &&
            (x.VisitClassroomId == classroom.Id || x.StudentId == request.StudentId) && x.VisitStartAtUtc < end && x.VisitEndAtUtc > start &&
            x.Status == EnrollmentRequestStatus.Approved && !x.IntakeCompletedAt.HasValue, cancellationToken);
        var availabilityConflict = await _context.TeacherAvailabilitySlots.AnyAsync(x => x.ClassroomId == classroom.Id &&
            x.IsActive && x.StartAtUtc < end && x.EndAtUtc > start, cancellationToken);
        var localStart = ToTehranLocal(start);
        var localEnd = ToTehranLocal(end);
        var sessionConflict = await _context.LessonSessions.AnyAsync(x => (x.ClassroomId == classroom.Id || x.LessonAssignment.StudentId == request.StudentId) &&
            x.Status == LessonSessionStatus.Scheduled && x.SessionDate >= localStart.Date &&
            x.SessionDate < localStart.Date.AddDays(1) && x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localEnd.TimeOfDay && x.EndTime.Value > localStart.TimeOfDay, cancellationToken);
        if (visitConflict || availabilityConflict || sessionConflict)
            return Conflict(new { message = "این اتاق در زمان انتخاب‌شده ظرفیت آزاد ندارد." });

        try
        {
            request.ScheduleInPersonVisit(start, end, classroom.Id, _currentUser.UserId);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { request.Id, request.Status, request.VisitStartAtUtc, request.VisitEndAtUtc, request.VisitClassroomId });
        }
        catch (InvalidOperationException exception) { await transaction.RollbackAsync(cancellationToken); return Conflict(new { message = exception.Message }); }
        catch (ArgumentException exception) { await transaction.RollbackAsync(cancellationToken); return BadRequest(new { message = exception.Message }); }
    }

    [HttpPost("{id:guid}/complete-intake")]
    [HasPermission("EnrollmentRequests", PermissionAction.Approve)]
    public async Task<IActionResult> CompleteIntake(Guid id, [FromBody] CompleteEnrollmentIntakeRequest body, CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (!_currentBranch.HasBranch || string.IsNullOrWhiteSpace(body.StudentNationalIdentificationNumber) ||
            body.StudentNationalIdentificationNumber.Trim().Length > 30 || string.IsNullOrWhiteSpace(body.StudentAddress) ||
            body.StudentAddress.Trim().Length > 500)
            return BadRequest(new { message = "کد شناسایی و نشانی هنرجو را به‌درستی تکمیل کنید." });

        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var request = await _context.EnrollmentRequests.Include(x => x.Student).ThenInclude(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (request is null) return NotFound();
        if (request.Status != EnrollmentRequestStatus.Approved)
            return Conflict(new { message = "ابتدا باید نتیجه جلسه تعیین سطح توسط مسئول آموزش تأیید شود." });
        var hasApprovedPlacement = await _context.PlacementSessions.AnyAsync(x =>
            x.EnrollmentRequestId == request.Id && x.Status == PlacementSessionStatus.Approved, cancellationToken);
        if (!hasApprovedPlacement)
            return Conflict(new { message = "تکمیل پرونده پس از تأیید نتیجه جلسه تعیین سطح امکان‌پذیر است." });
        if (!await _context.UserBranches.AnyAsync(x => x.UserId == request.Student.UserId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();

        var studentUser = request.Student.User;
        var studentNationalityId = body.StudentNationalityId ?? studentUser.NationalityId;
        if (!await _context.Nationalities.AnyAsync(x => x.Id == studentNationalityId && x.Status == NationalityStatus.Active, cancellationToken))
            return BadRequest(new { message = "ملیت هنرجو معتبر نیست." });
        var studentNationalId = body.StudentNationalIdentificationNumber.Trim();
        if (await _context.Users.AnyAsync(x => x.Id != studentUser.Id && x.NationalIdentificationNumber == studentNationalId, cancellationToken))
            return Conflict(new { message = "کد شناسایی هنرجو قبلاً ثبت شده است." });

        var today = GetTehranDate();
        var age = today.Year - studentUser.BirthDate!.Value.Year;
        if (studentUser.BirthDate.Value > today.AddYears(-age)) age--;
        var isMinor = age < 18;
        if (isMinor && (!studentUser.GuardianMobileVerifiedAt.HasValue ||
            string.IsNullOrWhiteSpace(studentUser.GuardianMobile) ||
            string.IsNullOrWhiteSpace(body.GuardianNationalIdentificationNumber) ||
            body.GuardianNationalIdentificationNumber.Trim().Length > 30))
            return Conflict(new { message = "برای تکمیل پرونده هنرجوی زیر ۱۸ سال، کد شناسایی والد تأییدشده نیز الزامی است." });

        try
        {
            studentUser.Update(studentUser.FirstName, studentUser.LastName, studentUser.Mobile, studentUser.Email,
                studentNationalityId, studentNationalId, studentUser.Gender, body.StudentAddress.Trim(),
                studentUser.BirthDate, studentUser.Bio, studentUser.ProfileImageUrl);

            if (isMinor)
                await EnsureVerifiedParentRelationshipAsync(request.Student, studentUser, body, cancellationToken);

            request.CompleteInPersonIntake();
            if (string.IsNullOrWhiteSpace(request.Student.StudentCode))
                request.Student.AssignStudentCode(await _studentCodeGenerator.GenerateAsync(cancellationToken));
            request.Student.Activate();
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { request.Id, request.IntakeCompletedAt, StudentId = request.StudentId });
        }
        catch (InvalidOperationException exception) { await transaction.RollbackAsync(cancellationToken); return Conflict(new { message = exception.Message }); }
        catch (ArgumentException exception) { await transaction.RollbackAsync(cancellationToken); return BadRequest(new { message = exception.Message }); }
        catch (DbUpdateException) { await transaction.RollbackAsync(cancellationToken); return Conflict(new { message = "اطلاعات هویتی یا ارتباط والد قبلاً ثبت شده است." }); }
    }

    private async Task EnsureVerifiedParentRelationshipAsync(Student student, User studentUser, CompleteEnrollmentIntakeRequest body, CancellationToken cancellationToken)
    {
        var guardianMobile = studentUser.GuardianMobile!;
        var guardianNationalId = body.GuardianNationalIdentificationNumber!.Trim();
        var parentUser = await _context.Users.FirstOrDefaultAsync(x => x.Mobile == guardianMobile, cancellationToken);
        Parent parentProfile;
        if (await _context.Users.AnyAsync(x => x.NationalIdentificationNumber == guardianNationalId &&
            (parentUser == null || x.Id != parentUser.Id), cancellationToken))
            throw new InvalidOperationException("کد شناسایی والد قبلاً برای حساب دیگری ثبت شده است.");

        if (parentUser is null)
        {
            var parentNationalityId = body.GuardianNationalityId ?? studentUser.NationalityId;
            if (!await _context.Nationalities.AnyAsync(x => x.Id == parentNationalityId && x.Status == NationalityStatus.Active, cancellationToken))
                throw new ArgumentException("ملیت والد معتبر نیست.");
            parentUser = Charbagh.Domain.Entities.Identity.User.Create(studentUser.GuardianFirstName!, studentUser.GuardianLastName!, guardianMobile,
                null, parentNationalityId, guardianNationalId, studentUser.GuardianGender!.Value,
                body.GuardianAddress?.Trim() ?? body.StudentAddress.Trim(), null, null, null);
            parentUser.ConfirmMobile();
            parentUser.Activate();
            _context.Users.Add(parentUser);
            parentProfile = Parent.Create(parentUser.Id);
            parentProfile.Activate();
            _context.Parents.Add(parentProfile);
            var parentBranch = UserBranch.Create(parentUser.Id, _currentBranch.BranchId, _currentUser.UserId);
            parentBranch.SetAsDefault();
            _context.UserBranches.Add(parentBranch);
            var parentRole = await _context.Roles.FirstOrDefaultAsync(x => x.Name == "Parent" && x.IsActive, cancellationToken)
                ?? throw new InvalidOperationException("نقش والد در سامانه تعریف نشده است.");
            _context.UserBranchRoles.Add(UserBranchRole.Create(parentBranch.Id, parentRole.Id, _currentUser.UserId));
        }
        else
        {
            if (parentUser.Status is UserStatus.Blocked or UserStatus.Suspended)
                throw new InvalidOperationException("حساب والد غیرفعال است و امکان اتصال آن به پرونده هنرجو وجود ندارد.");
            if (!parentUser.NationalIdentificationNumber.StartsWith("PENDING-", StringComparison.Ordinal) &&
                parentUser.NationalIdentificationNumber != guardianNationalId)
                throw new InvalidOperationException("کد شناسایی واردشده با حساب موجود والد مطابقت ندارد.");
            var parentNationalityId = body.GuardianNationalityId ?? parentUser.NationalityId;
            if (!await _context.Nationalities.AnyAsync(x => x.Id == parentNationalityId && x.Status == NationalityStatus.Active, cancellationToken))
                throw new ArgumentException("ملیت والد معتبر نیست.");
            parentUser.Update(parentUser.FirstName, parentUser.LastName, parentUser.Mobile, parentUser.Email,
                parentNationalityId, guardianNationalId, studentUser.GuardianGender!.Value,
                body.GuardianAddress?.Trim() ?? body.StudentAddress.Trim(), parentUser.BirthDate, parentUser.Bio, parentUser.ProfileImageUrl);
            parentUser.ConfirmMobile();
            parentUser.Activate();

            var existingParentProfile = await _context.Parents.FirstOrDefaultAsync(x => x.UserId == parentUser.Id, cancellationToken);
            if (existingParentProfile is null)
            {
                parentProfile = Parent.Create(parentUser.Id);
                parentProfile.Activate();
                _context.Parents.Add(parentProfile);
            }
            else
            {
                parentProfile = existingParentProfile;
                if (parentProfile.Status is ParentStatus.Blocked or ParentStatus.Suspended)
                    throw new InvalidOperationException("پرونده والد مسدود یا معلق است.");
                if (parentProfile.Status == ParentStatus.Pending) parentProfile.Activate();
            }

            var parentBranch = await _context.UserBranches.FirstOrDefaultAsync(x => x.UserId == parentUser.Id && x.BranchId == _currentBranch.BranchId, cancellationToken);
            if (parentBranch is null)
            {
                parentBranch = UserBranch.Create(parentUser.Id, _currentBranch.BranchId, _currentUser.UserId);
                if (!await _context.UserBranches.AnyAsync(x => x.UserId == parentUser.Id && x.IsActive && x.IsDefault, cancellationToken)) parentBranch.SetAsDefault();
                _context.UserBranches.Add(parentBranch);
            }
            else if (!parentBranch.IsActive) parentBranch.Activate();

            if (!parentBranch.IsDefault && !await _context.UserBranches.AnyAsync(x => x.UserId == parentUser.Id && x.IsActive && x.IsDefault, cancellationToken))
                parentBranch.SetAsDefault();

            var parentRole = await _context.Roles.FirstOrDefaultAsync(x => x.Name == "Parent" && x.IsActive, cancellationToken)
                ?? throw new InvalidOperationException("نقش والد در سامانه تعریف نشده است.");
            var parentBranchRole = await _context.UserBranchRoles.FirstOrDefaultAsync(x =>
                x.UserBranchId == parentBranch.Id && x.RoleId == parentRole.Id, cancellationToken);
            if (parentBranchRole is null)
                _context.UserBranchRoles.Add(UserBranchRole.Create(parentBranch.Id, parentRole.Id, _currentUser.UserId));
            else if (!parentBranchRole.IsActive)
                parentBranchRole.Activate();
        }

        var relation = await _context.StudentParents.FirstOrDefaultAsync(x => x.StudentId == student.Id && x.ParentId == parentProfile.Id, cancellationToken);
        if (relation is null)
            _context.StudentParents.Add(StudentParent.Create(student.Id, parentProfile.Id, studentUser.GuardianRelationship!.Value));
        else
            relation.UpdateRelationship(studentUser.GuardianRelationship!.Value);
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        try { return TimeZoneInfo.ConvertTimeFromUtc(normalized, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
    }

    private async Task<bool> IsCurrentStudentRoleAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId)) return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId && x.UserBranch.IsActive && x.UserBranch.Branch.IsActive &&
            x.IsActive && x.Role.IsActive && x.Role.Name == "Student", cancellationToken);
    }

    private async Task<bool> IsEducationManagerAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var roleId)) return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId && x.UserBranch.IsActive && x.UserBranch.Branch.IsActive &&
            x.IsActive && x.Role.IsActive && x.Role.Name == "EducationManager", cancellationToken);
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

        var newStatus = (EnrollmentRequestStatus)body.Status;
        if (newStatus == EnrollmentRequestStatus.Approved)
            return Conflict(new { message = "تأیید درخواست باید همراه با تعیین وقت مراجعه حضوری از مسیر زمان‌بندی مراجعه انجام شود." });

        try
        {
            request.Review(newStatus, body.ReviewNotes, _currentUser.UserId);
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
    private static DateOnly GetTehranDate()
    {
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone));
        }
        catch (TimeZoneNotFoundException) { return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3.5)); }
        catch (InvalidTimeZoneException) { return DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3.5)); }
    }


}

public sealed record CreateEnrollmentRequestBody(
    Guid InstrumentId,
    Guid? TeacherId,
    string? ExperienceLevel,
    string? PreferredSchedule,
    string? Notes);

public sealed record ReviewEnrollmentRequestBody(int Status, string? ReviewNotes);
public sealed record ScheduleEnrollmentVisitRequest(DateTimeOffset StartAtUtc, int DurationMinutes, Guid ClassroomId);
public sealed record CompleteEnrollmentIntakeRequest(string StudentNationalIdentificationNumber, Guid? StudentNationalityId, string StudentAddress, string? GuardianNationalIdentificationNumber, Guid? GuardianNationalityId, string? GuardianAddress);
public sealed record ReviseEnrollmentRequestBody(string? ExperienceLevel, string? PreferredSchedule, string? Notes);
