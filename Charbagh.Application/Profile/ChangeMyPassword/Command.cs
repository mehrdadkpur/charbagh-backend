using MediatR;

namespace Charbagh.Application.Profile.ChangeMyPassword;

public sealed record ChangeMyPasswordCommand(
    string CurrentPassword,
    string NewPassword) : IRequest;
