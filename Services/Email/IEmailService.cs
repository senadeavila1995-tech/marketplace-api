namespace Marketplace.API.Services.Email;

public interface IEmailService
{
    Task SendAsync(
        string recipient,
        string subject,
        string htmlBody);
}
