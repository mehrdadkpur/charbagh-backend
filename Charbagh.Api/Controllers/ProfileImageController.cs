using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SkiaSharp;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/profile/me/image")]
[Authorize]
public sealed class ProfileImageController : ControllerBase
{
    private const long MaxFileSize = 5 * 1024 * 1024;
    private const int MaxDimension = 8192;
    private const long MaxPixels = 16_000_000;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IWebHostEnvironment _environment;

    public ProfileImageController(
        IUserRepository users,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IWebHostEnvironment environment)
    {
        _users = users;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _environment = environment;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxFileSize + 64 * 1024)]
    public async Task<IActionResult> Upload(
         IFormFile file,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { message = "لطفاً یک تصویر انتخاب کنید." });

        if (file.Length > MaxFileSize)
            return BadRequest(new { message = "حجم تصویر نباید بیشتر از ۵ مگابایت باشد." });

        var user = await _users.GetByIdAsync(_currentUser.UserId, cancellationToken);
        if (user is null)
            return NotFound(new { message = "حساب کاربری پیدا نشد." });

        await using var input = new MemoryStream();
        await file.CopyToAsync(input, cancellationToken);
        if (input.Length == 0 || input.Length > MaxFileSize)
            return BadRequest(new { message = "فایل تصویر معتبر نیست یا حجم آن بیش از حد مجاز است." });

        var bytes = input.ToArray();
        if (!HasAllowedSignature(bytes))
            return BadRequest(new { message = "فقط تصاویر واقعی JPEG، PNG و WebP پذیرفته می‌شوند." });

        var normalizedImage = NormalizeImage(bytes);
        if (normalizedImage is null)
            return BadRequest(new { message = "محتوای تصویر معتبر نیست یا قابل پردازش نیست." });

        var uploadDirectory = Path.Combine(
            _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot"),
            "uploads", "images", "profiles");
        Directory.CreateDirectory(uploadDirectory);

        var fileName = $"{Guid.NewGuid():N}.webp";
        var finalPath = Path.Combine(uploadDirectory, fileName);
        var temporaryPath = Path.Combine(uploadDirectory, $"{Guid.NewGuid():N}.tmp");
        var previousUrl = user.ProfileImageUrl;
        var imageUrl = $"/uploads/images/profiles/{fileName}";

        try
        {
            await System.IO.File.WriteAllBytesAsync(temporaryPath, normalizedImage, cancellationToken);
            System.IO.File.Move(temporaryPath, finalPath);
            user.SetProfileImageUrl(imageUrl);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (System.IO.File.Exists(temporaryPath))
                System.IO.File.Delete(temporaryPath);
            if (System.IO.File.Exists(finalPath))
                System.IO.File.Delete(finalPath);
            throw;
        }

        DeleteManagedPreviousImage(previousUrl, uploadDirectory);
        return Ok(new { profileImageUrl = imageUrl });
    }

    [HttpDelete]
    public async Task<IActionResult> Delete(CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            return Unauthorized();

        var user = await _users.GetByIdAsync(_currentUser.UserId, cancellationToken);
        if (user is null)
            return NotFound(new { message = "حساب کاربری پیدا نشد." });

        var previousUrl = user.ProfileImageUrl;
        user.SetProfileImageUrl(null);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var uploadDirectory = Path.Combine(
            _environment.WebRootPath ?? Path.Combine(_environment.ContentRootPath, "wwwroot"),
            "uploads", "images", "profiles");
        DeleteManagedPreviousImage(previousUrl, uploadDirectory);
        return NoContent();
    }

    private static byte[]? NormalizeImage(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var codec = SKCodec.Create(stream);
            if (codec is null)
                return null;

            var sourceInfo = codec.Info;
            if (sourceInfo.Width <= 0 || sourceInfo.Height <= 0 ||
                sourceInfo.Width > MaxDimension || sourceInfo.Height > MaxDimension ||
                (long)sourceInfo.Width * sourceInfo.Height > MaxPixels)
                return null;

            using var bitmap = SKBitmap.Decode(codec);
            if (bitmap is null)
                return null;

            var side = Math.Min(bitmap.Width, bitmap.Height);
            var left = (bitmap.Width - side) / 2;
            var top = (bitmap.Height - side) / 2;
            var source = new SKRect(left, top, left + side, top + side);
            var destination = new SKRect(0, 0, 512, 512);
            var outputInfo = new SKImageInfo(512, 512, SKColorType.Rgba8888, SKAlphaType.Premul);

            using var surface = SKSurface.Create(outputInfo);
            if (surface is null)
                return null;

            surface.Canvas.Clear(SKColors.Transparent);
            var sampling = new SKSamplingOptions(
                new SKCubicResampler(1f / 3f, 1f / 3f));

            using var paint = new SKPaint
            {
                IsAntialias = true
            };
            surface.Canvas.DrawBitmap(bitmap, source, destination, sampling, paint);

            using var image = surface.Snapshot();
            using var encoded = image.Encode(SKEncodedImageFormat.Webp, 82);
            if (encoded is null)
                return null;

            using var output = new MemoryStream();
            encoded.SaveTo(output);
            return output.ToArray();
        }
        catch 
        {
            return null;
        }
    }

    private static bool HasAllowedSignature(byte[] bytes)
    {
        if (bytes.Length >= 3 &&
            bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return true;

        if (bytes.Length >= 8 &&
            bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E &&
            bytes[3] == 0x47 && bytes[4] == 0x0D && bytes[5] == 0x0A &&
            bytes[6] == 0x1A && bytes[7] == 0x0A)
            return true;

        return bytes.Length >= 12 &&
            bytes[0] == (byte)'R' && bytes[1] == (byte)'I' &&
            bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
            bytes[8] == (byte)'W' && bytes[9] == (byte)'E' &&
            bytes[10] == (byte)'B' && bytes[11] == (byte)'P';
    }

    private static void DeleteManagedPreviousImage(string? imageUrl, string uploadDirectory)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            return;

        var imagePath = Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            ? uri.AbsolutePath
            : imageUrl;

        const string prefix = "/uploads/images/profiles/";
        if (!imagePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return;

        var fileName = Path.GetFileName(imagePath);
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(fileName), "N", out _) ||
            !string.Equals(Path.GetExtension(fileName), ".webp", StringComparison.OrdinalIgnoreCase))
            return;

        var root = Path.GetFullPath(uploadDirectory) + Path.DirectorySeparatorChar;
        var candidate = Path.GetFullPath(Path.Combine(uploadDirectory, fileName));
        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return;

        if (System.IO.File.Exists(candidate))
            System.IO.File.Delete(candidate);
    }
}
