using Charbagh.Application.Abstractions.Persistence;
using Charbagh.Domain.Entities.Identity;
using Charbagh.Infrastructure.Persistence.Context;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace Charbagh.Infrastructure.Persistence.Repositories;

public sealed class RefreshTokenRepository : IRefreshTokenRepository
{
    private readonly CharbaghDbContext _context;

    public RefreshTokenRepository(CharbaghDbContext charbaghDbContext)
    {
        _context = charbaghDbContext;
    }

    public async Task AddAsync(
        RefreshToken refreshToken,
        CancellationToken cancellationToken)
    {
        await _context.RefreshTokens.AddAsync(
            refreshToken,
            cancellationToken);
    }

    public async Task<RefreshToken?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<RefreshToken?> GetByTokenAsync(
        string token,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Token == token,
                cancellationToken);
    }

    public async Task<RefreshToken?> GetForUpdateAsync(
        string token,
        CancellationToken cancellationToken)
    {
        // The handler uses this detached snapshot to resolve the account and
        // branch context. The authoritative active-state check happens again
        // inside TryRotateAsync under a serializable transaction.
        return await _context.RefreshTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Token == token,
                cancellationToken);
    }

    public async Task<RefreshToken?> GetTrackedByTokenAsync(
        string token,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .FirstOrDefaultAsync(x => x.Token == token, cancellationToken);
    }

    public async Task<bool> TryRotateAsync(
        string currentToken,
        RefreshToken replacement,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currentToken))
            return false;

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        // SQL Server update locks prevent two refresh requests from both
        // reading the same active row before either one attempts to revoke it.
        var current = await _context.RefreshTokens
            .FromSqlInterpolated(
                $"SELECT * FROM [RefreshTokens] WITH (UPDLOCK, ROWLOCK, HOLDLOCK) WHERE [Token] = {currentToken}")
            .FirstOrDefaultAsync(cancellationToken);

        if (current is null ||
            !current.IsActive ||
            current.UserId != replacement.UserId)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // Revoke the old token and insert its replacement in one transaction.
        // Serializable isolation ensures concurrent refresh requests cannot
        // both observe and rotate the same active token.
        current.Replace(replacement.Token);
        await _context.RefreshTokens.AddAsync(replacement, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    public async Task<IReadOnlyList<RefreshToken>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetByUserIdForUpdateAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RefreshToken>> GetByIPAddressAsync(
        string ipAddress,
        CancellationToken cancellationToken)
    {
        return await _context.RefreshTokens
            .AsNoTracking()
            .Where(x => x.IpAddress == ipAddress)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }
}