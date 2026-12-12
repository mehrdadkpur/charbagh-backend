namespace Charbagh.Infrastructure.Sms;

public interface ISmsSender
{
    Task<bool> SendAsync(string mobile, string message, CancellationToken cancellationToken);
}
