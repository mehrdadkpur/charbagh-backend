using Charbagh.Application.Profile.Common;
using MediatR;

namespace Charbagh.Application.Profile.GetMyProfile;

public sealed record GetMyProfileQuery : IRequest<MyProfileDto>;
