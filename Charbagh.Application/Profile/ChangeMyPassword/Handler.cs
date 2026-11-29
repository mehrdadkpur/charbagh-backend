using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using MediatR;

namespace Charbagh.Application.Profile.ChangeMyPassword;

public sealed class ChangeMyPasswordHandler : IRequestHandler<ChangeMyPasswordCommand>
{
    private readonly IUserRepository _userRepository;
    private readonly IRefreshTokenRepository _refreshTokenRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public ChangeMyPasswordHandler(
        IUserRepository userRepository,
        IRefreshTokenRepository refreshTokenRepository,
        IPasswordHasher passwordHasher,
        ICurrentUser currentUser,
        IUnitOfWork unitOfWork)
    {
        _userRepository = userRepository;
        _refreshTokenRepository = refreshTokenRepository;
        _passwordHasher = passwordHasher;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    public async Task Handle(
        ChangeMyPasswordCommand request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated || _currentUser.UserId == Guid.Empty)
            throw new UnauthorizedAccessException("Authentication is required.");

        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            throw new ArgumentException("Current password is required.");

        if (string.IsNullOrWhiteSpace(request.NewPassword))
            throw new ArgumentException("New password is required.");

        if (request.NewPassword.Length < 12 || request.NewPassword.Length > 128)
            throw new ArgumentException("New password must be between 12 and 128 characters.");

        if (!request.NewPassword.Any(char.IsUpper) ||
            !request.NewPassword.Any(char.IsLower) ||
            !request.NewPassword.Any(char.IsDigit) ||
            !request.NewPassword.Any(character => !char.IsLetterOrDigit(character)))
        {
            throw new ArgumentException(
                "New password must contain uppercase and lowercase letters, a number, and a special character.");
        }

        var user = await _userRepository.GetByIdAsync(
            _currentUser.UserId,
            cancellationToken);

        if (user is null || user.PasswordHash is null || user.PasswordSalt is null)
            throw new UnauthorizedAccessException("Current password is incorrect.");

        if (!_passwordHasher.VerifyPassword(
            request.CurrentPassword,
            user.PasswordHash,
            user.PasswordSalt))
        {
            throw new UnauthorizedAccessException("Current password is incorrect.");
        }

        if (_passwordHasher.VerifyPassword(
            request.NewPassword,
            user.PasswordHash,
            user.PasswordSalt))
        {
            throw new ArgumentException("New password must be different from the current password.");
        }

        var (hash, salt) = _passwordHasher.HashPassword(request.NewPassword);
        user.SetPassword(hash, salt);

        var refreshTokens = await _refreshTokenRepository.GetByUserIdForUpdateAsync(
            user.Id,
            cancellationToken);

        foreach (var refreshToken in refreshTokens)
        {
            if (refreshToken.IsActive)
                refreshToken.Revoke();
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
