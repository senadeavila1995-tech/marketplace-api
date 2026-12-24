using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Marketplace.API.Data;
using Marketplace.API.DTOs.Push;
using Marketplace.API.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PushSubscriptionsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;

    public PushSubscriptionsController(
        AppDbContext context,
        IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    [HttpGet("public-key")]
    [AllowAnonymous]
    public IActionResult GetPublicKey()
    {
        var publicKey = _configuration["Vapid:PublicKey"];

        if (string.IsNullOrWhiteSpace(publicKey))
            return StatusCode(500, "La clave pública VAPID no está configurada.");

        return Ok(new { publicKey });
    }

    [HttpGet("status")]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> GetStatus(
        [FromQuery] string endpoint,
        CancellationToken cancellationToken)
    {
        if (!IsValidPushEndpoint(endpoint))
            return BadRequest("El endpoint es obligatorio.");

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var endpointHash = HashEndpoint(endpoint);

        var active = await _context.PushSubscriptions.AnyAsync(
            s => s.UserId == userId &&
                 s.EndpointHash == endpointHash &&
                 s.IsActive,
            cancellationToken);

        return Ok(new { active });
    }

    [HttpPost]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> Subscribe(
        [FromBody] PushSubscriptionDto dto,
        CancellationToken cancellationToken)
    {
        if (!IsValidPushEndpoint(dto.Endpoint) ||
            !IsValidPushKeys(dto.P256dh, dto.Auth))
        {
            return BadRequest("La suscripción Push está incompleta.");
        }

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var now = DateTime.UtcNow;
        var endpointHash = HashEndpoint(dto.Endpoint);

        var existing = await _context.PushSubscriptions
            .FirstOrDefaultAsync(
                s => s.EndpointHash == endpointHash,
                cancellationToken);

        if (existing != null)
        {
            if (existing.UserId != userId)
                return Conflict("Este navegador ya tiene una suscripción asociada a otra cuenta.");

            UpdateSubscription(existing, dto, now);
            await _context.SaveChangesAsync(cancellationToken);

            return Ok(new { message = "Suscripción Push actualizada." });
        }

        var subscription = new PushSubscription
        {
            UserId = userId,
            Endpoint = dto.Endpoint,
            EndpointHash = endpointHash,
            P256dh = dto.P256dh,
            Auth = dto.Auth,
            CreatedAt = now,
            LastSeenAt = now,
            IsActive = true
        };

        _context.PushSubscriptions.Add(subscription);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicateKey(ex))
        {
            _context.Entry(subscription).State = EntityState.Detached;

            var concurrent = await _context.PushSubscriptions
                .FirstOrDefaultAsync(
                    s => s.EndpointHash == endpointHash,
                    cancellationToken);

            if (concurrent == null)
                throw;

            if (concurrent.UserId != userId)
                return Conflict("Este navegador ya tiene una suscripción asociada a otra cuenta.");

            UpdateSubscription(concurrent, dto, DateTime.UtcNow);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Ok(new { message = "Suscripción Push registrada." });
    }

    [HttpDelete]
    [Authorize(Roles = "CUSTOMER")]
    public async Task<IActionResult> Unsubscribe(
        [FromBody] PushSubscriptionDto dto,
        CancellationToken cancellationToken)
    {
        if (!IsValidPushEndpoint(dto.Endpoint))
            return BadRequest("El endpoint es obligatorio.");

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var endpointHash = HashEndpoint(dto.Endpoint);

        var subscription = await _context.PushSubscriptions
            .FirstOrDefaultAsync(
                s => s.EndpointHash == endpointHash &&
                     s.UserId == userId,
                cancellationToken);

        if (subscription == null)
            return Ok(new { message = "Suscripción no encontrada." });

        subscription.IsActive = false;
        subscription.LastSeenAt = null;

        await _context.SaveChangesAsync(cancellationToken);

        return Ok(new { message = "Suscripción Push desactivada." });
    }

    private static bool IsValidPushKeys(string? p256dh, string? auth)
    {
        if (!TryDecodeBase64Url(p256dh, out var publicKey) ||
            !TryDecodeBase64Url(auth, out var authSecret))
        {
            return false;
        }

        return IsValidP256PublicKey(publicKey) &&
               authSecret.Length == 16;
    }

    private static bool IsValidP256PublicKey(byte[] publicKey)
    {
        if (publicKey.Length != 65 || publicKey[0] != 0x04)
            return false;

        try
        {
            using var ecdh = ECDiffieHellman.Create();

            ecdh.ImportParameters(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint
                {
                    X = publicKey[1..33],
                    Y = publicKey[33..65]
                }
            });

            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

        private static bool TryDecodeBase64Url(
        string? value,
        out byte[] decoded)
    {
        decoded = Array.Empty<byte>();

        if (string.IsNullOrWhiteSpace(value) ||
            !System.Text.RegularExpressions.Regex.IsMatch(
                value,
                @"\A[A-Za-z0-9_-]+\z"))
        {
            return false;
        }

        // Una longitud con resto 1 no puede representar Base64 válido.
        if (value.Length % 4 == 1)
            return false;

        try
        {
            var base64 = value
                .Replace('-', '+')
                .Replace('_', '/');

            base64 += new string('=', (4 - base64.Length % 4) % 4);

            decoded = Convert.FromBase64String(base64);

            // Exigir una representación Base64URL canónica sin padding.
            var canonical = Convert.ToBase64String(decoded)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');

            return string.Equals(
                canonical,
                value,
                StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            decoded = Array.Empty<byte>();
            return false;
        }
    }
    private static bool IsValidPushEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) ||
            !string.Equals(endpoint, endpoint.Trim(), StringComparison.Ordinal) ||
            endpoint.Contains('#'))
        {
            return false;
        }

        return Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
               uri.Scheme == Uri.UriSchemeHttps &&
               !string.IsNullOrWhiteSpace(uri.Host) &&
               string.IsNullOrEmpty(uri.UserInfo);
    }

        private static bool IsDuplicateKey(Exception exception)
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
    private bool TryGetUserId(out int userId)
    {
        var claim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(claim, out userId);
    }

    private static string HashEndpoint(string endpoint)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(endpoint));
        return Convert.ToHexString(bytes);
    }

    private static void UpdateSubscription(
        PushSubscription subscription,
        PushSubscriptionDto dto,
        DateTime now)
    {
        subscription.Endpoint = dto.Endpoint;
        subscription.P256dh = dto.P256dh;
        subscription.Auth = dto.Auth;
        subscription.IsActive = true;
        subscription.LastSeenAt = now;
    }
}
