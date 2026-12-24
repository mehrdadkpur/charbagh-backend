using MediatR;
using System.Data;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Application.LessonAssignments.Create;
using Charbagh.Application.LessonAssignments.GetAll;
using Charbagh.Application.LessonAssignments.GetById;
using Charbagh.Application.LessonAssignments.Complete;
using Charbagh.Application.LessonAssignments.Suspend;
using Charbagh.Application.LessonAssignments.Resume;
using Charbagh.Application.LessonAssignments.GetByStudentId;
using Charbagh.Application.LessonAssignments.Update;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class LessonAssignmentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    public LessonAssignmentsController(IMediator mediator, CharbaghDbContext context, ICurrentUser currentUser, ICurrentBranch currentBranch, TeacherOwnershipGuard ownershipGuard)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _ownershipGuard = ownershipGuard;
    }

    [Authorize]
    [HasPermission("LessonAssignments", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create(CreateLessonAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (!command.EnrollmentRequestId.HasValue)
            return BadRequest(new { message = "ایجاد تخصیص فقط از روی یک درخواست ثبت‌نام تأییدشده امکان‌پذیر است." });

        if (!await IsEducationManagerAsync(cancellationToken))
            return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var enrollmentRequest = await _context.EnrollmentRequests
            .Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == command.EnrollmentRequestId.Value, cancellationToken);

        if (enrollmentRequest is null)
            return NotFound(new { message = "درخواست ثبت‌نام مرتبط پیدا نشد." });

        if (enrollmentRequest.Status != Charbagh.Domain.Enums.EnrollmentRequestStatus.Approved)
            return Conflict(new { message = "فقط درخواست‌های تأییدشده قابل تبدیل به تخصیص آموزشی هستند." });
        if (!enrollmentRequest.IntakeCompletedAt.HasValue)
            return Conflict(new { message = "ابتدا باید پرونده هویتی و مراجعه حضوری هنرجو تکمیل شود." });

        if (enrollmentRequest.LessonAssignmentId.HasValue)
            return Conflict(new { message = "برای این درخواست قبلاً تخصیص آموزشی ایجاد شده است." });

        if (enrollmentRequest.StudentId != command.StudentId || enrollmentRequest.InstrumentId != command.InstrumentId)
            return BadRequest(new { message = "هنرجو یا ساز تخصیص با درخواست ثبت‌نام مطابقت ندارد." });

        if (!_currentBranch.HasBranch ||
            !await _context.UserBranches.AnyAsync(x =>
                x.UserId == enrollmentRequest.Student.UserId &&
                x.BranchId == _currentBranch.BranchId &&
                x.IsActive && x.Branch.IsActive, cancellationToken))
            return Forbid();

        if (command.TeacherId == Guid.Empty ||
            !await _context.Teachers.AnyAsync(x =>
                x.Id == command.TeacherId &&
                x.UserId != enrollmentRequest.Student.UserId &&
                x.Status == TeacherStatus.Active, cancellationToken))
            return BadRequest(new { message = "مدرس تخصیص باید فعال و متفاوت از هنرجو باشد." });

        var teacherTeachesInstrument = await _context.TeacherInstruments.AnyAsync(x =>
            x.TeacherId == command.TeacherId &&
            x.InstrumentId == enrollmentRequest.InstrumentId &&
            x.IsActive &&
            x.Teacher.User.UserBranches.Any(branch =>
                branch.BranchId == _currentBranch.BranchId &&
                branch.IsActive && branch.Branch.IsActive), cancellationToken);
        if (!teacherTeachesInstrument)
            return BadRequest(new { message = "مدرس انتخاب‌شده برای ساز این درخواست در شعبه فعال نیست." });

        var bookMatchesInstrument = await _context.Books.AnyAsync(x => x.Id == command.BookId &&
            x.InstrumentId == enrollmentRequest.InstrumentId && x.IsActive, cancellationToken);
        if (!bookMatchesInstrument)
            return BadRequest(new { message = "کتاب انتخاب‌شده فعال نیست یا به ساز این درخواست تعلق ندارد." });

        try
        {
            var stagedCommand = command with
            {
                StartDate = DateOnly.FromDateTime(ToTehranLocal(DateTime.UtcNow)),
                SessionFee = 0m,
                PaymentPlan = PaymentPlanType.PerSession,
                PackageSessionCount = null,
                Notes = null
            };
            var result = await _mediator.Send(stagedCommand, cancellationToken);
            enrollmentRequest.LinkLessonAssignment(result.Id);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
        }
        catch (InvalidOperationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpGet("{id:guid}/available-first-sessions")]
    public async Task<IActionResult> GetAvailableFirstSessions(Guid id, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !(await _ownershipGuard.IsStudentContextAsync(User, cancellationToken) || await _ownershipGuard.IsParentContextAsync(User, cancellationToken))) return Forbid();
        var assignment = await _context.LessonAssignments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && (x.Student.UserId == _currentUser.UserId || x.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active)) &&
                x.Status == LessonAssignmentStatus.AwaitingFirstSession &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
        if (assignment is null) return NotFound();
        var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
        var initialInvoicePaid = await _context.Invoices.AnyAsync(x => x.StudentId == assignment.StudentId &&
            x.Description != null && x.Description.Contains(marker) && x.Status == InvoiceStatus.Paid, cancellationToken);
        if (!initialInvoicePaid) return Conflict(new { message = "تا تأیید پرداخت فاکتور جلسه اول، امکان رزرو وجود ندارد." });

        var slots = await _context.TeacherAvailabilitySlots.AsNoTracking()
            .Where(x => x.TeacherId == assignment.TeacherId && x.BranchId == _currentBranch.BranchId &&
                x.IsActive && !x.IsBooked && x.StartAtUtc > DateTime.UtcNow &&
                x.Teacher.Status == TeacherStatus.Active && x.Classroom.IsActive && x.Classroom.BranchId == _currentBranch.BranchId)
            .OrderBy(x => x.StartAtUtc)
            .Select(x => new { x.Id, x.StartAtUtc, x.EndAtUtc, ClassroomName = x.Classroom.Name })
            .ToListAsync(cancellationToken);
        return Ok(slots);
    }

    [Authorize]
    [HttpPost("{id:guid}/book-first-session")]
    public async Task<IActionResult> BookFirstSession(Guid id, [FromBody] BookFirstLessonSessionRequest request, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || request.SlotId == Guid.Empty) return BadRequest();
        if (!(await _ownershipGuard.IsStudentContextAsync(User, cancellationToken) || await _ownershipGuard.IsParentContextAsync(User, cancellationToken))) return Forbid();
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var assignment = await _context.LessonAssignments
            .FirstOrDefaultAsync(x => x.Id == id && (x.Student.UserId == _currentUser.UserId || x.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active)) &&
                x.Status == LessonAssignmentStatus.AwaitingFirstSession &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
        if (assignment is null) return NotFound();
        var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
        var initialInvoicePaid = await _context.Invoices.AnyAsync(x => x.StudentId == assignment.StudentId &&
            x.Description != null && x.Description.Contains(marker) && x.Status == InvoiceStatus.Paid, cancellationToken);
        if (!initialInvoicePaid) return Conflict(new { message = "تا تأیید پرداخت فاکتور جلسه اول، امکان رزرو وجود ندارد." });
        if (await _context.LessonSessions.AnyAsync(x => x.LessonAssignmentId == assignment.Id && x.Status != LessonSessionStatus.Cancelled && x.Status != LessonSessionStatus.TeacherAbsent, cancellationToken))
            return Conflict(new { message = "برای این تخصیص قبلاً جلسه‌ای رزرو شده است." });

        var slot = await _context.TeacherAvailabilitySlots.AsNoTracking().FirstOrDefaultAsync(x =>
            x.Id == request.SlotId && x.TeacherId == assignment.TeacherId && x.BranchId == _currentBranch.BranchId &&
            x.IsActive && !x.IsBooked && x.StartAtUtc > DateTime.UtcNow &&
            x.Teacher.Status == TeacherStatus.Active && x.Classroom.IsActive && x.Classroom.BranchId == _currentBranch.BranchId, cancellationToken);
        if (slot is null) return Conflict(new { message = "این زمان دیگر در دسترس نیست؛ لطفاً زمان دیگری انتخاب کنید." });
        var localSlotStart = ToTehranLocal(slot.StartAtUtc);
        var localSlotEnd = ToTehranLocal(slot.EndAtUtc);
        var scheduleConflict = await _context.LessonSessions.AnyAsync(x =>
            (x.LessonAssignment.TeacherId == assignment.TeacherId || x.ClassroomId == slot.ClassroomId) &&
            x.Status == LessonSessionStatus.Scheduled && x.SessionDate >= localSlotStart.Date &&
            x.SessionDate < localSlotStart.Date.AddDays(1) && x.StartTime.HasValue && x.EndTime.HasValue &&
            x.StartTime.Value < localSlotEnd.TimeOfDay && x.EndTime.Value > localSlotStart.TimeOfDay, cancellationToken);
        var visitConflict = await _context.EnrollmentRequests.AnyAsync(x => x.VisitClassroomId == slot.ClassroomId &&
            x.Status == EnrollmentRequestStatus.Approved && x.VisitStartAtUtc < slot.EndAtUtc &&
            x.VisitEndAtUtc > slot.StartAtUtc, cancellationToken);
        if (scheduleConflict || visitConflict)
            return Conflict(new { message = "این بازه به دلیل تداخل برنامه مدرس یا اتاق دیگر قابل رزرو نیست." });

        var reserved = await _context.TeacherAvailabilitySlots
            .Where(x => x.Id == slot.Id && x.IsActive && !x.IsBooked)
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.IsBooked, true)
                .SetProperty(x => x.LessonAssignmentId, assignment.Id)
                .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), cancellationToken);
        if (reserved != 1) return Conflict(new { message = "این زمان هم‌زمان توسط هنرجوی دیگری رزرو شد." });

        var localStart = ToTehranLocal(slot.StartAtUtc);
        var localEnd = ToTehranLocal(slot.EndAtUtc);
        var duration = (int)(slot.EndAtUtc - slot.StartAtUtc).TotalMinutes;
        var session = LessonSession.Create(assignment.Id, localStart.Date,
            localStart.TimeOfDay, localEnd.TimeOfDay, duration, "جلسه اول؛ رزرو توسط هنرجو");
        session.AssignClassroom(slot.ClassroomId);
        _context.LessonSessions.Add(session);
        await _context.SaveChangesAsync(cancellationToken);
        await _context.TeacherAvailabilitySlots.Where(x => x.Id == slot.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.LessonSessionId, session.Id), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(new { session.Id, session.SessionDate, session.StartTime, session.EndTime, session.DurationMinutes });
    }

    [Authorize]
    [HasPermission("LessonAssignments", PermissionAction.View)]

    [Authorize]
    [HttpGet("teacher-mine")]
    public async Task<IActionResult> GetTeacherMine(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken))
            return Forbid();

        var assignments = await _context.LessonAssignments.AsNoTracking()
            .Where(x => x.Teacher.UserId == _currentUser.UserId &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderByDescending(x => x.StartDate)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                x.Student.StudentCode,
                InstrumentName = x.Instrument.Name,
                BookTitle = x.Book.Title,
                Status = (int)x.Status,
                x.StartDate,
                x.EndDate,
                SessionCount = x.LessonSessions.Count,
                ScheduledSessionCount = x.LessonSessions.Count(s => s.Status == LessonSessionStatus.Scheduled)
            })
            .ToListAsync(cancellationToken);

        return Ok(assignments);
    }

    [HttpGet("teacher-pending")]
    public async Task<IActionResult> GetTeacherPending(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        var assignments = await _context.LessonAssignments.AsNoTracking()
            .Where(x => x.Teacher.UserId == _currentUser.UserId &&
                x.Status == LessonAssignmentStatus.PendingTeacherApproval &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.CreatedAt)
            .Select(x => new { x.Id, x.CreatedAt, StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                InstrumentName = x.Instrument.Name, BookTitle = x.Book.Title, x.Student.StudentCode })
            .ToListAsync(cancellationToken);
        return Ok(assignments);
    }

    [Authorize]
    [HttpGet("awaiting-pricing")]
    public async Task<IActionResult> GetAwaitingPricing(CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        var assignments = await _context.LessonAssignments.AsNoTracking()
            .Where(x => x.Status == LessonAssignmentStatus.AwaitingPricing &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.UpdatedAt)
            .Select(x => new { x.Id, x.StudentId, StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                x.TeacherId, TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.InstrumentId, InstrumentName = x.Instrument.Name, BookTitle = x.Book.Title, x.CreatedAt })
            .ToListAsync(cancellationToken);
        return Ok(assignments);
    }

    [Authorize]
    [HttpPatch("{id:guid}/teacher-approve")]
    public async Task<IActionResult> TeacherApprove(Guid id, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        var assignment = await _context.LessonAssignments
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (assignment is null) return NotFound();
        if (assignment.Teacher.UserId != _currentUser.UserId) return Forbid();
        if (!await _context.UserBranches.AnyAsync(x => x.UserId == _currentUser.UserId &&
            x.BranchId == _currentBranch.BranchId && x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();
        try
        {
            assignment.MarkTeacherApproved();
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { assignment.Id, Status = (int)assignment.Status });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpPost("{id:guid}/initial-pricing")]
    public async Task<IActionResult> SetInitialPricing(
        Guid id,
        [FromBody] SetInitialLessonPricingRequest request,
        CancellationToken cancellationToken)
    {
        if (!await IsEducationManagerAsync(cancellationToken)) return Forbid();
        if (request.SessionFee <= 0 || !Enum.IsDefined(request.PaymentPlan))
            return BadRequest(new { message = "هزینه جلسه و طرح پرداخت معتبر نیست." });

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var assignment = await _context.LessonAssignments
            .Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (assignment is null) return NotFound();
        if (!_currentBranch.HasBranch || !await _context.UserBranches.AnyAsync(x =>
            x.UserId == assignment.Student.UserId && x.BranchId == _currentBranch.BranchId &&
            x.IsActive && x.Branch.IsActive, cancellationToken)) return Forbid();

        var marker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
        if (await _context.Invoices.AnyAsync(x => x.StudentId == assignment.StudentId &&
            x.Description != null && x.Description.Contains(marker), cancellationToken))
            return Conflict(new { message = "فاکتور جلسه اول این تخصیص قبلاً صادر شده است." });

        try
        {
            assignment.ConfigureInitialPricing(request.SessionFee, request.PaymentPlan, request.PackageSessionCount);
            var invoice = Invoice.Create(assignment.StudentId, DateTime.UtcNow, "شهریه جلسه اول | " + marker);
            invoice.AddItem(InvoiceItem.Create(invoice.Id, null, InvoiceItemType.Other,
                "هزینه جلسه اول آموزشی", request.SessionFee, 1));
            invoice.Confirm();
            _context.Invoices.Add(invoice);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { assignment.Id, Status = (int)assignment.Status, InvoiceId = invoice.Id, Amount = request.SessionFee });
        }
        catch (InvalidOperationException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            return BadRequest(new { message = exception.Message });
        }
    }

    private static DateTime ToTehranLocal(DateTime utc)
    {
        var normalized = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        try { return TimeZoneInfo.ConvertTimeFromUtc(normalized, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")); }
        catch (TimeZoneNotFoundException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
        catch (InvalidTimeZoneException) { return DateTime.SpecifyKind(normalized.AddHours(3.5), DateTimeKind.Unspecified); }
    }

    private async Task<bool> IsEducationManagerAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch ||
            !Guid.TryParse(User.FindFirst("user_branch_role_id")?.Value, out var activeRoleId))
            return false;
        return await _context.UserBranchRoles.AnyAsync(x => x.Id == activeRoleId &&
            x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive && x.UserBranch.Branch.IsActive &&
            x.IsActive && x.Role.IsActive && x.Role.Name == "EducationManager", cancellationToken);
    }

    [HasPermission("Invoices", PermissionAction.View)]
    [HttpGet("{id:guid}/billing-sessions")]
    public async Task<IActionResult> GetBillingSessions(Guid id, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var assignment = await _context.LessonAssignments
            .AsNoTracking()
            .Include(x => x.LessonSessions)
            .FirstOrDefaultAsync(x => x.Id == id && x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);

        if (assignment is null)
            return NotFound(new { message = "تخصیص آموزشی پیدا نشد." });

        var descriptions = await _context.Invoices
            .AsNoTracking()
            .Where(x => x.StudentId == assignment.StudentId &&
                        x.Description != null &&
                        x.Description.Contains("CB-SESSIONS:"))
            .Select(x => x.Description!)
            .ToListAsync(cancellationToken);

        var billedSessionIds = new HashSet<Guid>();
        foreach (var description in descriptions)
        {
            var markerIndex = description.IndexOf("CB-SESSIONS:", StringComparison.Ordinal);
            if (markerIndex < 0) continue;
            var payload = description[(markerIndex + "CB-SESSIONS:".Length)..];
            foreach (var rawId in payload.Split(','))
                if (Guid.TryParse(rawId.Trim(), out var sessionId))
                    billedSessionIds.Add(sessionId);
        }

        var initialInvoiceMarker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
        var hasInitialInvoice = await _context.Invoices.AsNoTracking().AnyAsync(x =>
            x.StudentId == assignment.StudentId && x.Status != InvoiceStatus.Cancelled &&
            x.Description != null && x.Description.Contains(initialInvoiceMarker), cancellationToken);
        if (hasInitialInvoice)
        {
            var firstBillableSession = assignment.LessonSessions
                .Where(x => x.Status != LessonSessionStatus.Cancelled && x.Status != LessonSessionStatus.TeacherAbsent)
                .OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime)
                .FirstOrDefault();
            if (firstBillableSession is not null) billedSessionIds.Add(firstBillableSession.Id);
        }

        var studentInvoices = await _context.Invoices
            .AsNoTracking()
            .Where(x => x.StudentId == assignment.StudentId &&
                        x.Status != InvoiceStatus.Cancelled)
            .Include(x => x.Items)
            .Include(x => x.Discount)
            .ToListAsync(cancellationToken);

        var confirmedInvoices = studentInvoices
            .Where(x => x.Status == InvoiceStatus.Unpaid ||
                        x.Status == InvoiceStatus.PartiallyPaid ||
                        x.Status == InvoiceStatus.Paid)
            .ToList();

        var sessions = assignment.LessonSessions
            .OrderBy(x => x.SessionDate)
            .Select(x => new
            {
                x.Id,
                x.SessionDate,
                x.StartTime,
                x.EndTime,
                x.DurationMinutes,
                Status = (int)x.Status,
                MonthKey = x.SessionDate.ToString("yyyy-MM"),
                IsBilled = billedSessionIds.Contains(x.Id)
            })
            .ToList();

        return Ok(new
        {
            Sessions = sessions,
            PreviousPaidAmount = confirmedInvoices.Sum(x => x.PaidAmount),
            OutstandingBalance = confirmedInvoices
                .Where(x => x.Status == InvoiceStatus.Unpaid || x.Status == InvoiceStatus.PartiallyPaid)
                .Sum(x => Math.Max(0m, x.RemainingAmount))
        });
    }

    [HasPermission("Invoices", PermissionAction.Create)]
    [HttpPost("{id:guid}/billing-invoices")]
    public async Task<IActionResult> CreateBillingInvoice(
        Guid id,
        [FromBody] CreateLessonBillingInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (request.SessionIds is null || request.SessionIds.Count == 0 ||
            request.SessionIds.Any(x => x == Guid.Empty) ||
            request.SessionIds.Distinct().Count() != request.SessionIds.Count)
            return BadRequest(new { message = "حداقل یک جلسه معتبر و بدون تکرار انتخاب کنید." });

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var assignment = await _context.LessonAssignments
            .Include(x => x.LessonSessions)
            .FirstOrDefaultAsync(x => x.Id == id && x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);

        if (assignment is null)
            return NotFound(new { message = "تخصیص آموزشی پیدا نشد." });

        if (assignment.PaymentPlan == PaymentPlanType.PerSession)
            return Conflict(new { message = "برای طرح پرداخت هر جلسه، فاکتور پس از برگزاری جلسه به‌صورت خودکار صادر می‌شود." });

        if (assignment.SessionFee <= 0)
            return Conflict(new { message = "هزینه هر جلسه باید قبل از صدور فاکتور بیشتر از صفر باشد." });

        var selectedIds = request.SessionIds.ToHashSet();
        var selectedSessions = assignment.LessonSessions
            .Where(x => selectedIds.Contains(x.Id))
            .ToList();

        if (selectedSessions.Count != selectedIds.Count)
            return BadRequest(new { message = "یک یا چند جلسه به این تخصیص آموزشی تعلق ندارند." });

        if (selectedSessions.Any(x => x.Status != LessonSessionStatus.Scheduled))
            return Conflict(new { message = "فقط جلسات برنامه‌ریزی‌شده و برگزارنشده قابل صدور فاکتور هستند." });

        var existingDescriptions = await _context.Invoices
            .AsNoTracking()
            .Where(x => x.StudentId == assignment.StudentId &&
                        x.Description != null &&
                        x.Description.Contains("CB-SESSIONS:"))
            .Select(x => x.Description!)
            .ToListAsync(cancellationToken);

        var billedSessionIds = new HashSet<Guid>();
        foreach (var description in existingDescriptions)
        {
            var markerIndex = description.IndexOf("CB-SESSIONS:", StringComparison.Ordinal);
            if (markerIndex < 0) continue;
            var payload = description[(markerIndex + "CB-SESSIONS:".Length)..];
            foreach (var rawId in payload.Split(','))
                if (Guid.TryParse(rawId.Trim(), out var sessionId))
                    billedSessionIds.Add(sessionId);
        }

        var initialInvoiceMarker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
        var hasInitialInvoice = await _context.Invoices.AsNoTracking().AnyAsync(x =>
            x.StudentId == assignment.StudentId && x.Status != InvoiceStatus.Cancelled &&
            x.Description != null && x.Description.Contains(initialInvoiceMarker), cancellationToken);
        if (hasInitialInvoice)
        {
            var firstBillableSession = assignment.LessonSessions
                .Where(x => x.Status != LessonSessionStatus.Cancelled && x.Status != LessonSessionStatus.TeacherAbsent)
                .OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime)
                .FirstOrDefault();
            if (firstBillableSession is not null) billedSessionIds.Add(firstBillableSession.Id);
        }

        if (selectedIds.Any(billedSessionIds.Contains))
            return Conflict(new { message = "حداقل یکی از جلسات انتخاب‌شده قبلاً در فاکتور دیگری محاسبه شده است." });

        if (assignment.PaymentPlan == PaymentPlanType.Prepaid)
        {
            var allPendingSessionIds = assignment.LessonSessions
                .Where(x => x.Status == LessonSessionStatus.Scheduled && !billedSessionIds.Contains(x.Id))
                .Select(x => x.Id)
                .ToHashSet();

            if (!allPendingSessionIds.SetEquals(selectedIds))
                return Conflict(new { message = "برای پیش‌پرداخت باید تمام جلسات برنامه‌ریزی‌شده و فاکتورنشده این تخصیص انتخاب شوند." });
        }

        if (assignment.PaymentPlan == PaymentPlanType.Monthly)
        {
            var months = selectedSessions.Select(x => x.SessionDate.ToString("yyyy-MM")).Distinct().ToList();
            if (months.Count != 1)
                return BadRequest(new { message = "در فاکتور ماهانه، جلسات باید متعلق به یک ماه باشند." });

            var month = months[0];
            var allMonthSessionIds = assignment.LessonSessions
                .Where(x => x.Status == LessonSessionStatus.Scheduled &&
                            x.SessionDate.ToString("yyyy-MM") == month &&
                            !billedSessionIds.Contains(x.Id))
                .Select(x => x.Id)
                .ToHashSet();

            if (!allMonthSessionIds.SetEquals(selectedIds))
                return Conflict(new { message = "برای فاکتور ماهانه باید تمام جلسات برنامه‌ریزی‌شده و فاکتورنشده همان ماه انتخاب شوند." });
        }

        if (assignment.PaymentPlan == PaymentPlanType.Package)
        {
            var packageSize = assignment.PackageSessionCount;
            if (!packageSize.HasValue || packageSize.Value <= 0)
                return Conflict(new { message = "تعداد جلسات بسته در تنظیمات تخصیص آموزشی مشخص نشده است." });

            if (selectedIds.Count != packageSize.Value)
                return Conflict(new { message = $"هر فاکتور بسته‌ای باید دقیقاً شامل {packageSize.Value} جلسه باشد." });

            var pendingSessionsCount = assignment.LessonSessions.Count(x =>
                x.Status == LessonSessionStatus.Scheduled && !billedSessionIds.Contains(x.Id));

            if (pendingSessionsCount < packageSize.Value)
                return Conflict(new { message = $"برای صدور بسته کامل، حداقل {packageSize.Value} جلسه برنامه‌ریزی‌شده و فاکتورنشده لازم است." });
        }

        var marker = "CB-SESSIONS:" + string.Join(",", selectedIds.OrderBy(x => x).Select(x => x.ToString("D")));
        var invoice = Invoice.Create(
            assignment.StudentId,
            DateTime.UtcNow,
            "شهریه آموزشی | " + marker);

        var item = InvoiceItem.Create(
            invoice.Id,
            null,
            InvoiceItemType.Other,
            $"شهریه {selectedSessions.Count} جلسه آموزشی",
            assignment.SessionFee,
            selectedSessions.Count);

        invoice.AddItem(item);
        invoice.Confirm();
        await _context.Invoices.AddAsync(invoice, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = invoice.Id },
            new
            {
                invoice.Id,
                invoice.InvoiceDate,
                invoice.Subtotal,
                invoice.TotalAmount,
                invoice.Status,
                SessionCount = selectedSessions.Count,
                SessionFee = assignment.SessionFee
            });
    }

    [Authorize]
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (_currentUser.UserId == Guid.Empty)
            return Unauthorized();
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsStudentContextAsync(User, cancellationToken)) return Forbid();

        var assignments = await _context.LessonAssignments
            .AsNoTracking()
            .Where(x => x.Student.UserId == _currentUser.UserId && x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderByDescending(x => x.StartDate)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                StudentName = x.Student.User.FirstName + " " + x.Student.User.LastName,
                x.BookId,
                BookTitle = x.Book.Title,
                x.TeacherId,
                TeacherName = x.Teacher.User.FirstName + " " + x.Teacher.User.LastName,
                x.InstrumentId,
                InstrumentName = x.Instrument.Name,
                x.StartDate,
                x.EndDate,
                x.SessionFee,
                PaymentPlan = (int)x.PaymentPlan,
                Status = (int)x.Status,
                Sessions = x.LessonSessions
                    .OrderBy(s => s.SessionDate)
                    .Select(s => new
                    {
                        s.Id,
                        s.SessionDate,
                        s.StartTime,
                        s.EndTime,
                        s.DurationMinutes,
                        Status = (int)s.Status,
                        AttendanceStatus = s.Attendance == null ? (int?)null : (int)s.Attendance.Status,
                        PracticeAssignments = s.PracticeAssignments
                            .OrderBy(p => p.DueDate)
                            .Select(p => new
                            {
                                p.Id,
                                Title = p.BookItem.Title,
                                p.Instruction,
                                p.DueDate,
                                Priority = (int)p.Priority,
                                p.FromReference,
                                p.ToReference,
                                SubmissionStatus = (int)p.SubmissionStatus,
                                p.SubmittedAt,
                                p.TeacherFeedback,
                                p.ReviewedAt,
                                p.AttachmentOriginalName,
                                p.AttachmentSizeBytes
                            }),
                        LessonContents = s.LessonContents
                            .OrderBy(c => c.CreatedAt)
                            .Select(c => new
                            {
                                c.Id,
                                Title = c.BookItem.Title,
                                Type = (int)c.Type,
                                c.FromReference,
                                c.ToReference,
                                c.TeacherNote,
                                Attachments = c.Attachments.OrderBy(file => file.UploadedAtUtc).Select(file => new
                                {
                                    file.Id,
                                    file.OriginalFileName,
                                    file.ContentType,
                                    file.SizeBytes,
                                    file.UploadedAtUtc
                                })
                            }),
                        Evaluation = s.Evaluation == null ? null : new
                        {
                            PracticeStatus = (int)s.Evaluation.PracticeStatus,
                            s.Evaluation.Score,
                            s.Evaluation.Strengths,
                            s.Evaluation.Weaknesses,
                            s.Evaluation.TeacherComment,
                            s.Evaluation.EvaluatedAt
                        }
                    }),
                TeachingPlans = x.TeachingPlans
                    .OrderBy(p => p.DisplayOrder)
                    .Select(p => new
                    {
                        p.Id,
                        p.DisplayOrder,
                        p.StartDate,
                        p.EndDate,
                        Status = (int)p.Status,
                        p.Objective,
                        BookTitle = p.Book.Title,
                        StartItemTitle = p.StartBookItem.Title,
                        TargetItemTitle = p.TargetBookItem == null ? null : p.TargetBookItem.Title
                    })
            })
            .ToListAsync(cancellationToken);

        return Ok(assignments);
    }

    [HasPermission("LessonAssignments", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllLessonAssignmentsQuery(), cancellationToken);
        var branchAssignmentIds = await _ownershipGuard.GetBranchAssignmentIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchAssignmentIds.Contains(x.Id)).ToList());
    }

    [HasPermission("LessonAssignments", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            if (!await _ownershipGuard.CanAccessAssignmentAsync(id, User, cancellationToken)) return NotFound();
            var result = await _mediator.Send(new GetLessonAssignmentByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [HasPermission("LessonAssignments", PermissionAction.View)]
    [HttpGet("studentId/{id:guid}")]
    public async Task<IActionResult> GetByStudentId(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessStudentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetLessonAssignmentByStudentIdQuery(id), cancellationToken);
        var branchAssignmentIds = await _ownershipGuard.GetBranchAssignmentIdsAsync(cancellationToken);
        if (!branchAssignmentIds.Contains(result.Id)) return NotFound();
        return Ok(result);
    }

    [HasPermission("LessonAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id , DateOnly EndDate , CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new CompleteLessonAssignmentCommand(id , EndDate), cancellationToken);
        return Ok(result);
    }

    [HasPermission("LessonAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/suspend")]
    public async Task<IActionResult> Suspend(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new SuspendLessonAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("LessonAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/resume")]
    public async Task<IActionResult> Resume(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new ResumeLessonAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("LessonAssignments", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id,UpdateLessonAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(id, User, cancellationToken)) return NotFound();
        if (id != command.Id)
        {
            return BadRequest();
        }
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}
public sealed record CreateLessonBillingInvoiceRequest(IReadOnlyList<Guid> SessionIds);

public sealed record SetInitialLessonPricingRequest(decimal SessionFee, PaymentPlanType PaymentPlan, int? PackageSessionCount);

public sealed record BookFirstLessonSessionRequest(Guid SlotId);
