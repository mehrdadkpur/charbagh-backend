using Charbagh.Domain.Entities.Education.EducationCatalog;
namespace Charbagh.Domain.Entities.Education.StudentEducation
{
    public sealed class PracticeAssignment : BaseEntity
    {
        public Guid LessonSessionId { get; private set; }

        public Guid BookItemId { get; private set; }

        public string? FromReference { get; private set; }

        public string? ToReference { get; private set; }

        public string? Instruction { get; private set; }

        public DateOnly? DueDate { get; private set; }

        public PracticePriority Priority { get; private set; }

        public string? SubmissionText { get; private set; }
        public string? AttachmentKey { get; private set; }
        public string? AttachmentOriginalName { get; private set; }
        public string? AttachmentContentType { get; private set; }
        public long? AttachmentSizeBytes { get; private set; }
        public DateTime? SubmittedAt { get; private set; }
        public PracticeSubmissionStatus SubmissionStatus { get; private set; } = PracticeSubmissionStatus.NotSubmitted;
        public string? TeacherFeedback { get; private set; }
        public DateTime? ReviewedAt { get; private set; }
        public Guid? ReviewedByUserId { get; private set; }

        // Navigation Properties

        public LessonSession LessonSession { get; private set; } = null!;

        public BookItem BookItem { get; private set; } = null!;

        private PracticeAssignment() { }

        private PracticeAssignment(
            Guid lessonSessionId,
            Guid bookItemId,
            string? fromReference,
            string? toReference,
            string? instruction,
            DateOnly? dueDate,
            PracticePriority priority
            )
        {
            LessonSessionId = lessonSessionId;
            BookItemId = bookItemId;
            FromReference = fromReference;
            ToReference = toReference;
            Instruction = instruction;
            DueDate = dueDate;
            Priority = priority;

        }

        public static PracticeAssignment Create(
            Guid lessonSessionId,
            Guid bookItemId,
            string? fromReference,
            string? toReference,
            string? instruction,
            DateOnly? dueDate,
            PracticePriority priority
            )
        {
            if (lessonSessionId == Guid.Empty)
                throw new ArgumentException("Lesson session is required.", nameof(lessonSessionId));


            if (bookItemId == Guid.Empty)
                throw new ArgumentException("Book Item is required.", nameof(bookItemId));

            if (!Enum.IsDefined(typeof(PracticePriority), priority))
                throw new ArgumentOutOfRangeException(nameof(priority), "Practice priority is invalid.");

            var practiceAssignment = new PracticeAssignment(
                lessonSessionId,
                bookItemId, 
                fromReference, 
                toReference, 
                instruction,
                dueDate,
                priority

                );
            practiceAssignment.MarkAsCreated();

            return practiceAssignment;
        }

        public void Update(
            Guid bookItemId,
            string? fromReference,
            string? toReference,
            string? instruction,
            DateOnly? dueDate
            )
        {
            if (bookItemId == Guid.Empty)
                throw new ArgumentException("Book Item is required.", nameof(bookItemId));

            BookItemId = bookItemId;
            FromReference = fromReference;
            ToReference = toReference;
            Instruction = instruction;
            DueDate = dueDate;

            MarkAsUpdated();
        }


        public string? Submit(
            string? submissionText,
            string? attachmentKey,
            string? attachmentOriginalName,
            string? attachmentContentType,
            long? attachmentSizeBytes)
        {
            if (SubmissionStatus == PracticeSubmissionStatus.Accepted)
                throw new InvalidOperationException("Accepted practice cannot be resubmitted.");

            if (string.IsNullOrWhiteSpace(submissionText) && string.IsNullOrWhiteSpace(attachmentKey))
                throw new ArgumentException("متن یا فایل اجرای تمرین الزامی است.");

            if (attachmentKey is not null && (string.IsNullOrWhiteSpace(attachmentOriginalName) ||
                string.IsNullOrWhiteSpace(attachmentContentType) || attachmentSizeBytes is null or <= 0))
                throw new ArgumentException("اطلاعات فایل ارسالی کامل نیست.");

            var previousAttachment = AttachmentKey;
            SubmissionText = string.IsNullOrWhiteSpace(submissionText) ? null : submissionText.Trim();
            AttachmentKey = attachmentKey;
            AttachmentOriginalName = attachmentOriginalName;
            AttachmentContentType = attachmentContentType;
            AttachmentSizeBytes = attachmentSizeBytes;
            SubmittedAt = DateTime.UtcNow;
            SubmissionStatus = PracticeSubmissionStatus.Submitted;
            TeacherFeedback = null;
            ReviewedAt = null;
            ReviewedByUserId = null;
            MarkAsUpdated();
            return previousAttachment;
        }

        public void Review(PracticeSubmissionStatus status, string? feedback, Guid reviewedByUserId)
        {
            if (SubmissionStatus != PracticeSubmissionStatus.Submitted &&
                SubmissionStatus != PracticeSubmissionStatus.NeedsRevision)
                throw new InvalidOperationException("Only submitted practice can be reviewed.");

            if (status != PracticeSubmissionStatus.NeedsRevision &&
                status != PracticeSubmissionStatus.Accepted)
                throw new ArgumentOutOfRangeException(nameof(status), "Review status is invalid.");

            if (reviewedByUserId == Guid.Empty)
                throw new ArgumentException("Reviewer is required.", nameof(reviewedByUserId));

            SubmissionStatus = status;
            TeacherFeedback = string.IsNullOrWhiteSpace(feedback) ? null : feedback.Trim();
            ReviewedAt = DateTime.UtcNow;
            ReviewedByUserId = reviewedByUserId;
            MarkAsUpdated();
        }

        public void SetNormalPracticePriority()
        {
            if (Priority == PracticePriority.Normal)
            {
                return;
            }
            Priority = PracticePriority.Normal;

            MarkAsUpdated();
        }

        public void SetLowPracticePriority()
        {
            if (Priority == PracticePriority.Low)
            {
                return;
            }
            Priority = PracticePriority.Low;

            MarkAsUpdated();
        }

        public void SetHighPracticePriority()
        {
            if (Priority == PracticePriority.High)
            {
                return;
            }
            Priority = PracticePriority.High;

            MarkAsUpdated();
        }
    }
}
