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

    public WebPushService(
        AppDbContext context,
        IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
        _client = new WebPushClient();
    }

    public async Task SendToAllAsync(
        string title,
        string message,
        string? url = null)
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
            .Where(s => s.IsActive)
            .ToListAsync();

        var payload = JsonSerializer.Serialize(new
        {
            title,
            body = message,
            url
        });

        var vapidDetails = new VapidDetails(
            subject,
            publicKey,
            privateKey);

        foreach (var item in subscriptions)
        {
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
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Push fallido para suscripción {item.Id}: {ex.Message}");

                if (IsExpiredSubscription(ex))
                {
                    item.IsActive = false;
                }
            }
        }

        await _context.SaveChangesAsync();
    }

    public async Task<bool> SendToUserAsync(
        int userId,
        string title,
        string message,
        int? productId = null)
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
            .ToListAsync();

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

        foreach (var item in subscriptions)
        {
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
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Push fallido para usuario {userId}, " +
                    $"suscripción {item.Id}: {ex.Message}");

                if (IsExpiredSubscription(ex))
                {
                    item.IsActive = false;
                }
            }
        }

        await _context.SaveChangesAsync();

        return sentCount > 0;
    }

    private static bool IsExpiredSubscription(Exception ex)
    {
        var message = ex.Message.ToLowerInvariant();

        return message.Contains("404") ||
               message.Contains("410") ||
               message.Contains("expired") ||
               message.Contains("gone");
    }
}
