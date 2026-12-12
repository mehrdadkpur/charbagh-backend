using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Charbagh.Infrastructure.Sms;

public enum OtpSendResult
{
    Sent,
    CooldownActive,
    SmsUnavailable
}

public interface IRegistrationOtpService
{
    Task<OtpSendResult> SendAsync(string mobile, CancellationToken cancellationToken);
    Task<bool> VerifyAsync(string mobile, string code, CancellationToken cancellationToken);
}

public sealed class RegistrationOtpService : IRegistrationOtpService
{
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    private const int MaximumAttempts = 5;
    private const int LockStripeCount = 128;
    private static readonly SemaphoreSlim[] MobileLocks =
        Enumerable.Range(0, LockStripeCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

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

        if (!environment.IsDevelopment() && _smsSender is not UnavailableSmsSender)
            throw new InvalidOperationException("A shared persistent OTP store must be configured before enabling a production SMS provider.");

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

    public async Task<OtpSendResult> SendAsync(string mobile, CancellationToken cancellationToken)
    {
        var gate = GetMobileLock(mobile);
        await gate.WaitAsync(cancellationToken);
        try
        {
            var cooldownKey = $"registration-otp-cooldown:{mobile}";
            if (_cache.TryGetValue(cooldownKey, out _))
                return OtpSendResult.CooldownActive;

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            var message = $"کد تأیید شماره موبایل شما در چهارباغ: {code}";
            if (!await _smsSender.SendAsync(mobile, message, cancellationToken))
                return OtpSendResult.SmsUnavailable;

            var entry = new OtpEntry(Hash(mobile, code), 0, DateTimeOffset.UtcNow.Add(CodeLifetime));
            _cache.Set($"registration-otp:{mobile}", entry, entry.ExpiresAtUtc);
            _cache.Set(cooldownKey, true, ResendCooldown);
            return OtpSendResult.Sent;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<bool> VerifyAsync(string mobile, string code, CancellationToken cancellationToken)
    {
        var gate = GetMobileLock(mobile);
        await gate.WaitAsync(cancellationToken);
        try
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
        finally
        {
            gate.Release();
        }
    }

    private static SemaphoreSlim GetMobileLock(string mobile)
        => MobileLocks[StringComparer.Ordinal.GetHashCode(mobile) & (LockStripeCount - 1)];

    private byte[] Hash(string mobile, string code)
        => HMACSHA256.HashData(_pepper, Encoding.UTF8.GetBytes($"{mobile}:{code}"));

    private sealed record OtpEntry(byte[] Hash, int Attempts, DateTimeOffset ExpiresAtUtc);
}
