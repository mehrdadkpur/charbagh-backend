using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Application.Abstractions.Security;
using Charbagh.Application.Common.Exceptions;
using Charbagh.Application.Profile.Common;
using MediatR;

namespace Charbagh.Application.Profile.GetMyProfile;

public sealed class GetMyProfileHandler : IRequestHandler<GetMyProfileQuery, MyProfileDto>
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUser _currentUser;

    public GetMyProfileHandler(IUserRepository userRepository, ICurrentUser currentUser)
    {
        _userRepository = userRepository;
        _currentUser = currentUser;
    }

    public async Task<MyProfileDto> Handle(
        GetMyProfileQuery request,
        CancellationToken cancellationToken)
    {
        if (!_currentUser.IsAuthenticated)
            throw new UnauthorizedAccessException("Authentication is required.");

        var user = await _userRepository.GetDetailsByIdAsync(
            _currentUser.UserId,
            cancellationToken);

        if (user is null)
            throw new UserNotFoundException(_currentUser.UserId);

        return user.ToMyProfileDto();
    }
}
