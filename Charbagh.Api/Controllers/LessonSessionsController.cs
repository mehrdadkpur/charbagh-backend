using Charbagh.Domain.Enums;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Api.Authorization;
﻿using MediatR;
using System.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Charbagh.Application.LessonSessions.Create;
using Charbagh.Application.LessonSessions.GetById;
using Charbagh.Application.LessonSessions.GetAll;
using Charbagh.Application.LessonSessions.GetByAssignment;
using Charbagh.Application.LessonSessions.Update;
using Charbagh.Application.LessonSessions.Complete;
using Charbagh.Application.LessonSessions.Cancel;
using Charbagh.Application.LessonSessions.StudentAbsent;
using Charbagh.Application.LessonSessions.TeacherAbsent;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Domain.Entities.Finance;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class LessonSessionsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public LessonSessionsController(IMediator mediator, CharbaghDbContext context, TeacherOwnershipGuard ownershipGuard, ICurrentUser currentUser, ICurrentBranch currentBranch)
    {
        _mediator = mediator;
        _context = context;
        _ownershipGuard = ownershipGuard;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }


    [Authorize]
    [HttpGet("teacher-mine")]
    public async Task<IActionResult> GetTeacherMine(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken))
            return Forbid();

        var sessions = await _context.LessonSessions.AsNoTracking()
            .Where(x => x.LessonAssignment.Teacher.UserId == _currentUser.UserId &&
                x.LessonAssignment.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonAssignment.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.SessionDate).ThenBy(x => x.StartTime)
            .Select(x => new
            {
                x.Id,
                x.LessonAssignmentId,
                x.SessionDate,
                x.StartTime,
                x.EndTime,
                x.DurationMinutes,
                StudentId = x.LessonAssignment.StudentId,
                StudentName = x.LessonAssignment.Student.User.FirstName + " " + x.LessonAssignment.Student.User.LastName,
                x.LessonAssignment.Student.StudentCode,
                InstrumentName = x.LessonAssignment.Instrument.Name,
                BookTitle = x.LessonAssignment.Book.Title,
                Status = (int)x.Status,
                AttendanceStatus = x.Attendance == null ? (int?)null : (int?)x.Attendance.Status,
                CheckInAt = x.Attendance == null ? null : x.Attendance.CheckInAt,
                CheckOutAt = x.Attendance == null ? null : x.Attendance.CheckOutAt,
                PracticeCount = x.PracticeAssignments.Count,
                LessonContentCount = x.LessonContents.Count,
                EvaluationId = x.Evaluation == null ? (Guid?)null : x.Evaluation.Id,
                EvaluationScore = x.Evaluation == null ? (decimal?)null : x.Evaluation.Score,
                EvaluationPracticeStatus = x.Evaluation == null ? (int?)null : (int?)x.Evaluation.PracticeStatus,
                EvaluationStrengths = x.Evaluation == null ? null : x.Evaluation.Strengths,
                EvaluationWeaknesses = x.Evaluation == null ? null : x.Evaluation.Weaknesses,
                EvaluationTeacherComment = x.Evaluation == null ? null : x.Evaluation.TeacherComment
            })
            .ToListAsync(cancellationToken);

        return Ok(sessions);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create(CreateLessonSessionCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(command.LessonAssignmentId, User, cancellationToken)) return NotFound();
        var assignment = await _context.LessonAssignments.FirstOrDefaultAsync(x => x.Id == command.LessonAssignmentId, cancellationToken);
        if (assignment is null) return NotFound();
        if (assignment.Status is not (LessonAssignmentStatus.Active or LessonAssignmentStatus.Suspended))
            return Conflict(new { message = "جلسه فقط پس از پرداخت جلسه اول و فعال‌شدن تخصیص قابل برنامه‌ریزی است." });
        var result = await _mediator.Send(command, cancellationToken);
        if (!await _context.LessonCardexes.AnyAsync(x => x.LessonSessionId == result.Id, cancellationToken))
        {
            _context.LessonCardexes.Add(LessonCardex.Create(result.Id));
            await _context.SaveChangesAsync(cancellationToken);
        }

        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllLessonSessionsQuery(), cancellationToken);
        var branchSessionIds = await _ownershipGuard.GetBranchSessionIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchSessionIds.Contains(x.Id)).ToList());
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.View)]
    [HttpGet("assignment/{lessonAssignmentId:guid}")]
    public async Task<IActionResult> GetByAssignment(Guid lessonAssignmentId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessAssignmentAsync(lessonAssignmentId, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetLessonSessionsByAssignmentQuery(lessonAssignmentId), cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            if (!await _ownershipGuard.CanAccessSessionAsync(id, User, cancellationToken)) return NotFound();
            var result = await _mediator.Send(new GetLessonSessionByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/complete")]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var session = await _context.LessonSessions
            .Include(x => x.LessonAssignment)
            .Include(x => x.Attendance)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (session is null)
            return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(session.LessonAssignmentId, User, cancellationToken)) return NotFound();
        if (session.Attendance is null)
            return Conflict(new { message = "پیش از تکمیل جلسه، حضور و غیاب را ثبت کنید." });
        if (session.Attendance.Status is not (AttendanceStatus.Present or AttendanceStatus.Late))
            return Conflict(new { message = "برای جلسه دارای غیبت، عملیات غیبت هنرجو را ثبت کنید؛ فقط جلسه برگزارشده قابل تکمیل است." });
        if (!session.Attendance.CheckInAt.HasValue || !session.Attendance.CheckOutAt.HasValue)
            return Conflict(new { message = "زمان واقعی ورود و خروج هنرجو باید پیش از تکمیل جلسه ثبت شود." });

        var cardex = await _context.LessonCardexes.FirstOrDefaultAsync(x => x.LessonSessionId == id, cancellationToken);
        if (cardex is null)
        {
            cardex = LessonCardex.Create(id);
            _context.LessonCardexes.Add(cardex);
        }
        if (cardex.Status != LessonCardexStatus.Open)
            return Conflict(new { message = "کارتکس این جلسه قبلاً تکمیل شده است؛ برای اصلاح، ابتدا باید با مجوز مربوطه بازگشایی شود." });

        var result = await _mediator.Send(new SetTeachingLessonSessionCommand(id), cancellationToken);

        var assignment = session.LessonAssignment;
        cardex.SetSessionFee(assignment.SessionFee);
        _context.LessonCardexAudits.Add(LessonCardexAudit.Create(
            cardex.Id, "LessonEnded", null, _currentUser.UserId));
        var isPaidInitialSession = assignment.Status == LessonAssignmentStatus.AwaitingFirstSession;
        if (isPaidInitialSession)
        {
            assignment.ActivateAfterFirstSession();
            var initialMarker = "CB-INITIAL-ASSIGNMENT:" + assignment.Id.ToString("D");
            var initialInvoice = await _context.Invoices.FirstOrDefaultAsync(x =>
                x.StudentId == assignment.StudentId && x.Description != null &&
                x.Description.Contains(initialMarker), cancellationToken);
            if (initialInvoice is not null)
                cardex.LinkInvoice(initialInvoice.Id);
            await _context.SaveChangesAsync(cancellationToken);
        }
        else if (assignment.Status == LessonAssignmentStatus.Active)
        {
            if (assignment.SessionFee <= 0)
                return Conflict(new { message = "هزینه هر جلسه برای این تخصیص تعیین نشده است؛ فاکتور صادر نشد." });

            // Every lesson after the already-paid first session is invoiced independently.
            // Do not branch on legacy monthly/package values: the current business rule is per-session billing.
            var marker = "CB-SESSION:" + session.Id.ToString("D");
            var sessionInvoice = await _context.Invoices
                .FirstOrDefaultAsync(x => x.StudentId == assignment.StudentId &&
                    x.Description != null && x.Description.Contains(marker), cancellationToken);

            var invoiceCreated = sessionInvoice is null;
            if (sessionInvoice is null)
            {
                sessionInvoice = Invoice.Create(
                    assignment.StudentId,
                    DateTime.UtcNow,
                    "شهریه جلسه آموزشی | " + marker);

                var item = InvoiceItem.Create(
                    sessionInvoice.Id,
                    null,
                    InvoiceItemType.Other,
                    "هزینه یک جلسه آموزشی",
                    assignment.SessionFee,
                    1);

                sessionInvoice.AddItem(item);
                sessionInvoice.Confirm();
                await _context.Invoices.AddAsync(sessionInvoice, cancellationToken);
            }

            cardex.LinkInvoice(sessionInvoice.Id);

            if (invoiceCreated)
            {
                var recipients = await _context.Students
                    .Where(x => x.Id == assignment.StudentId)
                    .Select(x => new
                    {
                        StudentUserId = x.UserId,
                        ParentUserIds = x.StudentParents
                            .Where(link => link.Parent.Status == ParentStatus.Active)
                            .Select(link => link.Parent.UserId)
                            .ToList()
                    })
                    .FirstAsync(cancellationToken);

                var recipientIds = recipients.ParentUserIds
                    .Append(recipients.StudentUserId)
                    .Where(userId => userId != Guid.Empty)
                    .Distinct();

                foreach (var recipientId in recipientIds)
                {
                    _context.UserNotifications.Add(UserNotification.Create(
                        recipientId,
                        "InvoiceReady",
                        "فاکتور جلسه آماده پرداخت است",
                        $"فاکتور جلسه آموزشی به مبلغ {assignment.SessionFee:N0} تومان صادر شد.",
                        "/profile/invoices"));
                }
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var session = await _context.LessonSessions.Include(x => x.LessonAssignment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(session.LessonAssignmentId, User, cancellationToken)) return NotFound();
        var isUnstartedFirstSession = session.LessonAssignment.Status == LessonAssignmentStatus.AwaitingFirstSession;
        var result = await _mediator.Send(new CancelLessonSessionCommand(id), cancellationToken);
        if (isUnstartedFirstSession)
        {
            var slot = await _context.TeacherAvailabilitySlots.FirstOrDefaultAsync(x => x.LessonSessionId == id, cancellationToken);
            if (slot is not null) slot.Release(session.LessonAssignmentId, session.Id);
            await _context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/student-absent")]
    public async Task<IActionResult> StudentAbsent(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessSessionAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new StudentAbsentLessonSessionCommand(id), cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Update)]
    [HttpPatch("{id:guid}/teacher-absent")]
    public async Task<IActionResult> TeacherAbsent(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var session = await _context.LessonSessions.Include(x => x.LessonAssignment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (session is null) return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(session.LessonAssignmentId, User, cancellationToken)) return NotFound();
        var isUnstartedFirstSession = session.LessonAssignment.Status == LessonAssignmentStatus.AwaitingFirstSession;
        var result = await _mediator.Send(new TeacherAbsentLessonSessionCommand(id), cancellationToken);
        if (isUnstartedFirstSession)
        {
            var slot = await _context.TeacherAvailabilitySlots.FirstOrDefaultAsync(x => x.LessonSessionId == id, cancellationToken);
            if (slot is not null) slot.Release(session.LessonAssignmentId, session.Id);
            await _context.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return Ok(result);
    }

    [Authorize]
    [HasPermission("LessonSessions", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateLessonSessionCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id) return BadRequest();
        var existing = await _context.LessonSessions.Include(x => x.LessonAssignment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (existing is null) return NotFound();
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessAssignmentAsync(existing.LessonAssignmentId, User, cancellationToken)) return NotFound();
        if (existing.LessonAssignment.Status is not (LessonAssignmentStatus.Active or LessonAssignmentStatus.Suspended))
            return Conflict(new { message = "جلسه تخصیص در مرحله پذیرش یا پرداخت قابل ویرایش نیست." });
        var result = await _mediator.Send(command, cancellationToken);
        return Ok(result);
    }
}