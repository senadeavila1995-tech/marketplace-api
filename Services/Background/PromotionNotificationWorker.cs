using Marketplace.API.Data;
using Marketplace.API.Models;
using Marketplace.API.Services;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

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
        _logger.LogInformation(
            "Worker de notificaciones de promociones iniciado.");

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPromotionsAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Error procesando notificaciones de promociones.");
                }

                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            // Detención normal del servicio.
        }

        _logger.LogInformation(
            "Worker de notificaciones de promociones detenido.");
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

        var activeUserIds = await context.PushSubscriptions
            .AsNoTracking()
            .Where(s =>
                s.IsActive &&
                context.Users.Any(u =>
                    u.Id == s.UserId &&
                    u.Role == "CUSTOMER"))
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (activeUserIds.Count == 0)
            return;

        var promotions = await context.Promotions
            .AsNoTracking()
            .Include(p => p.Product)
            .Where(p =>
                p.IsActive &&
                p.StartsAt <= now &&
                p.EndsAt >= now &&
                p.Product.Status &&
                p.Product.Stock > 0)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

        if (promotions.Count == 0)
            return;

        var promotionIds = promotions
            .Select(p => p.Id)
            .ToList();

        var alreadyNotified = await context.PromotionNotifications
            .AsNoTracking()
            .Where(n =>
                promotionIds.Contains(n.PromotionId) &&
                activeUserIds.Contains(n.UserId))
            .Select(n => new
            {
                n.PromotionId,
                n.UserId
            })
            .ToListAsync(cancellationToken);

        var notifiedKeys = alreadyNotified
            .Select(n => (n.PromotionId, n.UserId))
            .ToHashSet();

        foreach (var promotion in promotions)
        {
            foreach (var userId in activeUserIds)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var key = (promotion.Id, userId);

                if (notifiedKeys.Contains(key))
                    continue;

                var notification = new PromotionNotification
                {
                    PromotionId = promotion.Id,
                    UserId = userId,
                    SentAt = DateTime.UtcNow
                };

                context.PromotionNotifications.Add(notification);

                try
                {
                    // Reclamar el envío mediante el índice único.
                    await context.SaveChangesAsync(cancellationToken);
                }
                catch (DbUpdateException ex)
                {
                    var entry = context.Entry(notification);
                    entry.State = EntityState.Detached;

                    if (IsDuplicateKey(ex))
                    {
                        notifiedKeys.Add(key);

                        _logger.LogDebug(
                            "La promoción {PromotionId} ya fue reclamada para el usuario {UserId}.",
                            promotion.Id,
                            userId);

                        continue;
                    }

                    _logger.LogError(
                        ex,
                        "Error registrando la notificación {PromotionId} para el usuario {UserId}.",
                        promotion.Id,
                        userId);

                    continue;
                }

                try
                {
                    var sent = await pushService.SendToUserAsync(
                        userId,
                        "🔥 Producto promocionado",
                        $"{promotion.Product.Name} está disponible como producto promocionado.",
                        promotion.ProductId,
                        cancellationToken);

                    if (!sent)
                    {
                        await RemoveClaimAsync(
                            context,
                            notification,
                            promotion.Id,
                            userId);

                        continue;
                    }

                    notifiedKeys.Add(key);

                    _logger.LogInformation(
                        "Notificación de promoción {PromotionId} enviada al usuario {UserId}.",
                        promotion.Id,
                        userId);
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
                        "Error enviando promoción {PromotionId} al usuario {UserId}.",
                        promotion.Id,
                        userId);

                    await RemoveClaimAsync(
                        context,
                        notification,
                        promotion.Id,
                        userId);
                }
            }
        }
    }

    private async Task RemoveClaimAsync(
        AppDbContext context,
        PromotionNotification notification,
        int promotionId,
        int userId)
    {
        try
        {
            context.PromotionNotifications.Remove(notification);

            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "No se pudo liberar el registro de notificación {PromotionId} para el usuario {UserId}.",
                promotionId,
                userId);
        }
    }

    private static bool IsDuplicateKey(DbUpdateException exception)
    {
        for (Exception? current = exception;
             current != null;
             current = current.InnerException)
        {
            if (current is MySqlException mysqlException &&
                mysqlException.Number == 1062)
            {
                return true;
            }
        }

        return false;
    }
}