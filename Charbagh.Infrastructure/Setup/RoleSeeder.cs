using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Infrastructure.Setup;

public sealed class RoleSeeder
{
    private static readonly (string Name, string DisplayName, string Description)[] SystemRoles =
    [
        ("SuperAdmin", "مدیر کل سیستم", "دسترسی کامل مدیریتی به سامانه"),
        ("BranchManager", "مدیر شعبه", "مدیریت عملیات و کاربران شعبه"),
        ("EducationManager", "مدیر آموزش", "مدیریت هنرجویان، اساتید و فرآیندهای آموزشی"),
        ("Teacher", "مدرس", "دسترسی عملیاتی مدرس به برنامه و جلسات آموزشی"),
        ("Student", "هنرجو", "دسترسی پایه حساب هنرجویی و مسیر آموزشی"),
        ("Parent", "والد/سرپرست", "دسترسی محدود به پرونده آموزشی فرزندان متصل‌شده"),
        ("Accountant", "مسئول مالی", "مدیریت فاکتورها، پرداخت‌ها و گزارش‌های مالی"),
        ("Receptionist", "پذیرش", "مدیریت پذیرش و اطلاعات پایه هنرجویان"),
        ("ContentManager", "مدیر محتوا", "مدیریت محتوای عمومی و رسانه‌های سایت")
    ];

    private readonly CharbaghDbContext _context;
    public RoleSeeder(CharbaghDbContext context) => _context = context;

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var existing = await _context.Roles.ToListAsync(cancellationToken);
        var byName = existing.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var definition in SystemRoles)
        {
            if (byName.TryGetValue(definition.Name, out var role))
            {
                // Predefined role names are reserved by the system. Older versions
                // created these records without setting IsSystem, so safely adopt them.
                role.MarkAsSystem();
                if (!role.IsActive) role.Activate();
                continue;
            }
            _context.Roles.Add(Role.Create(definition.Name, definition.DisplayName, definition.Description, isSystem: true));
        }
        await _context.SaveChangesAsync(cancellationToken);
    }
}
