using System.Net;
using System.Text.Json;
using Marketplace.API.Data;
using Microsoft.EntityFrameworkCore;
using WebPush;

namespace Marketplace.API.Services;

public class WebPushService
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly WebPushClient _client;
    private readonly ILogger<WebPushService> _logger;

    public WebPushService(
        AppDbContext context,
        IConfiguration configuration,
        ILogger<WebPushService> logger)
    {
        _context = context;
        _configuration = configuration;
        _logger = logger;
        _client = new WebPushClient();
    }

    public async Task<bool> SendToUserAsync(
        int userId,
        string title,
        string message,
        int? productId = null,
        CancellationToken cancellationToken = default)
    {
        var publicKey = _configuration["Vapid:PublicKey"];
        var privateKey = _configuration["Vapid:PrivateKey"];
        var subject = _configuration["Vapid:Subject"];

        if (string.IsNullOrWhiteSpace(publicKey) ||
            string.IsNullOrWhiteSpace(privateKey) ||
            string.IsNullOrWhiteSpace(subject))
        {
            throw new InvalidOperationException(
                "La configuración VAPID está incompleta.");
        }

        var subscriptions = await _context.PushSubscriptions
            .Where(s =>
                s.UserId == userId &&
                s.IsActive)
            .ToListAsync(cancellationToken);

        if (subscriptions.Count == 0)
        {
            return false;
        }

        var payload = JsonSerializer.Serialize(new
        {
            title,
            body = message,
            productId,
            url = productId.HasValue
                ? $"/shop?productId={productId.Value}"
                : "/shop"
        });

        var vapidDetails = new VapidDetails(
            subject,
            publicKey,
            privateKey);

        var sentCount = 0;
        var expiredCount = 0;

        foreach (var item in subscriptions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var subscription = new PushSubscription(
                    item.Endpoint,
                    item.P256dh,
                    item.Auth);

                await _client.SendNotificationAsync(
                    subscription,
                    payload,
                    vapidDetails);

                sentCount++;
            }
            catch (WebPushException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Error Web Push para usuario {UserId}, suscripción {SubscriptionId}, HTTP {StatusCode}.",
                    userId,
                    item.Id,
                    (int)ex.StatusCode);

                if (IsExpiredSubscription(ex))
                {
                    item.IsActive = false;
                    item.LastSeenAt = null;
                    expiredCount++;
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error enviando Push al usuario {UserId}, suscripción {SubscriptionId}.",
                    userId,
                    item.Id);
            }
        }

        if (expiredCount > 0)
        {
            try
            {
                await _context.SaveChangesAsync(cancellationToken);

                _logger.LogInformation(
                    "Se desactivaron {ExpiredCount} suscripciones expiradas.",
                    expiredCount);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "No se pudieron guardar los cambios de suscripciones expiradas para el usuario {UserId}.",
                    userId);
            }
        }

        return sentCount > 0;
    }

    private static bool IsExpiredSubscription(WebPushException exception)
    {
        return exception.StatusCode == HttpStatusCode.NotFound ||
               exception.StatusCode == HttpStatusCode.Gone;
    }
}