using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using MediatR;

namespace Charbagh.Application.Authentication.RefreshToken;

public sealed class RefreshTokenHandler
    : IRequestHandler<RefreshTokenCommand, RefreshTokenResponse>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly JwtSettings _jwtSettings;

    public RefreshTokenHandler(
        IRefreshTokenRepository refreshTokenRepository,
        IUserRepository userRepository,
        IUserBranchRepository userBranchRepository,
        IPermissionChecker permissionChecker,
        IJwtTokenGenerator jwtTokenGenerator,
        IRefreshTokenGenerator refreshTokenGenerator,
        IUnitOfWork unitOfWork,
        JwtSettings jwtSettings)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _userRepository = userRepository;
        _userBranchRepository = userBranchRepository;
        _permissionChecker = permissionChecker;
        _jwtTokenGenerator = jwtTokenGenerator;
        _refreshTokenGenerator = refreshTokenGenerator;
        _unitOfWork = unitOfWork;
        _jwtSettings = jwtSettings;
    }

    public async Task<RefreshTokenResponse> Handle(
        RefreshTokenCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw new ArgumentException(
                "Refresh token is required.",
                nameof(request.RefreshToken));

        var currentRefreshToken =
            await _refreshTokenRepository.GetForUpdateAsync(
                request.RefreshToken,
                cancellationToken);

        if (currentRefreshToken is null)
            throw new UnauthorizedAccessException(
                "Invalid refresh token.");

        if (!currentRefreshToken.IsActive)
            throw new UnauthorizedAccessException(
                "Refresh token is expired or revoked.");

        var user =
            await _userRepository.GetByIdAsync(
                currentRefreshToken.UserId,
                cancellationToken);

        if (user is null || user.Status != UserStatus.Active)
            throw new UnauthorizedAccessException(
                "User associated with refresh token is not active.");

        var availableBranches = await _userBranchRepository.GetActiveWithRolesByUserIdAsync(
            user.Id, cancellationToken);

        var selectedBranch = availableBranches.FirstOrDefault(branch =>
            request.BranchId.HasValue &&
            request.UserBranchRoleId.HasValue &&
            branch.BranchId == request.BranchId.Value &&
            branch.UserBranchRoles.Any(assignment =>
                assignment.Id == request.UserBranchRoleId.Value &&
                assignment.IsActive &&
                assignment.Role.IsActive));

        selectedBranch ??= availableBranches.FirstOrDefault(branch =>
            branch.IsDefault &&
            branch.UserBranchRoles.Any(assignment => assignment.IsActive && assignment.Role.IsActive));

        selectedBranch ??= availableBranches.FirstOrDefault(branch =>
            branch.UserBranchRoles.Any(assignment => assignment.IsActive && assignment.Role.IsActive));

        var selectedAssignment = selectedBranch?.UserBranchRoles
            .Where(assignment => assignment.IsActive && assignment.Role.IsActive)
            .OrderBy(assignment => assignment.AssignedAt)
            .FirstOrDefault();

        if (request.UserBranchRoleId.HasValue &&
            request.BranchId.HasValue &&
            request.BranchId.Value == selectedBranch?.BranchId)
        {
            var preferredAssignment = selectedBranch?.UserBranchRoles.FirstOrDefault(assignment =>
                assignment.Id == request.UserBranchRoleId.Value &&
                assignment.IsActive &&
                assignment.Role.IsActive);

            if (preferredAssignment is not null)
            {
                selectedAssignment = preferredAssignment;
            }
        }

        if (selectedBranch is null || selectedAssignment is null)
            throw new UnauthorizedAccessException(
                "No active branch and role are assigned to this user.");

        var branchId = selectedBranch.BranchId;
        var activeRoleId = selectedAssignment.Id;

        if (!await _permissionChecker.HasActiveRoleAsync(
            user.Id, branchId, activeRoleId, cancellationToken))
        {
            throw new UnauthorizedAccessException(
                "The selected role is no longer active.");
        }

        var newAccessToken =
            _jwtTokenGenerator.GenerateToken(
                user.Id,
                branchId,
                activeRoleId,
                user.Mobile,
                user.FullName,
                user.SecurityStamp);

        var newRefreshTokenValue =
            _refreshTokenGenerator.Generate();

        var newRefreshTokenExpiresAt =
            DateTime.UtcNow.AddDays(
                _jwtSettings.RefreshTokenDays);

        var newRefreshToken =
            Charbagh.Domain.Entities.Identity.RefreshToken.Create(
                user.Id,
                newRefreshTokenValue,
                newRefreshTokenExpiresAt,
                currentRefreshToken.IpAddress,
                currentRefreshToken.UserAgent,
                currentRefreshToken.DeviceName,
                currentRefreshToken.LoginHistoryId);

        currentRefreshToken.Replace(
            newRefreshTokenValue);

        await _refreshTokenRepository.AddAsync(
            newRefreshToken,
            cancellationToken);

        await _unitOfWork.SaveChangesAsync(
            cancellationToken);

        return new RefreshTokenResponse(
            newAccessToken,
            newRefreshTokenValue);
    }
}