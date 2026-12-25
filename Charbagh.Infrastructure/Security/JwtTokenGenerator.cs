using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Charbagh.Application.Abstractions.Security;
using Microsoft.IdentityModel.Tokens;

namespace Charbagh.Infrastructure.Security;

public sealed class JwtTokenGenerator : IJwtTokenGenerator
{
    private readonly JwtSettings _settings;

    public JwtTokenGenerator(JwtSettings settings)
    {
        _settings = settings;
    }

    public string GenerateToken(
        Guid userId,
        Guid? branchId,
        string mobile,
        string fullName,
        string securityStamp,
        Guid? userBranchRoleId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, fullName),
            new(ClaimTypes.MobilePhone, mobile),
            new("security_stamp", securityStamp)
        };

        if (branchId.HasValue && branchId.Value != Guid.Empty)
            claims.Add(new Claim("branch_id", branchId.Value.ToString()));

        if (branchId.HasValue && branchId.Value != Guid.Empty &&
            userBranchRoleId.HasValue && userBranchRoleId.Value != Guid.Empty)
            claims.Add(new Claim("user_branch_role_id", userBranchRoleId.Value.ToString()));

        var key = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(_settings.SecretKey));

        var credentials = new SigningCredentials(
            key,
            SecurityAlgorithms.HmacSha256);

        var expiration =
            DateTime.UtcNow.AddMinutes(
                _settings.ExpiryMinutes);

        var token = new JwtSecurityToken(
            issuer: _settings.Issuer,
            audience: _settings.Audience,
            claims: claims,
            expires: expiration,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler()
            .WriteToken(token);
    }
}