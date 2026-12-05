namespace Charbagh.Application.Abstractions.Security;

public interface IJwtTokenGenerator
{
    string GenerateToken(
        Guid userId,
        Guid branchId,
        Guid activeRoleId,
        string mobile,
        string fullName,
        string securityStamp);
}