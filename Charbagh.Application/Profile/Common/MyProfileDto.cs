using Charbagh.Application.Users.Common;

namespace Charbagh.Application.Profile.Common;

public sealed record MyProfileDto(
    Guid Id,
    string FirstName,
    string LastName,
    string FullName,
    string Mobile,
    string? Email,
    string NationalIdentificationNumber,
    DateOnly? BirthDate,
    Gender Gender,
    string? Address,
    string? Bio,
    string? ProfileImageUrl,
    UserStatus Status,
    DateTime CreatedAt,
    NationalityDto? Nationality,
    bool MobileConfirmed,
    bool EmailConfirmed,
    DateTime? LastLoginAt,
    MyProfileRoleDto? Student,
    MyProfileRoleDto? Teacher,
    MyProfileRoleDto? Parent,
    MyProfileRoleDto? Staff,
    IReadOnlyList<MyProfileBranchDto> Branches);

public sealed record MyProfileRoleDto(Guid Id, string? Code, int Status, string? SecondaryCode = null);

public sealed record MyProfileBranchDto(
    Guid Id,
    Guid BranchId,
    string BranchName,
    string? BranchCode,
    bool IsDefault,
    bool IsActive,
    DateTime AssignedAt,
    IReadOnlyList<MyProfileBranchRoleDto> Roles);

public sealed record MyProfileBranchRoleDto(
    Guid Id,
    string Name,
    string DisplayName,
    bool IsActive,
    DateTime AssignedAt);
