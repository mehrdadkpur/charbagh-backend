using Charbagh.Api.Authorization;
using Charbagh.Domain.Entities.Settings;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AppearanceController : ControllerBase
{
    private static readonly HashSet<string> SupportedPalettes = new(StringComparer.OrdinalIgnoreCase)
    {
        "charbagh-classic",
        "modern-sage",
        "midnight-emerald"
    };

    private readonly CharbaghDbContext _context;

    public AppearanceController(CharbaghDbContext context) => _context = context;

    [HttpGet("active")]
    [AllowAnonymous]
    public async Task<IActionResult> GetActive(CancellationToken cancellationToken)
    {
        var settings = await _context.Set<SiteAppearance>()
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == 1, cancellationToken);

        return Ok(new ActivePaletteDto(settings?.ActivePaletteId ?? "charbagh-classic"));
    }

    [HttpPut("active")]
    [HasPermission("Appearance", PermissionAction.Manage)]
    public async Task<IActionResult> SetActive(
        SetActivePaletteRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PaletteId) ||
            !SupportedPalettes.Contains(request.PaletteId.Trim()))
            return BadRequest(new { message = "شناسه پالت رنگی پشتیبانی نمی‌شود." });

        var settings = await _context.Set<SiteAppearance>()
            .SingleOrDefaultAsync(x => x.Id == 1, cancellationToken);

        if (settings is null)
        {
            settings = SiteAppearance.CreateDefault();
            _context.Set<SiteAppearance>().Add(settings);
        }

        settings.SetPalette(request.PaletteId);
        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new ActivePaletteDto(settings.ActivePaletteId));
    }
}

public sealed record SetActivePaletteRequest(string PaletteId);
public sealed record ActivePaletteDto(string PaletteId);
