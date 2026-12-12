namespace Charbagh.Application.Authentication.Login;

public sealed record LoginResponse(
    Guid UserId,
    Guid BranchId,
    Guid ActiveRoleId,
    string FirstName,
    string LastName,
    string Mobile,
    string FullName,
    string AccessToken,
    string RefreshToken);
