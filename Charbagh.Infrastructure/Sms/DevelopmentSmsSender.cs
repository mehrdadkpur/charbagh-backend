using Microsoft.Extensions.Logging;

namespace Charbagh.Infrastructure.Sms;

public sealed class DevelopmentSmsSender : ISmsSender
{
    private readonly ILogger<DevelopmentSmsSender> _logger;

    public DevelopmentSmsSender(ILogger<DevelopmentSmsSender> logger)
    {
        _logger = logger;
    }

    public Task<bool> SendAsync(string mobile, string message, CancellationToken cancellationToken)
    {
        _logger.LogWarning("DEVELOPMENT SMS ONLY. Mobile: {Mobile}; Message: {Message}", mobile, message);
        return Task.FromResult(true);
    }
}
