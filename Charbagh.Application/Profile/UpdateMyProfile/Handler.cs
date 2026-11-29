using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using Charbagh.Application.Profile.Common;
using MediatR;

namespace Charbagh.Application.Profile.UpdateMyProfile;

public sealed class UpdateMyProfileHandler : IRequestHandler<UpdateMyProfileCommand, MyProfileDto>
{
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;

    public UpdateMyProfileHandler(
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser)
    {
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
    }

    public async Task<MyProfileDto> Handle(
        UpdateMyProfileCommand request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            throw new UnauthorizedAccessException("Authentication is required.");

        var firstName = request.FirstName?.Trim();
        var lastName = request.LastName?.Trim();

        if (string.IsNullOrWhiteSpace(firstName))
            throw new ArgumentException("First name is required.");

        if (string.IsNullOrWhiteSpace(lastName))
            throw new ArgumentException("Last name is required.");

        if (!request.Gender.HasValue || !Enum.IsDefined(request.Gender.Value))
            throw new ArgumentException("A valid gender is required.");

        if (request.BirthDate.HasValue &&
            request.BirthDate.Value > DateOnly.FromDateTime(DateTime.UtcNow))
            throw new ArgumentException("Birth date cannot be in the future.");

        var userId = _currentUser.UserId;
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);

        if (user is null)
            throw new UserNotFoundException(userId);

        user.UpdateProfileInformation(
            firstName,
            lastName,
            request.BirthDate,
            request.Gender.Value,
            request.Address,
            request.Bio);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var updatedUser = await _userRepository.GetDetailsByIdAsync(
            userId,
            cancellationToken);

        if (updatedUser is null)
            throw new UserNotFoundException(userId);

        return updatedUser.ToMyProfileDto();
    }
}
