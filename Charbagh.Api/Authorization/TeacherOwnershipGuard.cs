using Charbagh.Application.Abstractions.Security;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace Charbagh.Api.Authorization;

/// <summary>
/// Enforces record ownership for users operating in the Teacher role.
/// Staff roles retain their existing branch-scoped permission model.
/// </summary>
public sealed class TeacherOwnershipGuard
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly ICurrentBranch _currentBranch;

    public TeacherOwnershipGuard(
        CharbaghDbContext context,
        ICurrentUser currentUser,
        ICurrentBranch currentBranch)
    {
        _context = context;
        _currentUser = currentUser;
        _currentBranch = currentBranch;
    }

    public async Task<bool> IsTeacherContextAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch ||
            !Guid.TryParse(user.FindFirst("user_branch_role_id")?.Value, out var roleId))
            return false;

        return await _context.UserBranchRoles.AsNoTracking().AnyAsync(x =>
            x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive &&
            x.UserBranch.Branch.IsActive &&
            x.IsActive &&
            x.Role.IsActive &&
            x.Role.Name == "Teacher", cancellationToken);
    }


    public async Task<HashSet<Guid>> GetBranchAssignmentIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.LessonAssignments.AsNoTracking()
            .Where(x => x.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchSessionIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.LessonSessions.AsNoTracking()
            .Where(x => x.LessonAssignment.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchLessonContentIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.LessonContents.AsNoTracking()
            .Where(x => x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchEvaluationIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.Evaluations.AsNoTracking()
            .Where(x => x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchPracticeIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.PracticeAssignments.AsNoTracking()
            .Where(x => x.LessonSession.LessonAssignment.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id)
            .ToHashSetAsync(cancellationToken);
    }


    public async Task<bool> IsStudentContextAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch ||
            !Guid.TryParse(user.FindFirst("user_branch_role_id")?.Value, out var roleId))
            return false;

        return await _context.UserBranchRoles.AsNoTracking().AnyAsync(x =>
            x.Id == roleId &&
            x.UserBranch.UserId == _currentUser.UserId &&
            x.UserBranch.BranchId == _currentBranch.BranchId &&
            x.UserBranch.IsActive &&
            x.UserBranch.Branch.IsActive &&
            x.IsActive &&
            x.Role.IsActive &&
            x.Role.Name == "Student", cancellationToken);
    }

    public async Task<bool> CanAccessAssignmentAsync(
        Guid assignmentId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentBranch.HasBranch)
            return false;

        var isTeacher = await IsTeacherContextAsync(user, cancellationToken);
        return await _context.LessonAssignments.AsNoTracking().AnyAsync(x =>
            x.Id == assignmentId &&
            x.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
            (!isTeacher || x.Teacher.UserId == _currentUser.UserId) &&
            (!isTeacher || x.Teacher.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive)),
            cancellationToken);
    }

    public async Task<bool> CanAccessSessionAsync(
        Guid lessonSessionId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var assignmentId = await _context.LessonSessions.AsNoTracking()
            .Where(x => x.Id == lessonSessionId)
            .Select(x => (Guid?)x.LessonAssignmentId)
            .FirstOrDefaultAsync(cancellationToken);

        return assignmentId.HasValue &&
            await CanAccessAssignmentAsync(assignmentId.Value, user, cancellationToken);
    }

    public async Task<bool> CanAccessLessonContentAsync(
        Guid lessonContentId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var sessionId = await _context.LessonContents.AsNoTracking()
            .Where(x => x.Id == lessonContentId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return sessionId.HasValue &&
            await CanAccessSessionAsync(sessionId.Value, user, cancellationToken);
    }

    public async Task<bool> CanAccessEvaluationAsync(
        Guid evaluationId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var sessionId = await _context.Evaluations.AsNoTracking()
            .Where(x => x.Id == evaluationId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return sessionId.HasValue &&
            await CanAccessSessionAsync(sessionId.Value, user, cancellationToken);
    }


    public async Task<bool> CanAccessPracticeAsync(
        Guid practiceAssignmentId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var sessionId = await _context.PracticeAssignments.AsNoTracking()
            .Where(x => x.Id == practiceAssignmentId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return sessionId.HasValue &&
            await CanAccessSessionAsync(sessionId.Value, user, cancellationToken);
    }

    public async Task<bool> CanAccessAttendanceAsync(
        Guid attendanceId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        var sessionId = await _context.Attendances.AsNoTracking()
            .Where(x => x.Id == attendanceId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);

        return sessionId.HasValue &&
            await CanAccessSessionAsync(sessionId.Value, user, cancellationToken);
    }
}
