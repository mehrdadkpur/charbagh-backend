using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class RolePermissionSeeder
{
    private static readonly IReadOnlyDictionary<string, string[]> RoleModules =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["BranchManager"] = ["Users", "Branches", "UserBranches", "Teachers", "Students", "EnrollmentRequests", "Parents", "Staff", "StudentParents", "TeacherInstruments", "InstrumentCategories", "Instruments", "Books", "BookItems", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonCardexes", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations", "EducationServices", "ServicePrices", "Invoices", "InvoiceItems", "Payments", "PaymentMethods", "Transactions", "Discounts", "DiscountTypes", "Expenses", "Contacts", "Reports"],
            ["EducationManager"] = ["Teachers", "Students", "EnrollmentRequests", "Parents", "StudentParents", "TeacherInstruments", "InstrumentCategories", "Instruments", "Books", "BookItems", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonCardexes", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations", "Invoices"],
            ["Teacher"] = ["Teachers", "Students", "LessonAssignments", "TeachingPlans", "LessonSessions", "LessonContents", "Attendance", "PracticeAssignments", "Evaluations"],
            ["Student"] = [],
            ["Accountant"] = ["EducationServices", "ServicePrices", "Invoices", "InvoiceItems", "Payments", "PaymentMethods", "Transactions", "Discounts", "DiscountTypes", "Expenses", "Reports"],
            ["Receptionist"] = ["Users", "Students", "Parents", "StudentParents", "EnrollmentRequests", "Teachers", "Instruments", "LessonAssignments"],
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
                granted = permissions.Where(permission => permission.IsSystem && modules.Contains(permission.Module, StringComparer.OrdinalIgnoreCase) && IsAllowed(role.Name, permission));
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
        var module = permission.Module;

        // Student-owned endpoints use [Authorize] and enforce ownership by the current user.
        // Do not grant branch-wide View permissions that would expose other students' records.
        if (roleName.Equals("Student", StringComparison.OrdinalIgnoreCase))
            return false;

        if (roleName.Equals("Teacher", StringComparison.OrdinalIgnoreCase))
        {
            return module switch
            {
                "Teachers" or "Students" or "LessonAssignments" => action == PermissionAction.View,
                "TeachingPlans" => action is PermissionAction.View or PermissionAction.Update,
                "LessonSessions" or "LessonCardexes" or "LessonContents" or "Attendance" or "PracticeAssignments" or "Evaluations"
                    => action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update,
                _ => false
            };
        }

        if (roleName.Equals("EducationManager", StringComparison.OrdinalIgnoreCase))
        {
            if (module == "Invoices")
                return action is PermissionAction.View or PermissionAction.Create;
            if (action == PermissionAction.Approve)
                return module is "EnrollmentRequests" or "Evaluations" or "LessonCardexes";
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update;
        }

        if (roleName.Equals("Accountant", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update
                or PermissionAction.Approve or PermissionAction.Print or PermissionAction.Export;

        if (roleName.Equals("Receptionist", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update;

        if (roleName.Equals("ContentManager", StringComparison.OrdinalIgnoreCase))
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update
                or PermissionAction.Delete or PermissionAction.Approve or PermissionAction.Export;

        if (roleName.Equals("BranchManager", StringComparison.OrdinalIgnoreCase))
        {
            if (module == "Branches")
                return action == PermissionAction.View;
            if (module == "Contacts" && action == PermissionAction.Manage)
                return true;
            if (module == "Reports" && action == PermissionAction.Export)
                return true;
            if (action == PermissionAction.Approve)
                return module is "EnrollmentRequests" or "Expenses" or "LessonCardexes";
            return action is PermissionAction.View or PermissionAction.Create or PermissionAction.Update;
        }

        return false;
    }
}
