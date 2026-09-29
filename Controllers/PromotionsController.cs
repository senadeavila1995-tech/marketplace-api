using System.Security.Claims;
using Marketplace.API.Data;
using Marketplace.API.DTOs.Promotions;
using Marketplace.API.Models;
using Marketplace.API.Services;
using Marketplace.API.Services.Email;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PromotionsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly WebPushService _pushService;
    private readonly IEmailService _emailService;

    public PromotionsController(
        AppDbContext context,
        WebPushService pushService,
        IEmailService emailService)
    {
        _context = context;
        _pushService = pushService;
        _emailService = emailService;
    }

    // ========================
    // GET ALL - ADMIN
    // ========================
    [Authorize(Roles = "ADMIN")]
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var promotions = await _context.Promotions
            .AsNoTracking()
            .Include(p => p.Product)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.ProductId,
                ProductName = p.Product.Name,
                ProductPrice = p.Product.Price,
                ProductImageUrl = p.Product.ImageUrl,
                p.Title,
                p.Description,
                p.StartsAt,
                p.EndsAt,
                p.IsActive,
                p.IsFeatured,
                p.CreatedAt
            })
            .ToListAsync();

        return Ok(promotions);
    }

    // ========================
    // GET ACTIVE - CUSTOMER
    // ========================
    [AllowAnonymous]
    [HttpGet("active")]
    public async Task<IActionResult> GetActive()
    {
        var now = DateTime.UtcNow;

        var promotions = await _context.Promotions
            .AsNoTracking()
            .Include(p => p.Product)
            .Where(p =>
                p.IsActive &&
                p.StartsAt <= now &&
                p.EndsAt >= now &&
                p.Product.Status &&
                p.Product.Stock > 0)
            .OrderByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id,
                p.ProductId,
                ProductName = p.Product.Name,
                ProductDescription = p.Product.Description,
                ProductPrice = p.Product.Price,
                ProductImageUrl = p.Product.ImageUrl,
                p.Title,
                p.Description,
                p.StartsAt,
                p.EndsAt,
                p.IsFeatured
            })
            .ToListAsync();

        return Ok(promotions);
    }

    // ========================
    // PENDING NOTIFICATIONS - CUSTOMER
    // ========================
    [Authorize(Roles = "CUSTOMER")]
    [HttpGet("pending-notifications")]
    public async Task<IActionResult> PendingNotifications()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (userIdClaim == null ||
            !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var now = DateTime.UtcNow;

        var alreadyNotifiedPromotionIds =
            await _context.PromotionNotifications
                .Where(n => n.UserId == userId)
                .Select(n => n.PromotionId)
                .ToListAsync();

        var pendingPromotions = await _context.Promotions
            .Include(p => p.Product)
            .Where(p =>
                p.IsActive &&
                p.StartsAt <= now &&
                p.EndsAt >= now &&
                p.Product.Status &&
                p.Product.Stock > 0 &&
                !alreadyNotifiedPromotionIds.Contains(p.Id))
            .OrderByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.CreatedAt)
            .ToListAsync();

        var sentCount = 0;

        foreach (var promotion in pendingPromotions)
        {
            try
            {
                var sent = await _pushService.SendToUserAsync(
                    userId,
                    "🔥 Producto promocionado",
                    $"{promotion.Product.Name} está disponible como producto promocionado.",
                    promotion.ProductId);

                if (!sent)
                {
                    continue;
                }

                _context.PromotionNotifications.Add(
                    new PromotionNotification
                    {
                        PromotionId = promotion.Id,
                        UserId = userId,
                        SentAt = DateTime.UtcNow
                    });

                await _context.SaveChangesAsync();

                sentCount++;
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Error enviando promoción pendiente " +
                    $"{promotion.Id} al usuario {userId}: {ex.Message}");
            }
        }

        return Ok(new
        {
            pendingFound = pendingPromotions.Count,
            notificationsSent = sentCount
        });
    }

    // ========================
    // CREATE
    // ========================
    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    public async Task<IActionResult> Create(CreatePromotionDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Title))
            return BadRequest("El título es obligatorio.");

        if (dto.StartsAt >= dto.EndsAt)
            return BadRequest(
                "La fecha de inicio debe ser anterior a la fecha de finalización.");
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == dto.ProductId);

        if (product == null)
            return BadRequest("El producto no existe.");
        var promotion = new Promotion
        {
            ProductId = dto.ProductId,
            Title = dto.Title.Trim(),
            Description = string.IsNullOrWhiteSpace(dto.Description)
                ? null
                : dto.Description.Trim(),
            StartsAt = dto.StartsAt,
            EndsAt = dto.EndsAt,
            IsActive = dto.IsActive,
            IsFeatured = dto.IsFeatured,
            CreatedAt = DateTime.UtcNow
        };

        _context.Promotions.Add(promotion);

        await _context.SaveChangesAsync();

        // Notificar solamente si la promoción está activa en este momento.
        if (promotion.IsActive &&
            promotion.StartsAt <= DateTime.UtcNow &&
            promotion.EndsAt >= DateTime.UtcNow)
        {
            await NotifyPromotionToSubscribedUsersAsync(
                promotion,
                product);
        }

        return Ok(promotion);
    }

    // ========================
    // UPDATE
    // ========================
    [Authorize(Roles = "ADMIN")]
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(
        int id,
        UpdatePromotionDto dto)
    {
        var promotion = await _context.Promotions
            .FirstOrDefaultAsync(p => p.Id == id);

        if (promotion == null)
            return NotFound("Promoción no encontrada.");

        var wasActive = promotion.IsActive;

        if (string.IsNullOrWhiteSpace(dto.Title))
            return BadRequest("El título es obligatorio.");

        if (dto.StartsAt >= dto.EndsAt)
            return BadRequest(
                "La fecha de inicio debe ser anterior a la fecha de finalización.");
        var product = await _context.Products
            .FirstOrDefaultAsync(p => p.Id == dto.ProductId);

        if (product == null)
            return BadRequest("El producto no existe.");
        promotion.ProductId = dto.ProductId;
        promotion.Title = dto.Title.Trim();
        promotion.Description = string.IsNullOrWhiteSpace(dto.Description)
            ? null
            : dto.Description.Trim();
        promotion.StartsAt = dto.StartsAt;
        promotion.EndsAt = dto.EndsAt;
        promotion.IsActive = dto.IsActive;
        promotion.IsFeatured = dto.IsFeatured;

        await _context.SaveChangesAsync();

        // Notificar cuando una promoción pasa de inactiva a activa.
        if (!wasActive &&
            promotion.IsActive &&
            promotion.StartsAt <= DateTime.UtcNow &&
            promotion.EndsAt >= DateTime.UtcNow)
        {
            await NotifyPromotionToSubscribedUsersAsync(
                promotion,
                product);
        }

        return Ok(promotion);
    }

    private async Task NotifyPromotionToSubscribedUsersAsync(
        Promotion promotion,
        Product product)
    {
        // ============================================================
        // 1. NOTIFICACIONES PUSH
        // ============================================================

        var userIds = await _context.PushSubscriptions
            .Where(s => s.IsActive)
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync();

        var alreadyNotifiedUserIds = await _context.PromotionNotifications
            .Where(n => n.PromotionId == promotion.Id)
            .Select(n => n.UserId)
            .ToListAsync();

        var pendingUserIds = userIds
            .Except(alreadyNotifiedUserIds)
            .ToList();

        foreach (var userId in pendingUserIds)
        {
            try
            {
                var sent = await _pushService.SendToUserAsync(
                    userId,
                    "🔥 Producto promocionado",
                    $"{product.Name} está disponible como producto promocionado.",
                    promotion.ProductId);

                if (sent)
                {
                    _context.PromotionNotifications.Add(
                        new PromotionNotification
                        {
                            PromotionId = promotion.Id,
                            UserId = userId,
                            SentAt = DateTime.UtcNow
                        });

                    await _context.SaveChangesAsync();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Error enviando push de promoción " +
                    $"{promotion.Id} al usuario {userId}: {ex.Message}");
            }
        }

        // ============================================================
        // 2. CORREOS PROMOCIONALES
        // ============================================================

        var customers = await _context.Users
            .AsNoTracking()
            .Where(u =>
                u.Role == "CUSTOMER" &&
                u.PromotionsAuthorized &&
                !string.IsNullOrWhiteSpace(u.Email))
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.Name
            })
            .ToListAsync();

        if (customers.Count == 0)
        {
            Console.WriteLine(
                $"Promoción {promotion.Id}: no hay clientes " +
                "autorizados para recibir correos.");
            return;
        }

        // URL local para las pruebas actuales.
        // En producción deberá apuntar al dominio real del frontend.
        var productUrl =
            $"http://127.0.0.1:5173/shop?productId={product.Id}";

        var safeTitle =
            System.Net.WebUtility.HtmlEncode(promotion.Title);

        var safeDescription =
            System.Net.WebUtility.HtmlEncode(
                promotion.Description ?? "");

        var safeProductName =
            System.Net.WebUtility.HtmlEncode(product.Name);

        var safeProductImage =
            System.Net.WebUtility.HtmlEncode(
                product.ImageUrl ?? "");

        var productPrice =
            product.Price.ToString("C", new System.Globalization.CultureInfo("es-CO"));

        var html = $"""
        <!DOCTYPE html>
        <html lang="es">
        <head>
            <meta charset="UTF-8">
            <meta name="viewport" content="width=device-width, initial-scale=1.0">
            <title>{safeTitle}</title>
        </head>
        <body style="margin:0;padding:0;background:#f5f5f5;font-family:Arial,Helvetica,sans-serif;">
            <div style="max-width:600px;margin:30px auto;background:#ffffff;border-radius:12px;overflow:hidden;box-shadow:0 4px 18px rgba(0,0,0,0.10);">

                <div style="padding:24px;text-align:center;background:#f4e7e9;">
                    <h1 style="margin:0;color:#9f6570;font-size:26px;">
                        🔥 Producto promocionado
                    </h1>
                </div>

                {(string.IsNullOrWhiteSpace(product.ImageUrl)
                    ? ""
                    : $"""
                    <div style="text-align:center;padding:24px 24px 0;">
                        <img
                            src="{safeProductImage}"
                            alt="{safeProductName}"
                            style="max-width:280px;max-height:280px;border-radius:10px;object-fit:contain;"
                        />
                    </div>
                    """)}

                <div style="padding:24px;">
                    <h2 style="margin-top:0;color:#333;">
                        {safeProductName}
                    </h2>

                    <h3 style="color:#9f6570;">
                        {safeTitle}
                    </h3>

                    {(string.IsNullOrWhiteSpace(promotion.Description)
                        ? ""
                        : $"""
                        <p style="color:#555;line-height:1.6;">
                            {safeDescription}
                        </p>
                        """)}

                    <p style="font-size:22px;font-weight:bold;color:#222;">
                        {productPrice}
                    </p>

                    <div style="text-align:center;margin-top:28px;">
                        <a
                            href="{productUrl}"
                            style="display:inline-block;padding:14px 28px;background:#9f6570;color:#ffffff;text-decoration:none;border-radius:8px;font-weight:bold;"
                        >
                            Ver producto
                        </a>
                    </div>
                </div>

                <div style="padding:18px;text-align:center;background:#fafafa;color:#888;font-size:12px;">
                    Marketplace
                </div>

            </div>
        </body>
        </html>
        """;

        foreach (var customer in customers)
        {
            try
            {
                await _emailService.SendAsync(
                    customer.Email,
                    $"🔥 {promotion.Title} - {product.Name}",
                    html);

                Console.WriteLine(
                    $"Correo de promoción {promotion.Id} enviado a " +
                    $"{customer.Email}");
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Error enviando correo de promoción " +
                    $"{promotion.Id} a {customer.Email}: {ex.Message}");
            }
        }
    }
}
