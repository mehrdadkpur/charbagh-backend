using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Enums;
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




    public async Task<bool> IsActiveTeacherContextAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        return await IsTeacherContextAsync(user, cancellationToken) &&
            await _context.Teachers.AsNoTracking().AnyAsync(x =>
                x.UserId == _currentUser.UserId && x.Status == TeacherStatus.Active, cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchStudentIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.Students.AsNoTracking()
            .Where(x => x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id).ToHashSetAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetBranchTeacherIdsAsync(CancellationToken cancellationToken)
    {
        if (!_currentBranch.HasBranch) return [];
        return await _context.Teachers.AsNoTracking()
            .Where(x => x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => x.Id).ToHashSetAsync(cancellationToken);
    }

    public async Task<bool> CanAccessTeacherAsync(Guid teacherId, CancellationToken cancellationToken)
    {
        return _currentBranch.HasBranch && await _context.Teachers.AsNoTracking().AnyAsync(x =>
            x.Id == teacherId && x.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
    }


    public async Task<bool> CanAccessTeacherAsync(Guid teacherId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var isTeacher = await IsTeacherContextAsync(user, cancellationToken);
        if (isTeacher && !await IsActiveTeacherContextAsync(user, cancellationToken)) return false;
        return _currentBranch.HasBranch && await _context.Teachers.AsNoTracking().AnyAsync(x =>
            x.Id == teacherId &&
            (!isTeacher || x.UserId == _currentUser.UserId) &&
            x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive),
            cancellationToken);
    }

    public async Task<bool> CanAccessTeacherInstrumentAsync(Guid teacherInstrumentId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var isTeacher = await IsTeacherContextAsync(user, cancellationToken);
        if (isTeacher && !await IsActiveTeacherContextAsync(user, cancellationToken)) return false;
        return _currentBranch.HasBranch && await _context.TeacherInstruments.AsNoTracking().AnyAsync(x =>
            x.Id == teacherInstrumentId &&
            (!isTeacher || x.Teacher.UserId == _currentUser.UserId) &&
            x.Teacher.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive), cancellationToken);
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


    public async Task<bool> IsParentContextAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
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
            x.Role.Name == "Parent", cancellationToken);
    }


    public async Task<bool> IsSelfServiceContextAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        return await IsStudentContextAsync(user, cancellationToken) ||
            await IsParentContextAsync(user, cancellationToken);
    }

    public async Task<bool> CanAccessStudentAsync(Guid studentId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentBranch.HasBranch) return false;
        var student = await _context.Students.AsNoTracking()
            .Where(x => x.Id == studentId &&
                x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))
            .Select(x => new { x.Id, x.UserId })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null) return false;

        if (await IsTeacherContextAsync(user, cancellationToken))
        {
            if (!await IsActiveTeacherContextAsync(user, cancellationToken)) return false;
            return await _context.LessonAssignments.AsNoTracking().AnyAsync(x =>
                x.StudentId == studentId && x.Teacher.UserId == _currentUser.UserId &&
                x.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive),
                cancellationToken);
        }

        if (await IsStudentContextAsync(user, cancellationToken))
            return student.UserId == _currentUser.UserId;

        if (await IsParentContextAsync(user, cancellationToken))
            return await _context.StudentParents.AsNoTracking().AnyAsync(x =>
                x.StudentId == studentId && x.Parent.UserId == _currentUser.UserId && x.Parent.Status == ParentStatus.Active, cancellationToken);

        return true;
    }

    public async Task<bool> CanAccessStudentParentAsync(Guid relationId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var relation = await _context.StudentParents.AsNoTracking()
            .Where(x => x.Id == relationId)
            .Select(x => new { x.StudentId, ParentUserId = x.Parent.UserId })
            .FirstOrDefaultAsync(cancellationToken);
        if (relation is null) return false;

        if (await IsParentContextAsync(user, cancellationToken))
            return relation.ParentUserId == _currentUser.UserId && await _context.StudentParents.AsNoTracking().AnyAsync(x => x.Id == relationId && x.Parent.Status == ParentStatus.Active, cancellationToken);

        return await CanAccessStudentAsync(relation.StudentId, user, cancellationToken);
    }

    public async Task<bool> CanAccessParentRelationsAsync(Guid parentId, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var parentUserId = await _context.Parents.AsNoTracking()
            .Where(x => x.Id == parentId)
            .Select(x => (Guid?)x.UserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (!parentUserId.HasValue) return false;

        if (await IsParentContextAsync(user, cancellationToken))
            return parentUserId.Value == _currentUser.UserId;

        if (await IsStudentContextAsync(user, cancellationToken))
            return await _context.StudentParents.AsNoTracking().AnyAsync(x => x.ParentId == parentId && x.Student.UserId == _currentUser.UserId, cancellationToken);

        if (await IsTeacherContextAsync(user, cancellationToken))
        {
            if (!await IsActiveTeacherContextAsync(user, cancellationToken)) return false;
            return await _context.StudentParents.AsNoTracking().AnyAsync(x =>
                x.ParentId == parentId &&
                _context.LessonAssignments.Any(a => a.StudentId == x.StudentId && a.Teacher.UserId == _currentUser.UserId &&
                    a.Student.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive)),
                cancellationToken);
        }

        return _currentBranch.HasBranch && await _context.Parents.AsNoTracking().AnyAsync(x =>
            x.Id == parentId && x.User.UserBranches.Any(b => b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive),
            cancellationToken);
    }

    public async Task<bool> CanAccessAssignmentAsync(
        Guid assignmentId,
        ClaimsPrincipal user,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || !_currentBranch.HasBranch)
            return false;

        var isTeacher = await IsTeacherContextAsync(user, cancellationToken);
        if (isTeacher && !await IsActiveTeacherContextAsync(user, cancellationToken)) return false;
        var isStudent = await IsStudentContextAsync(user, cancellationToken);
        var isParent = await IsParentContextAsync(user, cancellationToken);

        return await _context.LessonAssignments.AsNoTracking().AnyAsync(x =>
            x.Id == assignmentId &&
            x.Student.User.UserBranches.Any(b =>
                b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive) &&
            (!isTeacher || (x.Teacher.UserId == _currentUser.UserId &&
                x.Teacher.User.UserBranches.Any(b =>
                    b.BranchId == _currentBranch.BranchId && b.IsActive && b.Branch.IsActive))) &&
            (!isStudent || x.Student.UserId == _currentUser.UserId) &&
            (!isParent || x.Student.StudentParents.Any(link =>
                link.Parent.UserId == _currentUser.UserId && link.Parent.Status == ParentStatus.Active)),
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

    public async Task<bool> CanEditSessionCardexAsync(Guid lessonSessionId, CancellationToken cancellationToken)
    {
        return await _context.LessonCardexes.AsNoTracking().AnyAsync(x =>
            x.LessonSessionId == lessonSessionId &&
            x.Status == LessonCardexStatus.Open &&
            (x.LessonSession.Status == LessonSessionStatus.Scheduled ||
             x.LessonSession.Status == LessonSessionStatus.Completed),
            cancellationToken);
    }

    public async Task<bool> CanEditLessonContentCardexAsync(Guid lessonContentId, CancellationToken cancellationToken)
    {
        var sessionId = await _context.LessonContents.AsNoTracking()
            .Where(x => x.Id == lessonContentId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);
        return sessionId.HasValue && await CanEditSessionCardexAsync(sessionId.Value, cancellationToken);
    }

    public async Task<bool> CanEditEvaluationCardexAsync(Guid evaluationId, CancellationToken cancellationToken)
    {
        var sessionId = await _context.Evaluations.AsNoTracking()
            .Where(x => x.Id == evaluationId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);
        return sessionId.HasValue && await CanEditSessionCardexAsync(sessionId.Value, cancellationToken);
    }

    public async Task<bool> CanEditPracticeCardexAsync(Guid practiceAssignmentId, CancellationToken cancellationToken)
    {
        var sessionId = await _context.PracticeAssignments.AsNoTracking()
            .Where(x => x.Id == practiceAssignmentId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);
        return sessionId.HasValue && await CanEditSessionCardexAsync(sessionId.Value, cancellationToken);
    }

    public async Task<bool> CanEditAttendanceCardexAsync(Guid attendanceId, CancellationToken cancellationToken)
    {
        var sessionId = await _context.Attendances.AsNoTracking()
            .Where(x => x.Id == attendanceId)
            .Select(x => (Guid?)x.LessonSessionId)
            .FirstOrDefaultAsync(cancellationToken);
        return sessionId.HasValue && await CanEditSessionCardexAsync(sessionId.Value, cancellationToken);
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
