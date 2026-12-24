using Charbagh.Application.PracticeAssignments.Create;
using Charbagh.Application.PracticeAssignments.GetAll;
using Charbagh.Application.PracticeAssignments.GetById;
using Charbagh.Application.PracticeAssignments.SetHigh;
using Charbagh.Application.PracticeAssignments.SetLow;
using Charbagh.Application.PracticeAssignments.SetNormal;
using Charbagh.Application.PracticeAssignments.Update;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Api.Authorization;
using Charbagh.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public sealed class PracticeAssignmentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private readonly TeacherOwnershipGuard _ownershipGuard;

    private const long MaxSubmissionFileSize = 25 * 1024 * 1024;

    public PracticeAssignmentsController(
        IMediator mediator,
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        TeacherOwnershipGuard ownershipGuard)
    {
        _mediator = mediator;
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _environment = environment;
        _configuration = configuration;
        _ownershipGuard = ownershipGuard;
    }

    [Authorize]
    [HttpGet("teacher-mine")]
    public async Task<IActionResult> GetTeacherMine(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch || !await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken))
            return Forbid();

        var practices = await _context.PracticeAssignments.AsNoTracking()
            .Where(x => x.LessonSession.LessonAssignment.Teacher.UserId == _currentUser.UserId &&
                x.LessonSession.LessonAssignment.Teacher.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
                x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .OrderBy(x => x.DueDate)
            .Select(x => new
            {
                x.Id,
                x.LessonSessionId,
                StudentId = x.LessonSession.LessonAssignment.StudentId,
                StudentName = x.LessonSession.LessonAssignment.Student.User.FirstName + " " + x.LessonSession.LessonAssignment.Student.User.LastName,
                InstrumentName = x.LessonSession.LessonAssignment.Instrument.Name,
                SessionDate = x.LessonSession.SessionDate,
                Title = x.BookItem.Title,
                x.Instruction,
                x.DueDate,
                Priority = (int)x.Priority,
                SubmissionStatus = (int)x.SubmissionStatus,
                x.SubmittedAt,
                x.TeacherFeedback,
                x.ReviewedAt,
                x.AttachmentOriginalName,
                x.AttachmentSizeBytes
            })
            .ToListAsync(cancellationToken);

        return Ok(practices);
    }

    [HttpGet("session/{lessonSessionId:guid}")]
    public async Task<IActionResult> GetBySession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty || !_currentBranch.HasBranch)
            return Unauthorized();

        var session = await _context.LessonSessions
            .AsNoTracking()
            .Include(x => x.LessonAssignment)
                .ThenInclude(x => x.Student)
                    .ThenInclude(x => x.StudentParents)
                        .ThenInclude(x => x.Parent)
            .Include(x => x.LessonAssignment)
                .ThenInclude(x => x.Student)
                    .ThenInclude(x => x.User)
                        .ThenInclude(x => x.UserBranches)
            .Include(x => x.LessonAssignment)
                .ThenInclude(x => x.Teacher)
                    .ThenInclude(x => x.User)
                        .ThenInclude(x => x.UserBranches)
            .FirstOrDefaultAsync(x => x.Id == lessonSessionId, cancellationToken);

        if (session is null) return NotFound();
        var assignment = session.LessonAssignment;
        var isStudentContext = await _ownershipGuard.IsStudentContextAsync(User, cancellationToken);
        var isParentContext = await _ownershipGuard.IsParentContextAsync(User, cancellationToken);
        var isTeacherContext = await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken);
        var studentInBranch = assignment.Student.User.UserBranches.Any(x => x.BranchId == _currentBranch.BranchId && x.IsActive);
        var teacherInBranch = assignment.Teacher.User.UserBranches.Any(x => x.BranchId == _currentBranch.BranchId && x.IsActive);
        var parentInBranch = assignment.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active);
        var canRead = (assignment.Student.UserId == _currentUser.UserId && studentInBranch && isStudentContext) ||
                      (parentInBranch && studentInBranch && isParentContext) ||
                      (assignment.Teacher.UserId == _currentUser.UserId && teacherInBranch && isTeacherContext);
        if (!canRead) return Forbid();

        var practices = await _context.PracticeAssignments
            .AsNoTracking()
            .Where(x => x.LessonSessionId == lessonSessionId)
            .OrderBy(x => x.DueDate)
            .Select(x => new
            {
                x.Id,
                x.LessonSessionId,
                x.BookItemId,
                Title = x.BookItem.Title,
                x.FromReference,
                x.ToReference,
                x.Instruction,
                x.DueDate,
                Priority = (int)x.Priority,
                SubmissionStatus = (int)x.SubmissionStatus,
                x.SubmittedAt,
                x.TeacherFeedback,
                x.ReviewedAt,
                x.AttachmentOriginalName,
                x.AttachmentSizeBytes
            })
            .ToListAsync(cancellationToken);

        return Ok(practices);
    }

    [Authorize]
    [HttpGet("{id:guid}/submission")]
    public async Task<IActionResult> GetSubmission(Guid id, CancellationToken cancellationToken)
    {
        var access = await LoadPracticeForCurrentUser(id, cancellationToken);
        if (access.Error is not null) return access.Error;
        if (!access.CanSubmit && !access.CanReview) return Forbid();

        var practice = access.Practice!;
        return Ok(new
        {
            practice.Id,
            SubmissionText = practice.SubmissionText,
            SubmissionStatus = (int)practice.SubmissionStatus,
            practice.SubmittedAt,
            practice.TeacherFeedback,
            practice.ReviewedAt,
            practice.AttachmentOriginalName,
            practice.AttachmentContentType,
            practice.AttachmentSizeBytes,
            HasAttachment = !string.IsNullOrWhiteSpace(practice.AttachmentKey),
            CanSubmit = access.CanSubmit,
            CanReview = access.CanReview
        });
    }

    [Authorize]
    [HttpPut("{id:guid}/submission")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxSubmissionFileSize + 1024 * 1024)]
    public async Task<IActionResult> Submit(
        Guid id,
        [FromForm] string? submissionText,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        var access = await LoadPracticeForCurrentUser(id, cancellationToken);
        if (access.Error is not null) return access.Error;
        if (!access.CanSubmit) return Forbid();

        var practice = access.Practice!;
        if (submissionText?.Length > 10000)
            return BadRequest(new { message = "توضیح تمرین نمی‌تواند بیش از ۱۰٬۰۰۰ نویسه باشد." });

        string? newKey = null;
        string? previousKey = null;
        var attachmentKey = practice.AttachmentKey;
        var originalName = practice.AttachmentOriginalName;
        var contentType = practice.AttachmentContentType;
        var sizeBytes = practice.AttachmentSizeBytes;

        if (file is not null && file.Length > 0)
        {
            if (file.Length > MaxSubmissionFileSize)
                return BadRequest(new { message = "حداکثر حجم فایل ارسالی ۲۵ مگابایت است." });

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!IsAllowedSubmissionFile(extension))
                return BadRequest(new { message = "فرمت فایل مجاز نیست. PDF، تصویر JPG/PNG یا فایل صوتی MP3/WAV/M4A ارسال کنید." });

            if (!await HasValidFileSignature(file, extension, cancellationToken))
                return BadRequest(new { message = "محتوای فایل با فرمت اعلام‌شده مطابقت ندارد." });

            var safeContentType = GetSubmissionContentType(extension);
            newKey = Guid.NewGuid().ToString("N") + extension;
            attachmentKey = newKey;
            originalName = Path.GetFileName(file.FileName);
            if (originalName.Length > 255) originalName = originalName[..255];
            contentType = safeContentType;
            sizeBytes = file.Length;
        }

        try
        {
            var storageDirectory = GetSubmissionStorageDirectory();
            Directory.CreateDirectory(storageDirectory);
            if (file is not null && newKey is not null)
            {
                var targetPath = Path.Combine(storageDirectory, newKey);
                await using var output = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await file.CopyToAsync(output, cancellationToken);
            }

            previousKey = practice.Submit(submissionText, attachmentKey, originalName, contentType, sizeBytes);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (ArgumentException ex)
        {
            if (newKey is not null) TryDeleteSubmissionFile(newKey);
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            if (newKey is not null) TryDeleteSubmissionFile(newKey);
            return Conflict(new { message = ex.Message });
        }
        catch
        {
            if (newKey is not null) TryDeleteSubmissionFile(newKey);
            throw;
        }

        if (newKey is not null && !string.IsNullOrWhiteSpace(previousKey) && previousKey != newKey)
            TryDeleteSubmissionFile(previousKey);

        return Ok(new
        {
            practice.Id,
            SubmissionStatus = (int)practice.SubmissionStatus,
            practice.SubmittedAt,
            practice.AttachmentOriginalName,
            practice.AttachmentSizeBytes
        });
    }

    [Authorize]
    [HttpPost("{id:guid}/review")]
    public async Task<IActionResult> Review(Guid id, [FromBody] ReviewPracticeSubmissionRequest request, CancellationToken cancellationToken)
    {
        var access = await LoadPracticeForCurrentUser(id, cancellationToken);
        if (access.Error is not null) return access.Error;
        if (!access.CanReview) return Forbid();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });

        var practice = access.Practice!;
        try
        {
            practice.Review(request.Status, request.Feedback, _currentUser.UserId);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }

        return Ok(new
        {
            practice.Id,
            SubmissionStatus = (int)practice.SubmissionStatus,
            practice.TeacherFeedback,
            practice.ReviewedAt,
            practice.ReviewedByUserId
        });
    }

    [Authorize]
    [HttpGet("{id:guid}/submission-file")]
    public async Task<IActionResult> DownloadSubmissionFile(Guid id, CancellationToken cancellationToken)
    {
        var access = await LoadPracticeForCurrentUser(id, cancellationToken);
        if (access.Error is not null) return access.Error;
        if (!access.CanSubmit && !access.CanReview) return Forbid();

        var practice = access.Practice!;
        if (string.IsNullOrWhiteSpace(practice.AttachmentKey))
            return NotFound();

        var path = Path.Combine(GetSubmissionStorageDirectory(), Path.GetFileName(practice.AttachmentKey));
        if (!System.IO.File.Exists(path)) return NotFound();

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return File(stream, practice.AttachmentContentType ?? "application/octet-stream",
            practice.AttachmentOriginalName ?? "practice-submission");
    }

    private async Task<PracticeAccessResult> LoadPracticeForCurrentUser(Guid id, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty || !_currentBranch.HasBranch)
            return new PracticeAccessResult(null, false, false, Unauthorized());

        var practice = await _context.PracticeAssignments
            .Include(x => x.LessonSession)
                .ThenInclude(x => x.LessonAssignment)
                    .ThenInclude(x => x.Student)
                        .ThenInclude(x => x.StudentParents)
                            .ThenInclude(x => x.Parent)
            .Include(x => x.LessonSession)
                .ThenInclude(x => x.LessonAssignment)
                    .ThenInclude(x => x.Student)
                        .ThenInclude(x => x.User)
                            .ThenInclude(x => x.UserBranches)
            .Include(x => x.LessonSession)
                .ThenInclude(x => x.LessonAssignment)
                    .ThenInclude(x => x.Teacher)
                        .ThenInclude(x => x.User)
                            .ThenInclude(x => x.UserBranches)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (practice is null)
            return new PracticeAccessResult(null, false, false, NotFound());

        var assignment = practice.LessonSession.LessonAssignment;
        var studentInBranch = assignment.Student.User.UserBranches.Any(x => x.BranchId == _currentBranch.BranchId && x.IsActive);
        var teacherInBranch = assignment.Teacher.User.UserBranches.Any(x => x.BranchId == _currentBranch.BranchId && x.IsActive);
        if (!studentInBranch && !teacherInBranch)
            return new PracticeAccessResult(null, false, false, Forbid());

        var isStudentContext = await _ownershipGuard.IsStudentContextAsync(User, cancellationToken);
        var isParentContext = await _ownershipGuard.IsParentContextAsync(User, cancellationToken);
        var isTeacherContext = await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken);
        var canSubmit = assignment.Student.UserId == _currentUser.UserId && studentInBranch && isStudentContext;
        var canReview = assignment.Teacher.UserId == _currentUser.UserId && teacherInBranch && isTeacherContext;
        var canRead = (assignment.Student.UserId == _currentUser.UserId && studentInBranch && isStudentContext) ||
            (assignment.Student.StudentParents.Any(link => link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active) && studentInBranch && isParentContext) || canReview;
        if (!canRead) return new PracticeAccessResult(null, false, false, Forbid());
        return new PracticeAccessResult(practice, canSubmit, canReview, null);
    }

    private string GetSubmissionStorageDirectory()
    {
        var configured = _configuration["Storage:PracticeSubmissionsPath"];
        return Path.IsPathRooted(configured ?? string.Empty)
            ? configured!
            : Path.Combine(_environment.ContentRootPath, configured ?? Path.Combine("App_Data", "practice-submissions"));
    }

    private void TryDeleteSubmissionFile(string key)
    {
        try
        {
            var path = Path.Combine(GetSubmissionStorageDirectory(), Path.GetFileName(key));
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch { /* Orphan cleanup can be retried operationally. */ }
    }

    private static bool IsAllowedSubmissionFile(string extension) =>
        extension is ".pdf" or ".jpg" or ".jpeg" or ".png" or ".mp3" or ".wav" or ".m4a";

    private static string GetSubmissionContentType(string extension) => extension switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".m4a" => "audio/mp4",
        _ => "application/octet-stream"
    };

    private static async Task<bool> HasValidFileSignature(IFormFile file, string extension, CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        if (extension == ".pdf") return read >= 5 && header.AsSpan(0, 5).SequenceEqual("%PDF-"u8);
        if (extension is ".jpg" or ".jpeg") return read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
        if (extension == ".png") return read >= 8 && header.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        if (extension == ".wav") return read >= 12 && header.AsSpan(0, 4).SequenceEqual("RIFF"u8) && header.AsSpan(8, 4).SequenceEqual("WAVE"u8);
        if (extension == ".m4a") return read >= 8 && header.AsSpan(4, 4).SequenceEqual("ftyp"u8);
        if (extension == ".mp3") return read >= 3 && (header.AsSpan(0, 3).SequenceEqual("ID3"u8) || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0));
        return false;
    }

    private sealed record PracticeAccessResult(PracticeAssignment? Practice, bool CanSubmit, bool CanReview, IActionResult? Error);

    [HasPermission("PracticeAssignments", PermissionAction.Create)]
    [HttpPost]
    public async Task<IActionResult> Create( CreatePracticeAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(command.LessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(command.LessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);

        return CreatedAtAction( nameof(GetById), new { id = result.Id }, result);
    }

    [HasPermission("PracticeAssignments", PermissionAction.View)]
    [HttpGet]
    public async Task<IActionResult> GetAll ( CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllPracticeAssignmentsQuery(), cancellationToken);
        var branchPracticeIds = await _ownershipGuard.GetBranchPracticeIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchPracticeIds.Contains(x.Id)).ToList());
    }

    [HasPermission("PracticeAssignments", PermissionAction.View)]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id , CancellationToken cancellationToken)
        {
            if (!await _ownershipGuard.CanAccessPracticeAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
            var result = await _mediator.Send(new GetPracticeAssignmentByIdQuery(id), cancellationToken);
            return Ok(result);
        }

    [HasPermission("PracticeAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/set-normal")]
    public async Task<IActionResult> SetNormal(Guid id  , CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessPracticeAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetNormalPriorityPracticeAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("PracticeAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/set-high")]
    public async Task<IActionResult> SetAbsent(Guid id, CancellationToken cancellationToken)
    {
                if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessPracticeAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetHighPriorityPracticeAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }

    [HasPermission("PracticeAssignments", PermissionAction.Update)]
    [HttpPatch("{id:guid}/set-low")]
    public async Task<IActionResult> SetLate(Guid id, CancellationToken cancellationToken)
    {
                if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessPracticeAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetLowPriorityPracticeAssignmentCommand(id), cancellationToken);
        return Ok(result);
    }


    [HasPermission("PracticeAssignments", PermissionAction.Update)]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id,UpdatePracticeAssignmentCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
        {
            return BadRequest();
        }
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessPracticeAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditPracticeCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result =await _mediator.Send( command, cancellationToken);
        return Ok(result);
    }
}
public sealed record ReviewPracticeSubmissionRequest(PracticeSubmissionStatus Status, string? Feedback);
