using System.Security.Claims;
using Marketplace.API.Data;
using Marketplace.API.DTOs.Promotions;
using Marketplace.API.Models;
using Marketplace.API.Services;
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

    public PromotionsController(
        AppDbContext context,
        WebPushService pushService)
    {
        _context = context;
        _pushService = pushService;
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
                product.Name);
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
                product.Name);
        }

        return Ok(promotion);
    }

    private async Task NotifyPromotionToSubscribedUsersAsync(
        Promotion promotion,
        string productName)
    {
        var userIds = await _context.PushSubscriptions
            .Where(s => s.IsActive)
            .Select(s => s.UserId)
            .Distinct()
            .ToListAsync();

        if (userIds.Count == 0)
        {
            return;
        }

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
                await _pushService.SendToUserAsync(
                    userId,
                    "🔥 Producto promocionado",
                    $"{productName} está disponible como producto promocionado.",
                    promotion.ProductId);

                _context.PromotionNotifications.Add(
                    new PromotionNotification
                    {
                        PromotionId = promotion.Id,
                        UserId = userId,
                        SentAt = DateTime.UtcNow
                    });

                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Error enviando promoción {promotion.Id} " +
                    $"al usuario {userId}: {ex.Message}");
            }
        }
    }

    // ========================
    // DELETE
    // ========================
    [Authorize(Roles = "ADMIN")]
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var promotion = await _context.Promotions
            .FirstOrDefaultAsync(p => p.Id == id);

        if (promotion == null)
            return NotFound("Promoción no encontrada.");

        _context.Promotions.Remove(promotion);

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Promoción eliminada correctamente."
        });
    }
}
