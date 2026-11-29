using MediatR;

namespace Charbagh.Application.Profile.UpdateMyProfile;

public sealed record UpdateMyProfileCommand(
    string FirstName,
    string LastName,
    DateOnly? BirthDate,
    Gender Gender,
    string? Address,
    string? Bio
) : IRequest<Profile.Common.MyProfileDto>;
