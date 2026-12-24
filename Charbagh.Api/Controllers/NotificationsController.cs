using Charbagh.Application.Abstractions.Security;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Charbagh.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class NotificationsController : ControllerBase
{
    private readonly CharbaghDbContext _context;
    private readonly ICurrentUser _currentUser;

    public NotificationsController(CharbaghDbContext context, ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine([FromQuery] int limit = 50, CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        var items = await _context.UserNotifications.AsNoTracking()
            .Where(x => x.UserId == _currentUser.UserId)
            .OrderByDescending(x => x.CreatedAt)
            .Take(limit)
            .Select(x => new
            {
                x.Id, x.Type, x.Title, x.Message, x.TargetUrl, x.IsRead, x.CreatedAt, x.ReadAtUtc
            })
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var item = await _context.UserNotifications
            .FirstOrDefaultAsync(x => x.Id == id && x.UserId == _currentUser.UserId, cancellationToken);
        if (item is null) return NotFound();
        item.MarkRead();
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { item.Id, item.IsRead, item.ReadAtUtc });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var items = await _context.UserNotifications
            .Where(x => x.UserId == _currentUser.UserId && !x.IsRead)
            .ToListAsync(cancellationToken);
        foreach (var item in items) item.MarkRead();
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { updated = items.Count });
    }
}
