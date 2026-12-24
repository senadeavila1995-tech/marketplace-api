using Marketplace.API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.API.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize(Roles = "ADMIN")]
public class PaymentsController : ControllerBase
{
    private readonly AppDbContext _context;

    public PaymentsController(AppDbContext context)
    {
        _context = context;
    }

    // =========================
    // GET ALL PAYMENTS
    // =========================
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var payments = await _context.Payments
            .AsNoTracking()
            .Select(p => new
            {
                p.Id,
                p.OrderId,
                p.Method,
                p.Status,
                p.PaidAt,
                p.SellerId,
                p.StoreId,
                p.ReleaseDate,
                p.AdminConfirmed,
                p.EscrowStatus,
                OrderStatus = _context.Orders
                    .Where(o => o.Id == p.OrderId)
                    .Select(o => o.Status)
                    .FirstOrDefault()
            })
            .OrderByDescending(p => p.Id)
            .ToListAsync();

        return Ok(payments);
    }

    // =========================
    // =========================
    // CONFIRM PAYMENT
    // =========================
    [HttpPost("{id}/confirm")]
    public async Task<IActionResult> Confirm(int id)
    {
        // Obtener el OrderId sin conservar una entidad rastreada.
        var initialOrderId = await _context.Payments
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => (int?)p.OrderId)
            .FirstOrDefaultAsync();

        if (initialOrderId == null)
            return NotFound("Pago no encontrado");

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            // Usar el mismo bloqueo que CancelOrder().
            var lockedOrders = await _context.Orders
                .FromSqlInterpolated(
                    $"SELECT * FROM orders WHERE id = {initialOrderId.Value} FOR UPDATE"
                )
                .ToListAsync();

            var order = lockedOrders.FirstOrDefault();

            if (order == null)
            {
                await transaction.RollbackAsync();
                return BadRequest("No se encontró la orden asociada al pago");
            }

            // Volver a consultar el pago después de obtener el bloqueo.
            var payment = await _context.Payments
                .FirstOrDefaultAsync(p => p.Id == id);

            if (payment == null)
            {
                await transaction.RollbackAsync();
                return NotFound("Pago no encontrado");
            }

            if (payment.OrderId != order.Id)
            {
                await transaction.RollbackAsync();
                return BadRequest("La orden asociada al pago ha cambiado");
            }

            if (order.Status == "CANCELLED")
            {
                await transaction.RollbackAsync();
                return BadRequest("No se puede confirmar un pago de un pedido cancelado");
            }

            if (payment.EscrowStatus == "RELEASED")
            {
                await transaction.RollbackAsync();
                return BadRequest("El pago ya fue liberado");
            }

            if (payment.AdminConfirmed || payment.Status == "COMPLETED")
            {
                await transaction.RollbackAsync();
                return BadRequest("El pago ya fue confirmado");
            }

            if (payment.Status != "PENDING")
            {
                await transaction.RollbackAsync();
                return BadRequest("Solo se pueden confirmar pagos pendientes");
            }

            if (payment.Method != "NEQUI" &&
                payment.Method != "PAYPAL" &&
                payment.Method != "CASH_ON_DELIVERY")
            {
                await transaction.RollbackAsync();
                return BadRequest("Método de pago no válido");
            }

            // La confirmación representa una verificación manual
            // de que el dinero fue recibido.
            payment.AdminConfirmed = true;
            payment.Status = "COMPLETED";
            payment.PaidAt = DateTime.UtcNow;
            payment.EscrowStatus = "READY";

            var orderPayments = await _context.Payments
                .Where(p => p.OrderId == payment.OrderId)
                .ToListAsync();

            var allPaymentsConfirmed = orderPayments.All(
                p => p.AdminConfirmed && p.Status == "COMPLETED"
            );

            // No sobrescribir estados de pedidos ya despachados
            // o entregados.
            if (allPaymentsConfirmed && order.Status == "PENDING")
            {
                order.Status = "PAID";
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Pago verificado y confirmado correctamente",
                payment.Id,
                payment.OrderId,
                payment.Status,
                payment.PaidAt,
                payment.AdminConfirmed,
                payment.EscrowStatus,
                orderStatus = order.Status,
                allPaymentsConfirmed
            });
        }
        catch
        {
            await transaction.RollbackAsync();
            return StatusCode(
                500,
                "Ocurrió un error al confirmar el pago"
            );
        }
    }
    // RELEASE ESCROW
    // =========================
    [HttpPost("{id}/release")]
    public async Task<IActionResult> Release(int id)
    {
        // Obtener el pedido asociado sin conservar una entidad rastreada.
        var initialOrderId = await _context.Payments
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => (int?)p.OrderId)
            .FirstOrDefaultAsync();

        if (initialOrderId == null)
            return NotFound("Pago no encontrado");

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        try
        {
            // Compartir el bloqueo utilizado por CancelOrder y Confirm.
            var lockedOrders = await _context.Orders
                .FromSqlInterpolated(
                    $"SELECT * FROM orders WHERE id = {initialOrderId.Value} FOR UPDATE"
                )
                .ToListAsync();

            var order = lockedOrders.FirstOrDefault();

            if (order == null)
            {
                await transaction.RollbackAsync();
                return BadRequest("No se encontró el pedido asociado al pago");
            }

            // Volver a consultar el pago después de obtener el bloqueo.
            var payment = await _context.Payments
                .FirstOrDefaultAsync(p => p.Id == id);

            if (payment == null)
            {
                await transaction.RollbackAsync();
                return NotFound("Pago no encontrado");
            }

            if (payment.OrderId != order.Id)
            {
                await transaction.RollbackAsync();
                return BadRequest("La orden asociada al pago ha cambiado");
            }

            if (order.Status == "CANCELLED")
            {
                await transaction.RollbackAsync();
                return BadRequest("No se pueden liberar pagos de pedidos cancelados");
            }

            // Solo liberar fondos cuando el pedido ya fue enviado o entregado.
            if (order.Status != "SHIPPED" && order.Status != "DELIVERED")
            {
                await transaction.RollbackAsync();
                return BadRequest(
                    "No se pueden liberar fondos antes de enviar el pedido"
                );
            }

            if (!payment.AdminConfirmed || payment.Status != "COMPLETED")
            {
                await transaction.RollbackAsync();
                return BadRequest(
                    "El pago debe estar recibido y confirmado antes de liberar los fondos"
                );
            }

            if (payment.EscrowStatus == "RELEASED")
            {
                await transaction.RollbackAsync();
                return BadRequest("El escrow ya fue liberado");
            }

            if (payment.EscrowStatus != "READY")
            {
                await transaction.RollbackAsync();
                return BadRequest("El pago todavía no está listo para liberación");
            }

            payment.EscrowStatus = "RELEASED";
            payment.ReleaseDate = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Ok(new
            {
                message = "Fondos marcados como liberados correctamente",
                payment.Id,
                payment.OrderId,
                payment.Status,
                payment.EscrowStatus,
                payment.ReleaseDate
            });
        }
        catch
        {
            await transaction.RollbackAsync();
            return StatusCode(
                500,
                "Ocurrió un error al liberar el pago"
            );
        }
    }
    // GET PAYMENT BY ID
    // =========================
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var payment = await _context.Payments
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.OrderId,
                p.Method,
                p.Status,
                p.PaidAt,
                p.SellerId,
                p.StoreId,
                p.ReleaseDate,
                p.AdminConfirmed,
                p.EscrowStatus
            })
            .FirstOrDefaultAsync();

        if (payment == null)
            return NotFound("Pago no encontrado");

        return Ok(payment);
    }
}
