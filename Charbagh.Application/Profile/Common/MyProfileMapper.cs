using Charbagh.Domain.Entities.Identity;
using Charbagh.Application.Users.Common;

namespace Charbagh.Application.Profile.Common;

public static class MyProfileMapper
{
    public static MyProfileDto ToMyProfileDto(this User user)
    {
        return new MyProfileDto(
            user.Id,
            user.FirstName,
            user.LastName,
            user.FullName,
            user.Mobile,
            user.Email,
            user.NationalIdentificationNumber,
            user.BirthDate,
            user.Gender,
            user.Address,
            user.Bio,
            user.ProfileImageUrl,
            user.Status,
            user.CreatedAt,
            user.Nationality is null
                ? null
                : new NationalityDto(
                    user.Nationality.Id,
                    user.Nationality.EnglishCountryName,
                    user.Nationality.PersianCountryName),
            user.MobileConfirmed,
            user.EmailConfirmed,
            user.LastLoginAt,
            user.Student is null ? null : new MyProfileRoleDto(
                user.Student.Id, user.Student.StudentCode, (int)user.Student.Status),
            user.Teacher is null ? null : new MyProfileRoleDto(
                user.Teacher.Id, user.Teacher.PersonnelCode, (int)user.Teacher.Status),
            user.Parent is null ? null : new MyProfileRoleDto(
                user.Parent.Id, "—", (int)user.Parent.Status),
            user.Staff is null ? null : new MyProfileRoleDto(
                user.Staff.Id, user.Staff.PersonnelCode, (int)user.Staff.Status),
            user.UserBranches
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.Branch.Name)
                .Select(x => new MyProfileBranchDto(
                    x.Id,
                    x.BranchId,
                    x.Branch.Name,
                    x.Branch.Code,
                    x.IsDefault,
                    x.IsActive,
                    x.AssignedAt,
                    x.UserBranchRoles
                        .OrderBy(r => r.Role.DisplayName)
                        .Select(r => new MyProfileBranchRoleDto(
                            r.RoleId,
                            r.Role.Name,
                            r.Role.DisplayName,
                            r.IsActive,
                            r.AssignedAt))
                        .ToList()))
                .ToList());
    }
}
