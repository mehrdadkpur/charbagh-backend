namespace Charbagh.Infrastructure.Sms;

public sealed class UnavailableSmsSender : ISmsSender
{
    public Task<bool> SendAsync(string mobile, string message, CancellationToken cancellationToken)
        => Task.FromResult(false);
}
