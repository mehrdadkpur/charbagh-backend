using Charbagh.Domain.Entities.Identity;

namespace Charbagh.Domain.Entities.Education.StudentEducation;

public sealed class LessonContentAttachment : BaseEntity
{
    public Guid LessonContentId { get; private set; }
    public string StorageKey { get; private set; } = string.Empty;
    public string OriginalFileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = "application/octet-stream";
    public long SizeBytes { get; private set; }
    public Guid UploadedByUserId { get; private set; }
    public DateTime UploadedAtUtc { get; private set; }

    public LessonContent LessonContent { get; private set; } = null!;
    public User UploadedByUser { get; private set; } = null!;

    private LessonContentAttachment() { }

    private LessonContentAttachment(Guid lessonContentId, string storageKey, string originalFileName,
        string contentType, long sizeBytes, Guid uploadedByUserId)
    {
        LessonContentId = lessonContentId;
        StorageKey = storageKey;
        OriginalFileName = originalFileName;
        ContentType = contentType;
        SizeBytes = sizeBytes;
        UploadedByUserId = uploadedByUserId;
        UploadedAtUtc = DateTime.UtcNow;
    }

    public static LessonContentAttachment Create(Guid lessonContentId, string storageKey,
        string originalFileName, string contentType, long sizeBytes, Guid uploadedByUserId)
    {
        if (lessonContentId == Guid.Empty || uploadedByUserId == Guid.Empty)
            throw new ArgumentException("محتوای درس و بارگذاری‌کننده الزامی هستند.");
        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Length > 180)
            throw new ArgumentException("شناسه ذخیره‌سازی فایل معتبر نیست.", nameof(storageKey));
        if (string.IsNullOrWhiteSpace(originalFileName) || originalFileName.Length > 255)
            throw new ArgumentException("نام فایل معتبر نیست.", nameof(originalFileName));
        if (string.IsNullOrWhiteSpace(contentType) || contentType.Length > 120)
            throw new ArgumentException("نوع فایل معتبر نیست.", nameof(contentType));
        if (sizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(sizeBytes));

        var attachment = new LessonContentAttachment(lessonContentId, storageKey, originalFileName,
            contentType, sizeBytes, uploadedByUserId);
        attachment.MarkAsCreated();
        return attachment;
    }
}
