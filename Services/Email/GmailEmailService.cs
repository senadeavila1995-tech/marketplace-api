using Google.Apis.Auth.OAuth2;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using Google.Apis.Util.Store;
using MimeKit;

namespace Marketplace.API.Services.Email;

public class GmailEmailService : IEmailService
{
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<GmailEmailService> _logger;

    private const string ApplicationName = "Marketplace";
    private const string User = "me";

    public GmailEmailService(
        IWebHostEnvironment environment,
        ILogger<GmailEmailService> logger)
    {
        _environment = environment;
        _logger = logger;
    }

    private async Task<Google.Apis.Gmail.v1.GmailService> GetGmailServiceAsync()
    {
        var credentialsPath = Path.Combine(
            _environment.ContentRootPath,
            "Credentials",
            "credentials.json"
        );

        var tokenPath = Path.Combine(
            _environment.ContentRootPath,
            "Credentials",
            "token"
        );

        if (!File.Exists(credentialsPath))
        {
            throw new FileNotFoundException(
                $"No existe el archivo de credenciales: {credentialsPath}"
            );
        }

        await using var stream = new FileStream(
            credentialsPath,
            FileMode.Open,
            FileAccess.Read
        );

        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            GoogleClientSecrets
                .FromStream(stream)
                .Secrets,
            new[]
            {
                GmailService.Scope.GmailSend
            },
            "marketplace-user",
            CancellationToken.None,
            new FileDataStore(tokenPath, true)
        );

        return new Google.Apis.Gmail.v1.GmailService(
            new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = ApplicationName
            }
        );
    }

    public async Task SendAsync(
        string recipient,
        string subject,
        string htmlBody)
    {
        if (string.IsNullOrWhiteSpace(recipient))
            throw new ArgumentException(
                "El destinatario es obligatorio.",
                nameof(recipient)
            );

        var gmail = await GetGmailServiceAsync();

        var message = new MimeMessage();

        message.To.Add(
            MailboxAddress.Parse(recipient)
        );

        message.Subject = subject;

        var bodyBuilder = new BodyBuilder
        {
            HtmlBody = htmlBody
        };

        message.Body = bodyBuilder.ToMessageBody();

        await using var memoryStream = new MemoryStream();

        await message.WriteToAsync(memoryStream);

        var rawMessage = Convert.ToBase64String(
            memoryStream.ToArray()
        )
        .Replace("+", "-")
        .Replace("/", "_")
        .Replace("=", "");

        var gmailMessage = new Message
        {
            Raw = rawMessage
        };

        await gmail.Users.Messages.Send(
            gmailMessage,
            User
        ).ExecuteAsync();

        _logger.LogInformation(
            "Correo enviado mediante Gmail a {Recipient}",
            recipient
        );
    }


}
