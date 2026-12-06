using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Persistence.Repositories.Identity;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Authentication.Login;
using Charbagh.Domain.Entities.Identity;
using MediatR;

namespace Charbagh.Application.Authentication.Login;

public sealed class LoginHandler : IRequestHandler<LoginCommand, LoginResponse>
{
    private const string InvalidCredentials = "Invalid mobile number or password.";
    private readonly IUserRepository _userRepository;
    private readonly IUserBranchRepository _userBranchRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;
    private readonly IRefreshTokenGenerator _refreshTokenGenerator;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly ILoginHistoryRepository _loginHistoryRepository;
    private readonly IPermissionChecker _permissionChecker;
    private readonly IUnitOfWork _unitOfWork;
    private readonly JwtSettings _jwtSettings;

    public LoginHandler(
        IUserRepository userRepository,
        IUserBranchRepository userBranchRepository,
        IPasswordHasher passwordHasher,
        IJwtTokenGenerator jwtTokenGenerator,
        IRefreshTokenGenerator refreshTokenGenerator,
        IRefreshTokenRepository refreshTokenRepository,
        ILoginHistoryRepository loginHistoryRepository,
        IPermissionChecker permissionChecker,
        JwtSettings jwtSettings,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _userBranchRepository = userBranchRepository;
        _passwordHasher = passwordHasher;
        _jwtTokenGenerator = jwtTokenGenerator;
        _refreshTokenGenerator = refreshTokenGenerator;
        _refreshTokenRepository = refreshTokenRepository;
        _loginHistoryRepository = loginHistoryRepository;
        _permissionChecker = permissionChecker;
        _jwtSettings = jwtSettings;
        _unitOfWork = unitOfWork;
    }

    public async Task<LoginResponse> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var user = await _userRepository.GetByMobileAsync(request.Mobile, cancellationToken);

        if (user is null)
        {
            await RecordFailedAttemptAsync(null, request, InvalidCredentials, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        var isPasswordValid = _passwordHasher.VerifyPassword(
            request.Password, user.PasswordHash, user.PasswordSalt);

        if (!isPasswordValid)
        {
            await RecordFailedAttemptAsync(user.Id, request, InvalidCredentials, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        if (user.Status != UserStatus.Active)
        {
            const string reason = "This user account is not active.";
            await RecordFailedAttemptAsync(user.Id, request, reason, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        var availableBranches = await _userBranchRepository.GetActiveWithRolesByUserIdAsync(
            user.Id, cancellationToken);

        var selectedBranch = availableBranches.FirstOrDefault(branch =>
            request.PreferredBranchId.HasValue &&
            request.PreferredUserBranchRoleId.HasValue &&
            branch.BranchId == request.PreferredBranchId.Value &&
            branch.UserBranchRoles.Any(assignment =>
                assignment.Id == request.PreferredUserBranchRoleId.Value &&
                assignment.IsActive &&
                assignment.Role.IsActive));

        selectedBranch ??= availableBranches.FirstOrDefault(branch =>
            branch.IsDefault &&
            branch.UserBranchRoles.Any(assignment => assignment.IsActive && assignment.Role.IsActive));

        selectedBranch ??= availableBranches.FirstOrDefault(branch =>
            branch.UserBranchRoles.Any(assignment => assignment.IsActive && assignment.Role.IsActive));

        if (selectedBranch is null)
        {
            const string reason = "No active branch is assigned as the user's default branch.";
            await RecordFailedAttemptAsync(user.Id, request, reason, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        var selectedAssignment = selectedBranch.UserBranchRoles
            .Where(assignment => assignment.IsActive && assignment.Role.IsActive)
            .OrderBy(assignment => assignment.AssignedAt)
            .FirstOrDefault();

        if (request.PreferredUserBranchRoleId.HasValue &&
            request.PreferredBranchId == selectedBranch.BranchId)
        {
            var preferredAssignment = selectedBranch.UserBranchRoles.FirstOrDefault(assignment =>
                assignment.Id == request.PreferredUserBranchRoleId.Value &&
                assignment.IsActive &&
                assignment.Role.IsActive);

            if (preferredAssignment is not null)
            {
                selectedAssignment = preferredAssignment;
            }
        }

        if (selectedAssignment is null)
        {
            const string reason = "The user has no active role in the selected branch.";
            await RecordFailedAttemptAsync(user.Id, request, reason, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        var branchId = selectedBranch.BranchId;
        var activeRoleId = selectedAssignment.Id;
        var hasActiveRole = await _permissionChecker.HasActiveRoleAsync(
            user.Id, branchId, activeRoleId, cancellationToken);

        if (!hasActiveRole)
        {
            const string reason = "The selected role is no longer active.";
            await RecordFailedAttemptAsync(user.Id, request, reason, cancellationToken);
            throw new UnauthorizedAccessException(InvalidCredentials);
        }

        var accessToken = _jwtTokenGenerator.GenerateToken(
            user.Id, branchId, activeRoleId, user.Mobile, user.FullName, user.SecurityStamp);

        var loginHistory = LoginHistory.Create(
            user.Id, request.Mobile, isSuccessful: true,
            ipAddress: request.IpAddress, userAgent: request.UserAgent);

        var refreshTokenValue = _refreshTokenGenerator.Generate();
        var refreshTokenExpiresAt = DateTime.UtcNow.AddDays(_jwtSettings.RefreshTokenDays);
        var refreshToken = Charbagh.Domain.Entities.Identity.RefreshToken.Create(user.Id, refreshTokenValue, refreshTokenExpiresAt,request.IpAddress, request.UserAgent, loginHistoryId: loginHistory.Id);

        await _loginHistoryRepository.AddAsync(loginHistory, cancellationToken);
        await _refreshTokenRepository.AddAsync(refreshToken, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new LoginResponse(
            user.Id, branchId, activeRoleId, user.FirstName, user.LastName, user.Mobile,
            user.FullName, accessToken, refreshTokenValue);
    }

    private async Task RecordFailedAttemptAsync(
        Guid? userId, LoginCommand request, string reason, CancellationToken cancellationToken)
    {
        var history = LoginHistory.Create(
            userId,
            request.Mobile,
            isSuccessful: false,
            failureReason: reason,
            ipAddress: request.IpAddress,
            userAgent: request.UserAgent);

        await _loginHistoryRepository.AddAsync(history, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
