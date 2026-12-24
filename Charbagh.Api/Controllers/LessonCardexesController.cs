using Charbagh.Api.Authorization;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Application.Abstractions.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class LessonCardexesController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public LessonCardexesController(
        CharbaghDbContext context,
        TeacherOwnershipGuard ownershipGuard,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch)
    {
        _context = context;
        _ownershipGuard = ownershipGuard;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }


    [HttpGet]
    [HasPermission("LessonCardexes", PermissionAction.View)]
    public async Task<IActionResult> GetManagementList(
        [FromQuery] string? search,
        [FromQuery] int? status,
        [FromQuery] int limit = 100,
        CancellationToken cancellationToken = default)
    {
        if (!_currentBranch.HasBranch ||
            await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) ||
            await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken))
            return Forbid();

        limit = Math.Clamp(limit, 1, 200);
        var branchId = _currentBranch.BranchId;
        var query = _context.LessonCardexes.AsNoTracking()
            .Where(x =>
                x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b =>
                    b.BranchId == branchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonSession.LessonAssignment.Teacher.User.UserBranches.Any(b =>
                    b.BranchId == branchId && b.IsActive && b.Branch.IsActive));

        if (status.HasValue && Enum.IsDefined(typeof(LessonCardexStatus), status.Value))
            query = query.Where(x => (int)x.Status == status.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                (x.LessonSession.LessonAssignment.Student.User.FirstName + " " +
                 x.LessonSession.LessonAssignment.Student.User.LastName).Contains(term) ||
                (x.LessonSession.LessonAssignment.Student.StudentCode != null &&
                 x.LessonSession.LessonAssignment.Student.StudentCode.Contains(term)) ||
                (x.LessonSession.LessonAssignment.Teacher.User.FirstName + " " +
                 x.LessonSession.LessonAssignment.Teacher.User.LastName).Contains(term) ||
                x.LessonSession.LessonAssignment.Instrument.Name.Contains(term));
        }

        var items = await query
            .OrderByDescending(x => x.LessonSession.SessionDate)
            .ThenByDescending(x => x.LessonSession.StartTime)
            .Take(limit)
            .Select(x => new
            {
                x.Id,
                x.LessonSessionId,
                Status = (int)x.Status,
                x.CompletedAtUtc,
                x.SessionFee,
                StudentId = x.LessonSession.LessonAssignment.StudentId,
                StudentName = x.LessonSession.LessonAssignment.Student.User.FirstName + " " +
                    x.LessonSession.LessonAssignment.Student.User.LastName,
                StudentCode = x.LessonSession.LessonAssignment.Student.StudentCode,
                TeacherName = x.LessonSession.LessonAssignment.Teacher.User.FirstName + " " +
                    x.LessonSession.LessonAssignment.Teacher.User.LastName,
                InstrumentName = x.LessonSession.LessonAssignment.Instrument.Name,
                SessionDate = x.LessonSession.SessionDate,
                x.LessonSession.StartTime,
                x.LessonSession.EndTime,
                SessionStatus = (int)x.LessonSession.Status,
                InvoiceStatus = x.Invoice == null ? (int?)null : (int?)x.Invoice.Status,
                InvoiceTotal = x.Invoice == null ? (decimal?)null : x.Invoice.TotalAmount,
                LastAuditAtUtc = x.Audits.OrderByDescending(a => a.OccurredAtUtc)
                    .Select(a => (DateTime?)a.OccurredAtUtc).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpGet("session/{lessonSessionId:guid}")]
    [HasPermission("LessonCardexes", PermissionAction.View)]
    public async Task<IActionResult> GetBySession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken))
            return NotFound();

        var cardex = await _context.LessonCardexes.AsNoTracking()
            .Where(x => x.LessonSessionId == lessonSessionId)
            .Select(x => new
            {
                x.Id,
                x.LessonSessionId,
                Status = (int)x.Status,
                x.CompletedAtUtc,
                x.SessionFee,
                x.InvoiceId,
                Scheduled = new
                {
                    x.LessonSession.SessionDate,
                    x.LessonSession.StartTime,
                    x.LessonSession.EndTime,
                    x.LessonSession.DurationMinutes
                },
                Actual = new
                {
                    CheckInAt = x.LessonSession.Attendance == null ? null : x.LessonSession.Attendance.CheckInAt,
                    CheckOutAt = x.LessonSession.Attendance == null ? null : x.LessonSession.Attendance.CheckOutAt,
                    AttendanceStatus = x.LessonSession.Attendance == null ? (int?)null : (int?)x.LessonSession.Attendance.Status
                },
                Evaluation = x.LessonSession.Evaluation == null ? null : new
                {
                    x.LessonSession.Evaluation.PracticeStatus,
                    x.LessonSession.Evaluation.Score,
                    x.LessonSession.Evaluation.Strengths,
                    x.LessonSession.Evaluation.Weaknesses,
                    x.LessonSession.Evaluation.TeacherComment,
                    x.LessonSession.Evaluation.EvaluatedAt
                },
                LessonContents = x.LessonSession.LessonContents.Select(item => new
                {
                    item.Id,
                    item.Type,
                    item.BookItemId,
                    BookItemTitle = item.BookItem.Title,
                    item.FromReference,
                    item.ToReference,
                    item.TeacherNote,
                    Attachments = item.Attachments.OrderBy(file => file.UploadedAtUtc).Select(file => new
                    {
                        file.Id,
                        file.OriginalFileName,
                        file.ContentType,
                        file.SizeBytes,
                        file.UploadedAtUtc
                    })
                }),
                PracticeAssignments = x.LessonSession.PracticeAssignments.Select(item => new
                {
                    item.Id,
                    item.BookItemId,
                    BookItemTitle = item.BookItem.Title,
                    item.FromReference,
                    item.ToReference,
                    item.Instruction,
                    item.DueDate,
                    item.Priority,
                    item.SubmissionStatus,
                    item.TeacherFeedback,
                    item.AttachmentOriginalName
                }),
                Invoice = x.Invoice == null ? null : new
                {
                    x.Invoice.Id,
                    x.Invoice.InvoiceDate,
                    x.Invoice.TotalAmount,
                    x.Invoice.PaidAmount,
                    x.Invoice.RemainingAmount,
                    Status = (int)x.Invoice.Status
                },
                Audits = x.Audits.OrderByDescending(a => a.OccurredAtUtc).Select(a => new
                {
                    a.Action,
                    a.Reason,
                    a.OccurredAtUtc,
                    PerformedBy = a.PerformedByUser.FirstName + " " + a.PerformedByUser.LastName
                })
            })
            .FirstOrDefaultAsync(cancellationToken);

        return cardex is null ? NotFound() : Ok(cardex);
    }

    [HttpPost("{id:guid}/complete")]
    [HasPermission("LessonCardexes", PermissionAction.Update)]
    public async Task<IActionResult> Complete(Guid id, CancellationToken cancellationToken)
    {
        var cardex = await _context.LessonCardexes
            .Include(x => x.LessonSession)
                .ThenInclude(x => x.LessonAssignment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (cardex is null) return NotFound();
        if (!await _ownershipGuard.CanAccessSessionAsync(cardex.LessonSessionId, User, cancellationToken))
            return NotFound();
        if (cardex.LessonSession.Status != LessonSessionStatus.Completed)
            return Conflict(new { message = "پس از ثبت پایان جلسه می‌توانید کارتکس را تکمیل کنید." });

        try
        {
            cardex.Complete(_currentUser.UserId, cardex.SessionFee ?? cardex.LessonSession.LessonAssignment.SessionFee);
            _context.LessonCardexAudits.Add(LessonCardexAudit.Create(
                cardex.Id, "Completed", null, _currentUser.UserId));
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { cardex.Id, Status = (int)cardex.Status });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:guid}/reopen")]
    [HasPermission("LessonCardexes", PermissionAction.Approve)]
    public async Task<IActionResult> Reopen(Guid id, ReopenLessonCardexRequest request, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch ||
            await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) ||
            await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken))
            return Forbid();

        if (request is null || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "ثبت دلیل بازگشایی کارتکس الزامی است." });
        if (request.Reason.Trim().Length > 1000)
            return BadRequest(new { message = "دلیل بازگشایی نمی‌تواند بیشتر از ۱۰۰۰ نویسه باشد." });

        var branchId = _currentBranch.BranchId;
        var cardex = await _context.LessonCardexes
            .Include(x => x.LessonSession)
            .FirstOrDefaultAsync(x =>
                x.Id == id &&
                x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b =>
                    b.BranchId == branchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonSession.LessonAssignment.Teacher.User.UserBranches.Any(b =>
                    b.BranchId == branchId && b.IsActive && b.Branch.IsActive),
                cancellationToken);
        if (cardex is null) return NotFound();
        if (!await _ownershipGuard.CanAccessSessionAsync(cardex.LessonSessionId, User, cancellationToken))
            return NotFound();

        // An issued invoice is a financial record and must never be silently detached or recalculated
        // by reopening an educational cardex. Finance must resolve the invoice through its own workflow.
        if (cardex.InvoiceId.HasValue)
            return Conflict(new { message = "برای این کارتکس فاکتور صادر شده است؛ ابتدا وضعیت فاکتور باید از مسیر مالی تعیین تکلیف شود." });

        try
        {
            cardex.Reopen(_currentUser.UserId, request.Reason);
            _context.LessonCardexAudits.Add(LessonCardexAudit.Create(
                cardex.Id, "Reopened", request.Reason, _currentUser.UserId));
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { cardex.Id, Status = (int)cardex.Status });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}

public sealed record ReopenLessonCardexRequest(string Reason);
