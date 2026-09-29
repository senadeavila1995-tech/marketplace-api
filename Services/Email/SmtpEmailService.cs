using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Marketplace.API.Services.Email;

public class SmtpEmailService : IEmailService
{
    private readonly IConfiguration _configuration;

    public SmtpEmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task SendAsync(
        string recipient,
        string subject,
        string htmlBody)
    {
        var host = _configuration["Email:Host"] ?? "smtp.gmail.com";
        var port = int.Parse(_configuration["Email:Port"] ?? "587");
        var username = _configuration["Email:Username"];
        var password = _configuration["Email:Password"];
        var from = _configuration["Email:From"];
        var fromName = _configuration["Email:FromName"] ?? "Marketplace";

        if (string.IsNullOrWhiteSpace(host) ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            string.IsNullOrWhiteSpace(from))
        {
            throw new InvalidOperationException(
                "La configuración SMTP no está completa."
            );
        }

        var message = new MimeMessage();

        message.From.Add(
            new MailboxAddress(fromName, from)
        );

        message.To.Add(
            MailboxAddress.Parse(recipient)
        );

        message.Subject = subject;

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = htmlBody
        };

        message.Body = bodyBuilder.ToMessageBody();

        using var smtp = new SmtpClient();

        await smtp.ConnectAsync(
            host,
            port,
            SecureSocketOptions.StartTls
        );

        await smtp.AuthenticateAsync(
            username,
            password
        );

        await smtp.SendAsync(message);

        await smtp.DisconnectAsync(true);
    }
}
