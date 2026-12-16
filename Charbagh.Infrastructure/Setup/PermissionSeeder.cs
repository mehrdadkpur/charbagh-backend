using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class PermissionSeeder
{
    private readonly CharbaghDbContext _context;

    public PermissionSeeder(CharbaghDbContext context)
    {
        _context = context;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var existingPermissions = await _context
            .Set<Permission>()
            .ToListAsync(cancellationToken);

        var existingNames = existingPermissions
            .Select(permission => permission.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var existingModuleActions = existingPermissions
            .Select(permission => (Module: permission.Module, permission.Action))
            .ToHashSet();

        var definitionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var definitionModuleActions = new HashSet<(string Module, PermissionAction Action)>();

        foreach (var definition in PermissionDefinitions.All)
        {
            var name = definition.Name.Trim();
            var module = definition.Module.Trim();
            var moduleAction = (Module: module, definition.Action);

            if (!definitionNames.Add(name))
                throw new InvalidOperationException(
                    $"Duplicate permission name '{name}' exists in PermissionDefinitions.");

            if (!definitionModuleActions.Add(moduleAction))
                throw new InvalidOperationException(
                    $"Duplicate permission key '{module}/{definition.Action}' exists in PermissionDefinitions.");

            // The database enforces uniqueness by both Name and (Module, Action).
            // Older databases may already contain the same logical permission under a legacy name.
            if (existingNames.Contains(name) || existingModuleActions.Contains(moduleAction))
                continue;

            var permission = Permission.Create(
                module: module,
                name: name,
                action: definition.Action,
                displayName: definition.DisplayName,
                description: definition.Description,
                isSystem: true);

            _context.Set<Permission>().Add(permission);
            existingNames.Add(name);
            existingModuleActions.Add(moduleAction);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}
