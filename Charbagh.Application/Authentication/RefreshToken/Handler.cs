using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using MediatR;

namespace Charbagh.Application.Authentication.RefreshToken;

public sealed class RefreshTokenHandler
    : IRequestHandler<RefreshTokenCommand, RefreshTokenResponse>
{
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly JwtSettings _jwtSettings;

    public RefreshTokenHandler(
        IRefreshTokenRepository refreshTokenRepository,
        IUserRepository userRepository,
        IUserBranchRepository userBranchRepository,
        IJwtTokenGenerator jwtTokenGenerator,
        IRefreshTokenGenerator refreshTokenGenerator,
        JwtSettings jwtSettings)
    {
        _refreshTokenRepository = refreshTokenRepository;
        _userRepository = userRepository;
        _userBranchRepository = userBranchRepository;
        _jwtTokenGenerator = jwtTokenGenerator;
        _refreshTokenGenerator = refreshTokenGenerator;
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

        if (currentRefreshToken is null || !currentRefreshToken.IsActive)
            throw new UnauthorizedAccessException(
                "Refresh token is invalid, expired, or revoked.");

        var user =
            await _userRepository.GetByIdAsync(
                currentRefreshToken.UserId,
                cancellationToken);

        if (user is null || user.Status != UserStatus.Active)
            throw new UnauthorizedAccessException(
                "User associated with refresh token is not active.");

        var userBranches = await _userBranchRepository.GetByUserIdAsync(user.Id, cancellationToken);
        var userBranch = currentRefreshToken.BranchId.HasValue
            ? userBranches.FirstOrDefault(x =>
                x.BranchId == currentRefreshToken.BranchId.Value &&
                x.IsActive && x.Branch.IsActive)
            : null;

        var activeUserBranchRole = userBranch is null
            ? null
            : currentRefreshToken.UserBranchRoleId.HasValue
                ? userBranch.UserBranchRoles.FirstOrDefault(x =>
                    x.Id == currentRefreshToken.UserBranchRoleId.Value &&
                    x.IsActive && x.Role.IsActive)
                : userBranch.UserBranchRoles
                    .Where(x => x.IsActive && x.Role.IsActive)
                    .OrderBy(x => x.AssignedAt)
                    .FirstOrDefault();

        // Revoking branch access must not revoke the user's ability to keep their
        // personal account session. Drop branch claims and continue account-only.
        Guid? branchId = activeUserBranchRole is null ? null : userBranch!.BranchId;
        Guid? roleId = activeUserBranchRole?.Id;

        var newAccessToken =
            _jwtTokenGenerator.GenerateToken(
                user.Id,
                branchId,
                user.Mobile,
                user.FullName,
                user.SecurityStamp,
                roleId);

        var newRefreshTokenValue = _refreshTokenGenerator.Generate();
        var newRefreshTokenExpiresAt =
            DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenDays);

        var newRefreshToken =
            Charbagh.Domain.Entities.Identity.RefreshToken.Create(
                user.Id,
                newRefreshTokenValue,
                newRefreshTokenExpiresAt,
                currentRefreshToken.IpAddress,
                currentRefreshToken.UserAgent,
                currentRefreshToken.DeviceName,
                currentRefreshToken.LoginHistoryId,
                branchId,
                roleId);

        // The repository re-reads and validates the old token while holding a
        // serializable transaction. Only one concurrent request can rotate it.
        var rotated = await _refreshTokenRepository.TryRotateAsync(
            request.RefreshToken,
            newRefreshToken,
            cancellationToken);

        if (!rotated)
            throw new UnauthorizedAccessException(
                "Refresh token has already been used, expired, or revoked.");

        return new RefreshTokenResponse(
            newAccessToken,
            newRefreshTokenValue);
    }
}