using Charbagh.Api.Authorization;
using Charbagh.Application.LessonContents.Create;
using Charbagh.Application.LessonContents.GetAll;
using Charbagh.Application.LessonContents.GetById;
using Charbagh.Application.LessonContents.GetByLessonSession;
using Charbagh.Application.LessonContents.SetTeaching;
using Charbagh.Application.LessonContents.SetPractice;
using Charbagh.Application.LessonContents.SetPerformance;
using Charbagh.Application.LessonContents.SetReview;
using Charbagh.Application.LessonContents.Update;
using Charbagh.Domain.Enums;
using Charbagh.Domain.Entities.Education.StudentEducation;
using Charbagh.Infrastructure.Persistence.Context;
using Charbagh.Application.Abstractions.Security;
using Microsoft.EntityFrameworkCore;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class LessonContentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly TeacherOwnershipGuard _ownershipGuard;
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;
    private const long MaxAttachmentFileSize = 25 * 1024 * 1024;

    public LessonContentsController(IMediator mediator, TeacherOwnershipGuard ownershipGuard,
        CharbaghDbContext context, ICurrentUser currentUser, IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _mediator = mediator;
        _ownershipGuard = ownershipGuard;
        _context = context;
        _currentUser = currentUser;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpPost]
    [HasPermission("LessonContents", PermissionAction.Create)]
    public async Task<IActionResult> Create(CreateLessonContentCommand command, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessSessionAsync(command.LessonSessionId, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditSessionCardexAsync(command.LessonSessionId, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
    }

    [HttpGet]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsTeacherContextAsync(User, cancellationToken) || await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        var result = await _mediator.Send(new GetAllLessonContentsQuery(), cancellationToken);
        var branchContentIds = await _ownershipGuard.GetBranchLessonContentIdsAsync(cancellationToken);
        return Ok(result.Where(x => branchContentIds.Contains(x.Id)).ToList());
    }

    [HttpGet("session/{lessonSessionId:guid}")]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetByLessonSession(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessSessionAsync(lessonSessionId, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetLessonContentsBySessionQuery(lessonSessionId), cancellationToken);
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        var result = await _mediator.Send(new GetLessonContentByIdQuery(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-teaching")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetTeaching(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetTeachingLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-practice")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetPractice(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPracticeLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-performance")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetPerformance(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetPerformanceLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPatch("{id:guid}/set-review")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> SetReview(Guid id, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(new SetReviewLessonContentTypeCommand(id), cancellationToken);
        return Ok(result);
    }

    [HttpPost("{id:guid}/attachments")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxAttachmentFileSize + 1024 * 1024)]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> UploadAttachment(Guid id, IFormFile? file, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken))
            return Conflict(new { message = "کارتکس جلسه بسته است؛ برای افزودن پیوست ابتدا آن را بازگشایی کنید." });
        if (!await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        if (file is null || file.Length == 0) return BadRequest(new { message = "یک فایل معتبر انتخاب کنید." });
        if (file.Length > MaxAttachmentFileSize) return BadRequest(new { message = "حداکثر حجم هر پیوست ۲۵ مگابایت است." });

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!IsAllowedAttachment(extension))
            return BadRequest(new { message = "فرمت مجاز: PDF، JPG، PNG، MP3، WAV و M4A." });
        if (!await HasValidAttachmentSignature(file, extension, cancellationToken))
            return BadRequest(new { message = "محتوای فایل با پسوند اعلام‌شده مطابقت ندارد." });

        var existingAttachmentCount = await _context.LessonContentAttachments.CountAsync(x => x.LessonContentId == id, cancellationToken);
        if (existingAttachmentCount >= 10) return Conflict(new { message = "برای هر محتوای آموزشی حداکثر ۱۰ پیوست می‌توانید ثبت کنید." });

        var storageKey = Guid.NewGuid().ToString("N") + extension;
        var originalName = Path.GetFileName(file.FileName);
        if (originalName.Length > 255) originalName = originalName[..255];
        var contentType = AttachmentContentType(extension);
        var directory = GetAttachmentStorageDirectory();
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, storageKey);

        try
        {
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await file.CopyToAsync(output, cancellationToken);

            var attachment = LessonContentAttachment.Create(id, storageKey, originalName,
                contentType, file.Length, _currentUser.UserId);
            _context.LessonContentAttachments.Add(attachment);
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { attachment.Id, attachment.OriginalFileName, attachment.ContentType,
                attachment.SizeBytes, attachment.UploadedAtUtc });
        }
        catch
        {
            TryDeleteAttachment(storageKey);
            throw;
        }
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}/file")]
    [HasPermission("LessonContents", PermissionAction.View)]
    public async Task<IActionResult> DownloadAttachment(Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        var attachment = await _context.LessonContentAttachments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == attachmentId && x.LessonContentId == id, cancellationToken);
        if (attachment is null) return NotFound();
        var path = Path.Combine(GetAttachmentStorageDirectory(), Path.GetFileName(attachment.StorageKey));
        if (!System.IO.File.Exists(path)) return NotFound();
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return File(stream, attachment.ContentType, attachment.OriginalFileName);
    }

    [HttpDelete("{id:guid}/attachments/{attachmentId:guid}")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> DeleteAttachment(Guid id, Guid attachmentId, CancellationToken cancellationToken)
    {
        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.IsActiveTeacherContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken))
            return Conflict(new { message = "کارتکس جلسه بسته است؛ برای حذف پیوست ابتدا آن را بازگشایی کنید." });

        var attachment = await _context.LessonContentAttachments
            .FirstOrDefaultAsync(x => x.Id == attachmentId && x.LessonContentId == id, cancellationToken);
        if (attachment is null) return NotFound();
        var key = attachment.StorageKey;
        _context.LessonContentAttachments.Remove(attachment);
        await _context.SaveChangesAsync(cancellationToken);
        TryDeleteAttachment(key);
        return NoContent();
    }

    private string GetAttachmentStorageDirectory()
    {
        var configured = _configuration["Storage:LessonContentAttachmentsPath"];
        return Path.IsPathRooted(configured ?? string.Empty)
            ? configured!
            : Path.Combine(_environment.ContentRootPath, configured ?? Path.Combine("App_Data", "lesson-content-attachments"));
    }

    private void TryDeleteAttachment(string key)
    {
        try
        {
            var path = Path.Combine(GetAttachmentStorageDirectory(), Path.GetFileName(key));
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch { /* Orphan cleanup can be retried operationally. */ }
    }

    private static bool IsAllowedAttachment(string extension) =>
        extension is ".pdf" or ".jpg" or ".jpeg" or ".png" or ".mp3" or ".wav" or ".m4a";

    private static string AttachmentContentType(string extension) => extension switch
    {
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".mp3" => "audio/mpeg",
        ".wav" => "audio/wav",
        ".m4a" => "audio/mp4",
        _ => "application/octet-stream"
    };

    private static async Task<bool> HasValidAttachmentSignature(IFormFile file, string extension, CancellationToken cancellationToken)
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

    [HttpPut("{id:guid}")]
    [HasPermission("LessonContents", PermissionAction.Update)]
    public async Task<IActionResult> Update(Guid id, UpdateLessonContentCommand command, CancellationToken cancellationToken)
    {
        if (id != command.Id)
            return BadRequest();

        if (await _ownershipGuard.IsSelfServiceContextAsync(User, cancellationToken)) return Forbid();
        if (!await _ownershipGuard.CanAccessLessonContentAsync(id, User, cancellationToken)) return NotFound();
        if (!await _ownershipGuard.CanEditLessonContentCardexAsync(id, cancellationToken)) return Conflict(new { message = "کارتکس جلسه بسته است؛ برای ویرایش ابتدا آن را بازگشایی کنید." });
        var result = await _mediator.Send(command, cancellationToken);
        return Ok(result);
    }
}
