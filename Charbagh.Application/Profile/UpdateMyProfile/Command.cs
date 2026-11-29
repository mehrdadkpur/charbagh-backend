using Charbagh.Application.Profile.Common;
using MediatR;

namespace Charbagh.Application.Profile.UpdateMyProfile;

public sealed record UpdateMyProfileCommand(
    string FirstName,
    string LastName,
    DateOnly? BirthDate,
    Gender? Gender,
    string? Address,
    string? Bio
) : IRequest<MyProfileDto>;
