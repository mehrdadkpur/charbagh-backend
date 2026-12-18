using Charbagh.Api.Authorization;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Enums;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class DashboardController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;
    private readonly IPermissionChecker _permissionChecker;

    public DashboardController(
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch,
        IPermissionChecker permissionChecker)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
        _permissionChecker = permissionChecker;
    }

    [HttpGet("stats")]
    public async Task<IActionResult> GetStats(
        [FromServices] MediatR.ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new Charbagh.Application.Dashboard.GetStats.GetDashboardStatsQuery(),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("education-overview")]
    public async Task<IActionResult> GetEducationOverview(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch)
            return BadRequest(new { message = "ابتدا شعبه فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId;

        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var canViewRequests = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "EnrollmentRequests",
            PermissionAction.View, cancellationToken, roleId);
        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);
        var canViewSessions = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonSessions",
            PermissionAction.View, cancellationToken, roleId);
        var canViewAttendance = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "Attendance",
            PermissionAction.View, cancellationToken, roleId);

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);

        var branchStudentFilter = _context.Students.Where(student =>
            student.User.UserBranches.Any(userBranch =>
                userBranch.BranchId == branchId && userBranch.IsActive));

        var assignments = _context.LessonAssignments.AsNoTracking().AsQueryable();
        if (isTeacher)
            assignments = assignments.Where(x => x.Teacher.UserId == _currentUser.UserId &&
                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else if (isStudent)
            assignments = assignments.Where(x => x.Student.UserId == _currentUser.UserId &&
                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else
            assignments = assignments.Where(x => branchStudentFilter.Any(s => s.Id == x.StudentId));

        var activeAssignments = canViewAssignments
            ? await assignments.CountAsync(x => x.Status == LessonAssignmentStatus.Active, cancellationToken)
            : 0;

        var requests = _context.EnrollmentRequests.AsNoTracking().AsQueryable();
        if (isStudent)
            requests = requests.Where(x => x.Student.UserId == _currentUser.UserId &&
                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else if (isTeacher)
            requests = requests.Where(x => x.Teacher != null && x.Teacher.UserId == _currentUser.UserId &&
                branchStudentFilter.Any(s => s.Id == x.StudentId));
        else
            requests = requests.Where(x => branchStudentFilter.Any(s => s.Id == x.StudentId));

        var pendingRequests = canViewRequests
            ? await requests.CountAsync(
                x => x.Status == EnrollmentRequestStatus.Pending ||
                     x.Status == EnrollmentRequestStatus.Reviewing ||
                     x.Status == EnrollmentRequestStatus.NeedsRevision,
                cancellationToken)
            : 0;

        var sessions = _context.LessonSessions
            .AsNoTracking()
            .Where(x => assignments.Any(a => a.Id == x.LessonAssignmentId));

        var today = (date ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToDateTime(TimeOnly.MinValue);
        var tomorrow = today.AddDays(1);
        var todaySessions = canViewSessions
            ? await sessions.CountAsync(x => x.SessionDate >= today && x.SessionDate < tomorrow &&
                x.Status == LessonSessionStatus.Scheduled, cancellationToken)
            : 0;

        var attendanceToRecord = canViewAttendance
            ? await sessions.CountAsync(x => x.SessionDate.Date == today &&
                x.Status == LessonSessionStatus.Scheduled && x.Attendance == null,
                cancellationToken)
            : 0;

        var upcomingSessions = canViewSessions
            ? await sessions
                .Where(x => x.SessionDate >= today &&
                    x.Status == LessonSessionStatus.Scheduled)
                .OrderBy(x => x.SessionDate)
                .ThenBy(x => x.StartTime)
                .Take(6)
                .Select(x => new
                {
                    x.Id,
                    x.SessionDate,
                    x.StartTime,
                    x.EndTime,
                    StudentName = x.LessonAssignment.Student.User.FirstName + " " +
                                  x.LessonAssignment.Student.User.LastName,
                    TeacherName = x.LessonAssignment.Teacher.User.FirstName + " " +
                                  x.LessonAssignment.Teacher.User.LastName,
                    InstrumentName = x.LessonAssignment.Instrument.Name
                })
                .ToListAsync(cancellationToken)
            : [];

        return Ok(new
        {
            PendingEnrollmentRequests = pendingRequests,
            ActiveLessonAssignments = activeAssignments,
            TodayScheduledSessions = todaySessions,
            AttendanceToRecord = attendanceToRecord,
            CanViewEnrollmentRequests = canViewRequests,
            CanViewLessonAssignments = canViewAssignments,
            CanViewLessonSessions = canViewSessions,
            CanViewAttendance = canViewAttendance,
            UpcomingSessions = upcomingSessions
        });
    }

    [HttpGet("teacher-performance")]
    public async Task<IActionResult> GetTeacherPerformance(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId.Value;
        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);
        if (isStudent)
            return Forbid();

        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);

        if (!isTeacher && !canViewAssignments)
            return Forbid();

        var query = _context.LessonAssignments
            .AsNoTracking()
            .Where(x =>
                x.Student.User.UserBranches.Any(ub => ub.BranchId == branchId && ub.IsActive) &&
                x.Teacher.User.UserBranches.Any(ub => ub.BranchId == branchId && ub.IsActive));

        if (isTeacher)
            query = query.Where(x => x.Teacher.UserId == _currentUser.UserId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                (x.Teacher.User.FirstName + " " + x.Teacher.User.LastName).Contains(term) ||
                x.Instrument.Name.Contains(term));
        }

        var assignments = await query
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.Instrument)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Attendance)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Evaluation)
            .Include(x => x.LessonSessions).ThenInclude(x => x.PracticeAssignments)
            .ToListAsync(cancellationToken);

        var teachers = assignments
            .GroupBy(x => new
            {
                x.TeacherId,
                TeacherName = (x.Teacher.User.FirstName + " " + x.Teacher.User.LastName).Trim()
            })
            .Select(group =>
            {
                var teacherAssignments = group.ToList();
                var sessions = teacherAssignments.SelectMany(x => x.LessonSessions).ToList();
                var attendance = sessions.Where(x => x.Attendance is not null).Select(x => x.Attendance!).ToList();
                var evaluations = sessions.Where(x => x.Evaluation is not null).Select(x => x.Evaluation!).ToList();
                var scores = evaluations.Where(x => x.Score.HasValue).Select(x => x.Score!.Value).ToList();
                var practices = sessions.SelectMany(x => x.PracticeAssignments).ToList();
                var completed = sessions.Count(x => (int)x.Status == 2);
                var studentAbsent = sessions.Count(x => (int)x.Status == 4);
                var teacherAbsent = sessions.Count(x => (int)x.Status == 5);
                var present = attendance.Count(x => (int)x.Status == 1);
                var late = attendance.Count(x => (int)x.Status == 3);
                var accepted = practices.Count(x => (int)x.SubmissionStatus == 4);
                var needsRevision = practices.Count(x => (int)x.SubmissionStatus == 3);
                var pendingReview = practices.Count(x => (int)x.SubmissionStatus == 2);

                return new
                {
                    TeacherId = group.Key.TeacherId,
                    group.Key.TeacherName,
                    AssignmentCount = teacherAssignments.Count,
                    ActiveAssignmentCount = teacherAssignments.Count(x => x.Status == LessonAssignmentStatus.Active),
                    CompletedAssignmentCount = teacherAssignments.Count(x => x.Status == LessonAssignmentStatus.Completed),
                    TotalSessions = sessions.Count,
                    CompletedSessions = completed,
                    StudentAbsentSessions = studentAbsent,
                    TeacherAbsentSessions = teacherAbsent,
                    AttendanceRecorded = attendance.Count,
                    PresentSessions = present,
                    LateSessions = late,
                    AttendanceRate = attendance.Count == 0 ? (double?)null :
                        Math.Round((double)(present + late) / attendance.Count * 100, 1),
                    EvaluationCount = evaluations.Count,
                    ScoredEvaluationCount = scores.Count,
                    AverageScore = scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1),
                    PracticeCount = practices.Count,
                    SubmittedPractices = practices.Count(x => (int)x.SubmissionStatus != 1),
                    AcceptedPractices = accepted,
                    NeedsRevisionPractices = needsRevision,
                    PendingPracticeReviews = pendingReview,
                    ReviewedPractices = accepted + needsRevision,
                    Instruments = teacherAssignments.Select(x => x.Instrument.Name).Distinct().OrderBy(x => x).ToList()
                };
            })
            .OrderByDescending(x => x.AssignmentCount)
            .ThenBy(x => x.TeacherName)
            .ToList();

        var allSessions = assignments.SelectMany(x => x.LessonSessions).ToList();
        var allPractices = allSessions.SelectMany(x => x.PracticeAssignments).ToList();
        var allAttendance = allSessions.Where(x => x.Attendance is not null).Select(x => x.Attendance!).ToList();
        var allScores = allSessions.Where(x => x.Evaluation?.Score.HasValue == true)
            .Select(x => x.Evaluation!.Score!.Value).ToList();

        return Ok(new
        {
            Summary = new
            {
                TeacherCount = teachers.Count,
                AssignmentCount = assignments.Count,
                ActiveAssignmentCount = assignments.Count(x => x.Status == LessonAssignmentStatus.Active),
                TotalSessions = allSessions.Count,
                CompletedSessions = allSessions.Count(x => (int)x.Status == 2),
                AverageScore = allScores.Count == 0 ? (double?)null : Math.Round(allScores.Average(), 1),
                AttendanceRate = allAttendance.Count == 0 ? (double?)null :
                    Math.Round((double)allAttendance.Count(x => (int)x.Status == 1 || (int)x.Status == 3) /
                        allAttendance.Count * 100, 1),
                PendingPracticeReviews = allPractices.Count(x => (int)x.SubmissionStatus == 2),
                NeedsRevisionPractices = allPractices.Count(x => (int)x.SubmissionStatus == 3)
            },
            Teachers = teachers
        });
    }

    [HttpGet("education-finance-report")]
    public async Task<IActionResult> GetEducationFinanceReport(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId.Value;
        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);
        if (isStudent)
            return Forbid();

        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);
        // Teachers may see their own teaching metrics, but student account balances remain restricted to finance-authorized staff.
        var canViewInvoices = !isTeacher && await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "Invoices",
            PermissionAction.View, cancellationToken, roleId);

        if (!isTeacher && (!canViewAssignments || !canViewInvoices))
            return Forbid();

        var assignmentQuery = _context.LessonAssignments
            .AsNoTracking()
            .Where(x =>
                x.Student.User.UserBranches.Any(ub => ub.BranchId == branchId && ub.IsActive) &&
                x.Teacher.User.UserBranches.Any(ub => ub.BranchId == branchId && ub.IsActive));

        if (isTeacher)
            assignmentQuery = assignmentQuery.Where(x => x.Teacher.UserId == _currentUser.UserId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            assignmentQuery = assignmentQuery.Where(x =>
                (x.Student.User.FirstName + " " + x.Student.User.LastName).Contains(term) ||
                (x.Teacher.User.FirstName + " " + x.Teacher.User.LastName).Contains(term) ||
                x.Instrument.Name.Contains(term));
        }

        var assignments = await assignmentQuery
            .Include(x => x.Student).ThenInclude(x => x.User)
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.Instrument)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Attendance)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Evaluation)
            .Include(x => x.LessonSessions).ThenInclude(x => x.PracticeAssignments)
            .ToListAsync(cancellationToken);

        var studentIds = assignments.Select(x => x.StudentId).Distinct().ToList();
        var invoices = canViewInvoices && studentIds.Count > 0
            ? await _context.Invoices.AsNoTracking()
                .Where(x => studentIds.Contains(x.StudentId) &&
                            x.Status != InvoiceStatus.Draft &&
                            x.Status != InvoiceStatus.Cancelled)
                .Include(x => x.Items)
                .Include(x => x.Payments).ThenInclude(x => x.Transactions)
                .ToListAsync(cancellationToken)
            : new List<Charbagh.Domain.Entities.Finance.Invoice>();

        var sessionAssignmentMap = assignments
            .SelectMany(a => a.LessonSessions.Select(s => new { s.Id, AssignmentId = a.Id }))
            .ToDictionary(x => x.Id, x => x.AssignmentId);

        var invoiceAllocations = new Dictionary<Guid, (decimal invoiced, decimal paid, decimal outstanding)>();
        foreach (var invoice in invoices)
        {
            var assignmentIds = new HashSet<Guid>();
            if (!string.IsNullOrWhiteSpace(invoice.Description))
            {
                const string initialMarker = "CB-INITIAL-ASSIGNMENT:";
                var initialMarkerIndex = invoice.Description.IndexOf(initialMarker, StringComparison.Ordinal);
                if (initialMarkerIndex >= 0)
                {
                    var initialPayload = invoice.Description[(initialMarkerIndex + initialMarker.Length)..].Trim();
                    if (Guid.TryParse(initialPayload, out var initialAssignmentId) && assignments.Any(a => a.Id == initialAssignmentId))
                        assignmentIds.Add(initialAssignmentId);
                }

                foreach (var markerText in new[] { "CB-SESSIONS:", "CB-SESSION:" })
                {
                    var markerIndex = invoice.Description.IndexOf(markerText, StringComparison.Ordinal);
                    if (markerIndex < 0) continue;
                    var payload = invoice.Description[(markerIndex + markerText.Length)..];
                    var ids = payload.Split(new[] { ',', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var rawId in ids)
                    {
                        var token = rawId.Trim().TrimEnd(';');
                        if (Guid.TryParse(token, out var sessionId) &&
                            sessionAssignmentMap.TryGetValue(sessionId, out var assignmentId))
                            assignmentIds.Add(assignmentId);
                    }
                }
            }

            // Only session-linked invoices can be attributed to a teacher/assignment.
            // General student invoices remain in the student account totals and are not guessed onto a teacher.
            if (assignmentIds.Count == 0) continue;

            var share = 1m / assignmentIds.Count;
            foreach (var assignmentId in assignmentIds)
            {
                var current = invoiceAllocations.GetValueOrDefault(assignmentId);
                invoiceAllocations[assignmentId] = (
                    current.invoiced + invoice.TotalAmount * share,
                    current.paid + invoice.PaidAmount * share,
                    current.outstanding + invoice.RemainingAmount * share);
            }
        }

        var assignmentRows = assignments.Select(assignment =>
        {
            var sessions = assignment.LessonSessions.ToList();
            var attendance = sessions.Where(x => x.Attendance is not null).Select(x => x.Attendance!).ToList();
            var scores = sessions.Where(x => x.Evaluation?.Score.HasValue == true)
                .Select(x => x.Evaluation!.Score!.Value).ToList();
            var practices = sessions.SelectMany(x => x.PracticeAssignments).ToList();
            var financial = invoiceAllocations.GetValueOrDefault(assignment.Id);

            return new
            {
                AssignmentId = assignment.Id,
                StudentId = assignment.StudentId,
                StudentName = (assignment.Student.User.FirstName + " " + assignment.Student.User.LastName).Trim(),
                TeacherId = assignment.TeacherId,
                TeacherName = (assignment.Teacher.User.FirstName + " " + assignment.Teacher.User.LastName).Trim(),
                InstrumentName = assignment.Instrument.Name,
                AssignmentStatus = (int)assignment.Status,
                PaymentPlan = (int)assignment.PaymentPlan,
                SessionFee = assignment.SessionFee,
                TotalSessions = sessions.Count,
                CompletedSessions = sessions.Count(x => x.Status == LessonSessionStatus.Completed),
                StudentAbsentSessions = sessions.Count(x => x.Status == LessonSessionStatus.StudentAbsent),
                TeacherAbsentSessions = sessions.Count(x => x.Status == LessonSessionStatus.TeacherAbsent),
                AttendanceRecorded = attendance.Count,
                PresentOrLate = attendance.Count(x => (int)x.Status == 1 || (int)x.Status == 3),
                AverageScore = scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1),
                EvaluationCount = scores.Count,
                PracticeCount = practices.Count,
                AcceptedPractices = practices.Count(x => (int)x.SubmissionStatus == 4),
                PendingPracticeReviews = practices.Count(x => (int)x.SubmissionStatus == 2),
                InvoicedAmount = canViewInvoices ? financial.invoiced : (decimal?)null,
                PaidAmount = canViewInvoices ? financial.paid : (decimal?)null,
                OutstandingAmount = canViewInvoices ? financial.outstanding : (decimal?)null
            };
        }).ToList();

        var students = assignmentRows
            .GroupBy(x => new { x.StudentId, x.StudentName })
            .Select(group =>
            {
                var rows = group.ToList();
                var studentInvoices = canViewInvoices
                    ? invoices.Where(x => x.StudentId == group.Key.StudentId).ToList()
                    : new List<Charbagh.Domain.Entities.Finance.Invoice>();
                var confirmed = studentInvoices.Where(x =>
                    x.Status == InvoiceStatus.Unpaid ||
                    x.Status == InvoiceStatus.PartiallyPaid ||
                    x.Status == InvoiceStatus.Paid).ToList();

                return new
                {
                    group.Key.StudentId,
                    group.Key.StudentName,
                    AssignmentCount = rows.Count,
                    TotalSessions = rows.Sum(x => x.TotalSessions),
                    CompletedSessions = rows.Sum(x => x.CompletedSessions),
                    AttendanceRecorded = rows.Sum(x => x.AttendanceRecorded),
                    PresentOrLate = rows.Sum(x => x.PresentOrLate),
                    AverageScore = rows.Any(x => x.AverageScore.HasValue)
                        ? rows.Where(x => x.AverageScore.HasValue).Average(x => x.AverageScore!.Value)
                        : (double?)null,
                    EvaluationCount = rows.Sum(x => x.EvaluationCount),
                    PracticeCount = rows.Sum(x => x.PracticeCount),
                    AcceptedPractices = rows.Sum(x => x.AcceptedPractices),
                    InvoicedAmount = canViewInvoices ? confirmed.Sum(x => x.TotalAmount) : (decimal?)null,
                    PaidAmount = canViewInvoices ? confirmed.Sum(x => x.PaidAmount) : (decimal?)null,
                    OutstandingAmount = canViewInvoices ? confirmed.Sum(x => x.RemainingAmount) : (decimal?)null,
                    PendingReceiptAmount = canViewInvoices
                        ? confirmed.SelectMany(x => x.Payments).SelectMany(x => x.Transactions)
                            .Where(x => x.Type == TransactionType.PaymentReceived && x.Status == TransactionStatus.Pending)
                            .Sum(x => x.Amount)
                        : (decimal?)null,
                    Teachers = rows.Select(x => x.TeacherName).Distinct().OrderBy(x => x).ToList(),
                    Assignments = rows
                };
            })
            .OrderBy(x => x.StudentName)
            .ToList();

        var teacherGroups = assignmentRows
            .GroupBy(x => new { x.TeacherId, x.TeacherName })
            .Select(group =>
            {
                var rows = group.ToList();
                return new
                {
                    group.Key.TeacherId,
                    group.Key.TeacherName,
                    StudentCount = rows.Select(x => x.StudentId).Distinct().Count(),
                    AssignmentCount = rows.Count,
                    TotalSessions = rows.Sum(x => x.TotalSessions),
                    CompletedSessions = rows.Sum(x => x.CompletedSessions),
                    AverageScore = rows.Any(x => x.AverageScore.HasValue)
                        ? rows.Where(x => x.AverageScore.HasValue).Average(x => x.AverageScore!.Value)
                        : (double?)null,
                    EvaluationCount = rows.Sum(x => x.EvaluationCount),
                    InvoicedAmount = canViewInvoices ? rows.Sum(x => x.InvoicedAmount ?? 0m) : (decimal?)null,
                    PaidAmount = canViewInvoices ? rows.Sum(x => x.PaidAmount ?? 0m) : (decimal?)null,
                    OutstandingAmount = canViewInvoices ? rows.Sum(x => x.OutstandingAmount ?? 0m) : (decimal?)null,
                    Assignments = rows
                };
            })
            .OrderBy(x => x.TeacherName)
            .ToList();

        var allConfirmedInvoices = invoices.Where(x =>
            x.Status == InvoiceStatus.Unpaid ||
            x.Status == InvoiceStatus.PartiallyPaid ||
            x.Status == InvoiceStatus.Paid).ToList();

        return Ok(new
        {
            CanViewFinance = canViewInvoices,
            Summary = new
            {
                StudentCount = students.Count,
                TeacherCount = teacherGroups.Count,
                AssignmentCount = assignmentRows.Count,
                TotalSessions = assignmentRows.Sum(x => x.TotalSessions),
                CompletedSessions = assignmentRows.Sum(x => x.CompletedSessions),
                InvoicedAmount = canViewInvoices ? allConfirmedInvoices.Sum(x => x.TotalAmount) : (decimal?)null,
                PaidAmount = canViewInvoices ? allConfirmedInvoices.Sum(x => x.PaidAmount) : (decimal?)null,
                OutstandingAmount = canViewInvoices ? allConfirmedInvoices.Sum(x => x.RemainingAmount) : (decimal?)null,
                PendingReceiptAmount = canViewInvoices
                    ? allConfirmedInvoices.SelectMany(x => x.Payments).SelectMany(x => x.Transactions)
                        .Where(x => x.Type == TransactionType.PaymentReceived && x.Status == TransactionStatus.Pending)
                        .Sum(x => x.Amount)
                    : (decimal?)null
            },
            Students = students,
            Teachers = teacherGroups
        });
    }

    [HttpGet("student-progress")]
    public async Task<IActionResult> GetStudentProgress(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId.Value;
        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);
        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);

        if (!isTeacher && !isStudent && !canViewAssignments)
            return Forbid();

        var query = _context.LessonAssignments
            .AsNoTracking()
            .Where(x => x.Student.User.UserBranches.Any(ub =>
                ub.BranchId == branchId && ub.IsActive));

        if (isTeacher)
            query = query.Where(x => x.Teacher.UserId == _currentUser.UserId);
        else if (isStudent)
            query = query.Where(x => x.Student.UserId == _currentUser.UserId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                (x.Student.User.FirstName + " " + x.Student.User.LastName).Contains(term) ||
                x.Instrument.Name.Contains(term) ||
                x.Teacher.User.FirstName.Contains(term) ||
                x.Teacher.User.LastName.Contains(term));
        }

        var assignments = await query
            .Include(x => x.Student).ThenInclude(x => x.User)
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.Instrument)
            .Include(x => x.Book)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Attendance)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Evaluation)
            .Include(x => x.LessonSessions).ThenInclude(x => x.PracticeAssignments)
            .OrderByDescending(x => x.Status == LessonAssignmentStatus.Active)
            .ThenByDescending(x => x.StartDate)
            .Take(250)
            .ToListAsync(cancellationToken);

        var result = assignments.Select(assignment =>
        {
            var sessions = assignment.LessonSessions
                .OrderBy(x => x.SessionDate)
                .ToList();
            var completedSessions = sessions.Where(x => x.Status == LessonSessionStatus.Completed).ToList();
            var evaluated = sessions.Where(x => x.Evaluation is not null).ToList();
            var scores = evaluated.Where(x => x.Evaluation!.Score.HasValue)
                .Select(x => x.Evaluation!.Score!.Value).ToList();
            var practices = sessions.SelectMany(x => x.PracticeAssignments).ToList();

            return new
            {
                AssignmentId = assignment.Id,
                StudentId = assignment.StudentId,
                StudentName = (assignment.Student.User.FirstName + " " + assignment.Student.User.LastName).Trim(),
                TeacherName = (assignment.Teacher.User.FirstName + " " + assignment.Teacher.User.LastName).Trim(),
                InstrumentName = assignment.Instrument.Name,
                BookTitle = assignment.Book.Title,
                AssignmentStatus = (int)assignment.Status,
                assignment.StartDate,
                assignment.EndDate,
                TotalSessions = sessions.Count,
                CompletedSessions = completedSessions.Count,
                ScheduledSessions = sessions.Count(x => x.Status == LessonSessionStatus.Scheduled),
                StudentAbsentSessions = sessions.Count(x => x.Status == LessonSessionStatus.StudentAbsent),
                TeacherAbsentSessions = sessions.Count(x => x.Status == LessonSessionStatus.TeacherAbsent),
                AttendanceRecorded = sessions.Count(x => x.Attendance is not null),
                PresentSessions = sessions.Count(x => x.Attendance is not null &&
                    (int)x.Attendance.Status == 1),
                LateSessions = sessions.Count(x => x.Attendance is not null &&
                    (int)x.Attendance.Status == 3),
                AverageScore = scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1),
                EvaluatedSessions = evaluated.Count,
                PracticeCount = practices.Count,
                SubmittedPractices = practices.Count(x => (int)x.SubmissionStatus != 1),
                AcceptedPractices = practices.Count(x => (int)x.SubmissionStatus == 4),
                PendingPracticeReviews = practices.Count(x => (int)x.SubmissionStatus == 2),
                RecentEvaluations = evaluated
                    .OrderByDescending(x => x.Evaluation!.EvaluatedAt)
                    .Take(8)
                    .Select(x => new
                    {
                        x.Id,
                        x.SessionDate,
                        Score = x.Evaluation!.Score,
                        PracticeStatus = (int)x.Evaluation.PracticeStatus,
                        x.Evaluation.Strengths,
                        x.Evaluation.Weaknesses,
                        x.Evaluation.TeacherComment,
                        x.Evaluation.EvaluatedAt
                    })
                    .ToList()
            };
        }).ToList();

        return Ok(result);
    }


    [HttpGet("student-progress/{assignmentId:guid}")]
    public async Task<IActionResult> GetStudentProgressDetail(
        Guid assignmentId,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            return Unauthorized();

        if (!_currentBranch.HasBranch || _currentUser.UserBranchRoleId is null)
            return BadRequest(new { message = "ابتدا شعبه و نقش فعال را انتخاب کنید." });

        var branchId = _currentBranch.BranchId;
        var roleId = _currentUser.UserBranchRoleId.Value;
        var roleName = await _context.UserBranchRoles
            .AsNoTracking()
            .Where(x => x.Id == roleId && x.UserBranch.UserId == _currentUser.UserId &&
                        x.UserBranch.BranchId == branchId && x.IsActive &&
                        x.UserBranch.IsActive && x.Role.IsActive)
            .Select(x => x.Role.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (roleName is null)
            return Forbid();

        var isTeacher = string.Equals(roleName, "Teacher", StringComparison.OrdinalIgnoreCase);
        var isStudent = string.Equals(roleName, "Student", StringComparison.OrdinalIgnoreCase);
        var canViewAssignments = await _permissionChecker.HasPermissionAsync(
            _currentUser.UserId, branchId, "LessonAssignments",
            PermissionAction.View, cancellationToken, roleId);

        if (!isTeacher && !isStudent && !canViewAssignments)
            return Forbid();

        var query = _context.LessonAssignments
            .AsNoTracking()
            .Where(x => x.Id == assignmentId &&
                x.Student.User.UserBranches.Any(ub => ub.BranchId == branchId && ub.IsActive));

        if (isTeacher)
            query = query.Where(x => x.Teacher.UserId == _currentUser.UserId);
        else if (isStudent)
            query = query.Where(x => x.Student.UserId == _currentUser.UserId);

        var assignment = await query
            .Include(x => x.Student).ThenInclude(x => x.User)
            .Include(x => x.Teacher).ThenInclude(x => x.User)
            .Include(x => x.Instrument)
            .Include(x => x.Book)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Attendance)
            .Include(x => x.LessonSessions).ThenInclude(x => x.Evaluation)
            .Include(x => x.LessonSessions).ThenInclude(x => x.LessonContents).ThenInclude(x => x.BookItem)
            .Include(x => x.LessonSessions).ThenInclude(x => x.PracticeAssignments).ThenInclude(x => x.BookItem)
            .FirstOrDefaultAsync(cancellationToken);

        if (assignment is null)
            return NotFound();

        var sessions = assignment.LessonSessions
            .OrderBy(x => x.SessionDate)
            .ThenBy(x => x.StartTime)
            .Select(session => new
            {
                session.Id,
                session.SessionDate,
                session.StartTime,
                session.EndTime,
                session.DurationMinutes,
                Status = (int)session.Status,
                session.TeacherNote,
                Attendance = session.Attendance == null ? null : new
                {
                    Status = (int)session.Attendance.Status,
                    session.Attendance.CheckInAt,
                    session.Attendance.CheckOutAt,
                    session.Attendance.Reason,
                    session.Attendance.Note,
                    session.Attendance.RecordedAt
                },
                Evaluation = session.Evaluation == null ? null : new
                {
                    Score = session.Evaluation.Score,
                    PracticeStatus = (int)session.Evaluation.PracticeStatus,
                    session.Evaluation.Strengths,
                    session.Evaluation.Weaknesses,
                    session.Evaluation.TeacherComment,
                    session.Evaluation.EvaluatedAt
                },
                Contents = session.LessonContents
                    .OrderBy(x => x.BookItem.DisplayOrder)
                    .Select(content => new
                    {
                        content.Id,
                        content.Type,
                        BookItemTitle = content.BookItem.Title,
                        BookItemNumber = content.BookItem.Number,
                        content.FromReference,
                        content.ToReference,
                        content.TeacherNote
                    }).ToList(),
                Practices = session.PracticeAssignments
                    .OrderBy(x => x.DueDate)
                    .Select(practice => new
                    {
                        practice.Id,
                        BookItemTitle = practice.BookItem.Title,
                        BookItemNumber = practice.BookItem.Number,
                        practice.FromReference,
                        practice.ToReference,
                        practice.Instruction,
                        practice.DueDate,
                        Priority = (int)practice.Priority,
                        SubmissionStatus = (int)practice.SubmissionStatus,
                        practice.SubmittedAt,
                        practice.SubmissionText,
                        practice.AttachmentOriginalName,
                        practice.AttachmentSizeBytes,
                        practice.TeacherFeedback,
                        practice.ReviewedAt
                    }).ToList()
            }).ToList();

        var scores = sessions.Where(x => x.Evaluation?.Score is not null)
            .Select(x => x.Evaluation!.Score!.Value).ToList();

        return Ok(new
        {
            Assignment = new
            {
                assignment.Id,
                assignment.StudentId,
                StudentName = (assignment.Student.User.FirstName + " " + assignment.Student.User.LastName).Trim(),
                TeacherName = (assignment.Teacher.User.FirstName + " " + assignment.Teacher.User.LastName).Trim(),
                InstrumentName = assignment.Instrument.Name,
                BookTitle = assignment.Book.Title,
                AssignmentStatus = (int)assignment.Status,
                assignment.StartDate,
                assignment.EndDate,
                AverageScore = scores.Count == 0 ? (double?)null : Math.Round(scores.Average(), 1),
                EvaluatedSessions = scores.Count
            },
            Sessions = sessions
        });
    }

}
