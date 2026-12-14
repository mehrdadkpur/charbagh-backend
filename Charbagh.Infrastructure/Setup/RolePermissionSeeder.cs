using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class RolePermissionSeeder
{
    private static readonly IReadOnlyDictionary<string, string[]> RoleModules =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["BranchManager"] = ["Users", "Roles", "Permissions", "Branches", "UserBranches", "UserBranchRoles", "Nationalities", "Teachers", "Students", "EnrollmentRequests", "Parents", "Staff", "StudentParents", "TeacherInstruments", "InstrumentCategories", "Instruments", "Books", "BookItems", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations", "EducationServices", "ServicePrices", "Invoices", "InvoiceItems", "Payments", "PaymentMethods", "Transactions", "Discounts", "DiscountTypes", "Blogs", "Banners", "Comments", "Categories", "Tags", "Contacts", "Galleries", "GalleryItems", "LoginHistories", "Reports"],
            ["EducationManager"] = ["Teachers", "Students", "EnrollmentRequests", "Parents", "StudentParents", "TeacherInstruments", "InstrumentCategories", "Instruments", "Books", "BookItems", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations", "Invoices"],
            ["Teacher"] = ["Teachers", "Students", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations"],
            ["Student"] = ["EnrollmentRequests", "LessonAssignments", "Invoices"],
            ["Accountant"] = ["EducationServices", "ServicePrices", "Invoices", "InvoiceItems", "Payments", "PaymentMethods", "Transactions", "Discounts", "DiscountTypes", "Reports"],
            ["Receptionist"] = ["Users", "Students", "Parents", "StudentParents", "EnrollmentRequests", "Teachers", "Instruments", "LessonAssignments", "Invoices"],
            ["ContentManager"] = ["Blogs", "Banners", "Comments", "Categories", "Tags", "Galleries", "GalleryItems", "Reports"]
        };

    private readonly CharbaghDbContext _context;
    public RolePermissionSeeder(CharbaghDbContext context) => _context = context;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var seededRoleNames = RoleModules.Keys.Append("SuperAdmin").ToArray();
        var roles = await _context.Roles.Where(x => seededRoleNames.Contains(x.Name)).ToListAsync(cancellationToken);
        var permissions = await _context.Permissions.ToListAsync(cancellationToken);
        var existing = await _context.RolePermissions.Select(x => new { x.RoleId, x.PermissionId }).ToListAsync(cancellationToken);
        var existingPairs = existing.Select(x => (x.RoleId, x.PermissionId)).ToHashSet();

        foreach (var role in roles.Where(x => x.IsActive))
        {
            IEnumerable<Permission> granted;
            if (role.Name.Equals("SuperAdmin", StringComparison.OrdinalIgnoreCase))
                granted = permissions;
            else if (RoleModules.TryGetValue(role.Name, out var modules))
                granted = permissions.Where(permission => modules.Contains(permission.Module, StringComparer.OrdinalIgnoreCase) && IsAllowed(role.Name, permission));
            else
                continue;

            foreach (var permission in granted)
                if (existingPairs.Add((role.Id, permission.Id)))
                    _context.RolePermissions.Add(RolePermission.Create(role.Id, permission.Id));
        }
        await _context.SaveChangesAsync(cancellationToken);
    }

    private static bool IsAllowed(string roleName, Permission permission)
    {
        var action = permission.Action;
        if (roleName.Equals("Student", StringComparison.OrdinalIgnoreCase))
            return permission.Name is "enrollment-requests.view" or "enrollment-requests.create" or "lesson-assignments.view" or "invoices.view";
        if (roleName.Equals("Teacher", StringComparison.OrdinalIgnoreCase))
        {
            return permission.Module switch
            {
                "Teachers" or "Students" or "LessonAssignments" => action == PermissionAction.View,
                "TeachingPlans" => action is PermissionAction.View or PermissionAction.Update,
                "LessonSessions" or "LessonContents" or "Attendance" or "PracticeAssignments" or "Evaluations"
                    => action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update,
                _ => false
            };
        }
        if (roleName.Equals("EducationManager", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update or PermissionAction.Approve;
        if (roleName.Equals("Accountant", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update or PermissionAction.Approve or PermissionAction.Print or PermissionAction.Export;
        if (roleName.Equals("Receptionist", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update or PermissionAction.Approve;
        if (roleName.Equals("ContentManager", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update or PermissionAction.Delete or PermissionAction.Approve or PermissionAction.Export;
        if (roleName.Equals("BranchManager", StringComparison.OrdinalIgnoreCase))
            return action != PermissionAction.Manage || permission.Module is "Appearance" or "Contacts" or "LoginHistories";
        return false;
    }
}
