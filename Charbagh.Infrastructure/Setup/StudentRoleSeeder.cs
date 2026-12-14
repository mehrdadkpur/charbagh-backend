using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class StudentRoleSeeder
{
    private const string StudentRoleName = "Student";
    private readonly CharbaghDbContext _context;

    public StudentRoleSeeder(CharbaghDbContext context) => _context = context;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var role = await _context.Roles.SingleOrDefaultAsync(
            x => x.Name == StudentRoleName, cancellationToken);

        if (role is null)
        {
            role = Role.Create(
                StudentRoleName,
                "هنرجو",
                "دسترسی پایه برای حساب‌های خودثبت‌نامی هنرجویان",
                isSystem: true);
            _context.Roles.Add(role);
            await _context.SaveChangesAsync(cancellationToken);
            return;
        }

        if (!role.IsSystem)
            throw new InvalidOperationException("The existing Student role is not a system role.");

        if (!role.IsActive)
        {
            role.Activate();
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
