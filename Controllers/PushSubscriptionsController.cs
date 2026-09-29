using System.Security.Claims;
using Marketplace.API.Data;
using Marketplace.API.DTOs.Push;
using Marketplace.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PushSubscriptionsController : ControllerBase
{
    private readonly AppDbContext _context;

    public PushSubscriptionsController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet("public-key")]
    [AllowAnonymous]
    public IActionResult GetPublicKey()
    {
        var publicKey = HttpContext.RequestServices
            .GetRequiredService<IConfiguration>()["Vapid:PublicKey"];

        if (string.IsNullOrWhiteSpace(publicKey))
        {
            return StatusCode(
                500,
                "La clave pública VAPID no está configurada.");
        }

        return Ok(new
        {
            publicKey
        });
    }

    [HttpPost]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> Subscribe(
        PushSubscriptionDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Endpoint) ||
            string.IsNullOrWhiteSpace(dto.P256dh) ||
            string.IsNullOrWhiteSpace(dto.Auth))
        {
            return BadRequest(
                "La suscripción Push está incompleta.");
        }

        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (userIdClaim == null ||
            !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var now = DateTime.UtcNow;

        var existing = await _context.PushSubscriptions
            .FirstOrDefaultAsync(s => s.Endpoint == dto.Endpoint);

        if (existing != null)
        {
            existing.UserId = userId;
            existing.P256dh = dto.P256dh;
            existing.Auth = dto.Auth;
            existing.IsActive = true;
            existing.LastSeenAt = now;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Suscripción Push actualizada."
            });
        }

        var subscription = new PushSubscription
        {
            UserId = userId,
            Endpoint = dto.Endpoint,
            P256dh = dto.P256dh,
            Auth = dto.Auth,
            CreatedAt = now,
            LastSeenAt = now,
            IsActive = true
        };

        _context.PushSubscriptions.Add(subscription);

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Suscripción Push registrada."
        });
    }

    [HttpPost("heartbeat")]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> Heartbeat()
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (userIdClaim == null ||
            !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var now = DateTime.UtcNow;

        var subscriptions = await _context.PushSubscriptions
            .Where(s =>
                s.UserId == userId &&
                s.IsActive)
            .ToListAsync();

        foreach (var subscription in subscriptions)
        {
            subscription.LastSeenAt = now;
        }

        await _context.SaveChangesAsync();

        return Ok(new
        {
            connected = true,
            lastSeenAt = now
        });
    }

    [HttpDelete]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> Unsubscribe(
        PushSubscriptionDto dto)
    {
        var userIdClaim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (userIdClaim == null ||
            !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var subscription = await _context.PushSubscriptions
            .FirstOrDefaultAsync(
                s => s.Endpoint == dto.Endpoint &&
                     s.UserId == userId);

        if (subscription == null)
        {
            return Ok(new
            {
                message = "Suscripción no encontrada."
            });
        }

        subscription.IsActive = false;
        subscription.LastSeenAt = null;

        await _context.SaveChangesAsync();

        return Ok(new
        {
            message = "Suscripción Push desactivada."
        });
    }
}
