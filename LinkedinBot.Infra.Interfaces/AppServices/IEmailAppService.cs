namespace LinkedinBot.Infra.Interfaces.AppServices;

public interface IEmailAppService
{
    Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken = default);
}
