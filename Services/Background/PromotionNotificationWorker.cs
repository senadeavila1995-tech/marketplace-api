using Marketplace.API.Data;
using Marketplace.API.Models;
using Marketplace.API.Services;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.API.Services.Background;

public class PromotionNotificationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PromotionNotificationWorker> _logger;

    public PromotionNotificationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<PromotionNotificationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        await Task.Delay(
            TimeSpan.FromSeconds(20),
            stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPromotionsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Error procesando notificaciones de promociones.");
            }

            await Task.Delay(
                TimeSpan.FromMinutes(1),
                stoppingToken);
        }
    }

    private async Task ProcessPromotionsAsync(
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var pushService = scope.ServiceProvider
            .GetRequiredService<WebPushService>();

        var now = DateTime.UtcNow;

        // Toda suscripción Push activa puede recibir
        // notificaciones aunque el cliente no tenga
        // el Marketplace abierto en este momento.
        var activeUserIds = await context.PushSubscriptions
            .Where(s => s.IsActive)
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (activeUserIds.Count == 0)
        {
            return;
        }

        var promotions = await context.Promotions
            .AsNoTracking()
            .Include(p => p.Product)
            .Where(p =>
                p.IsActive &&
                p.StartsAt <= now &&
                p.EndsAt >= now &&
                p.Product.Status &&
                p.Product.Stock > 0)
            .ToListAsync(cancellationToken);

        if (promotions.Count == 0)
        {
            return;
        }

        foreach (var promotion in promotions)
        {
            foreach (var userId in activeUserIds)
            {
                var notification =
                    await context.PromotionNotifications
                        .FirstOrDefaultAsync(
                            n =>
                                n.PromotionId == promotion.Id &&
                                n.UserId == userId,
                            cancellationToken);

                // Primera notificación:
                // enviar inmediatamente.
                //
                // Siguientes:
                // solamente cuando hayan pasado 30 minutos.
                var shouldSend =
                    notification == null ||
                    notification.SentAt <= now.AddMinutes(-30);

                if (!shouldSend)
                {
                    continue;
                }

                try
                {
                    var sent = await pushService.SendToUserAsync(
                        userId,
                        "🔥 Producto promocionado",
                        $"{promotion.Product.Name} está disponible como producto promocionado.",
                        promotion.ProductId);

                    if (!sent)
                    {
                        continue;
                    }

                    if (notification == null)
                    {
                        notification = new PromotionNotification
                        {
                            PromotionId = promotion.Id,
                            UserId = userId,
                            SentAt = now
                        };

                        context.PromotionNotifications.Add(
                            notification);
                    }
                    else
                    {
                        notification.SentAt = now;
                    }

                    await context.SaveChangesAsync(
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error enviando promoción {PromotionId} " +
                        "al usuario {UserId}.",
                        promotion.Id,
                        userId);
                }
            }
        }
    }
}
