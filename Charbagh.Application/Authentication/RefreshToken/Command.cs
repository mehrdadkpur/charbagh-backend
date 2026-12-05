using MediatR;

namespace Charbagh.Application.Authentication.RefreshToken;

public sealed record RefreshTokenCommand(
    string RefreshToken,
    Guid? BranchId = null,
    Guid? UserBranchRoleId = null) : IRequest<RefreshTokenResponse>;