namespace Charbagh.Application.Abstractions.Security;

public interface IPermissionChecker
{
    Task<bool> HasAnyActiveRoleAsync(
        Guid userId,
        Guid branchId,
        CancellationToken cancellationToken);

    Task<bool> HasActiveRoleAsync(
        Guid userId,
        Guid branchId,
        Guid userBranchRoleId,
        CancellationToken cancellationToken);

    Task<bool> HasPermissionAsync(
        Guid userId,
        Guid branchId,
        string module,
        PermissionAction action,
        CancellationToken cancellationToken,
        Guid? userBranchRoleId = null);
}