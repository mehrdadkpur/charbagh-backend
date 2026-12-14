using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class RolePermissionSeeder
{
    private const string SuperAdminRoleName = "SuperAdmin";
    private const string StudentRoleName = "Student";

    private static readonly string[] StudentPermissionNames =
    [
        "enrollment-requests.view",
        "enrollment-requests.create"
    ];

    private readonly CharbaghDbContext _context;

    public RolePermissionSeeder(CharbaghDbContext context) => _context = context;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var roles = await _context.Set<Role>()
            .Where(x => x.Name == SuperAdminRoleName || x.Name == StudentRoleName)
            .ToListAsync(cancellationToken);

        var superAdmin = roles.SingleOrDefault(x => x.Name == SuperAdminRoleName)
            ?? throw new InvalidOperationException("SuperAdmin role must be seeded before role permissions.");
        var student = roles.SingleOrDefault(x => x.Name == StudentRoleName)
            ?? throw new InvalidOperationException("Student role must be seeded before role permissions.");

        if (!superAdmin.IsActive || !superAdmin.IsSystem)
            throw new InvalidOperationException("SuperAdmin must be an active system role.");
        if (!student.IsActive || !student.IsSystem)
            throw new InvalidOperationException("Student must be an active system role.");

        var permissions = await _context.Set<Permission>().ToListAsync(cancellationToken);
        var permissionByName = permissions.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

        var existing = await _context.Set<RolePermission>()
            .Where(x => x.RoleId == superAdmin.Id || x.RoleId == student.Id)
            .Select(x => new { x.RoleId, x.PermissionId })
            .ToListAsync(cancellationToken);

        var existingSuperAdmin = existing
            .Where(x => x.RoleId == superAdmin.Id)
            .Select(x => x.PermissionId)
            .ToHashSet();
        var existingStudent = existing
            .Where(x => x.RoleId == student.Id)
            .Select(x => x.PermissionId)
            .ToHashSet();

        // SuperAdmin receives every system permission, including permissions added in later releases.
        foreach (var permission in permissions.Where(x => x.IsSystem))
        {
            if (existingSuperAdmin.Add(permission.Id))
                _context.Set<RolePermission>().Add(RolePermission.Create(superAdmin.Id, permission.Id));
        }

        // Student receives only the permissions needed to submit and track their own enrollment requests.
        foreach (var name in StudentPermissionNames)
        {
            if (!permissionByName.TryGetValue(name, out var permission))
                throw new InvalidOperationException($"Required student permission '{name}' was not seeded.");

            if (existingStudent.Add(permission.Id))
                _context.Set<RolePermission>().Add(RolePermission.Create(student.Id, permission.Id));
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}
