using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Charbagh.Infrastructure.Sms;

public interface IRegistrationOtpService
{
    Task<bool> SendAsync(string mobile, CancellationToken cancellationToken);
    bool Verify(string mobile, string code);
}

public sealed class RegistrationOtpService : IRegistrationOtpService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private const int MaximumAttempts = 5;

    private readonly IMemoryCache _cache;
    private readonly ISmsSender _smsSender;
    private readonly byte[] _pepper;

    public RegistrationOtpService(
        IMemoryCache cache,
        ISmsSender smsSender,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _cache = cache;
        _smsSender = smsSender;
        var secret = configuration["Sms:OtpPepper"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            if (!environment.IsDevelopment() && _smsSender is not UnavailableSmsSender)
                throw new InvalidOperationException("Sms:OtpPepper must be configured before enabling a production SMS provider.");
            _pepper = RandomNumberGenerator.GetBytes(32);
        }
        else
        {
            if (Encoding.UTF8.GetByteCount(secret) < 32)
                throw new InvalidOperationException("Sms:OtpPepper must contain at least 32 bytes.");
            _pepper = Encoding.UTF8.GetBytes(secret);
        }
    }

    public async Task<bool> SendAsync(string mobile, CancellationToken cancellationToken)
    {
        var cooldownKey = $"registration-otp-cooldown:{mobile}";
        if (_cache.TryGetValue(cooldownKey, out _))
            return false;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var message = $"کد تأیید شماره موبایل شما در چهارباغ: {code}";
        if (!await _smsSender.SendAsync(mobile, message, cancellationToken))
            return false;

        var entry = new OtpEntry(Hash(mobile, code), 0, DateTimeOffset.UtcNow.Add(CodeLifetime));
        _cache.Set($"registration-otp:{mobile}", entry, entry.ExpiresAtUtc);
        _cache.Set(cooldownKey, true, ResendCooldown);
        return true;
    }

    public bool Verify(string mobile, string code)
    {
        var key = $"registration-otp:{mobile}";
        if (!_cache.TryGetValue(key, out OtpEntry? entry) || entry is null)
            return false;

        if (entry.ExpiresAtUtc <= DateTimeOffset.UtcNow || entry.Attempts >= MaximumAttempts)
        {
            _cache.Remove(key);
            return false;
        }

        var suppliedHash = Hash(mobile, code);
        if (!CryptographicOperations.FixedTimeEquals(entry.Hash, suppliedHash))
        {
            _cache.Set(key, entry with { Attempts = entry.Attempts + 1 }, entry.ExpiresAtUtc);
            return false;
        }

        _cache.Remove(key);
        return true;
    }

    private byte[] Hash(string mobile, string code)
        => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes($"{mobile}:{code}"));

    private sealed record OtpEntry(byte[] Hash, int Attempts, DateTimeOffset ExpiresAtUtc);
}
