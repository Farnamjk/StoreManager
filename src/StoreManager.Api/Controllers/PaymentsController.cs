using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

/// <summary>
/// Payments ride on the order routes: pay / refund / list payments for one order.
/// The gateway is the sandbox provider by default (see IPaymentGateway);
/// a real provider plugs in without changing these endpoints.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/orders")]
[Route("api/orders")]
[Authorize]
public class PaymentsController(IPaymentService service) : ControllerBase
{
    /// <summary>Charges the order (authorize + capture) and marks it Paid.</summary>
    [HttpPost("{id:int}/pay")]
    public async Task<ActionResult<OrderReadDto>> Pay(int id, CancellationToken ct)
        => Ok(await service.PayAsync(id, ct));

    /// <summary>Refunds a captured payment (Admin). The order is cancelled by the refund.</summary>
    [HttpPost("{id:int}/refund")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<ActionResult<OrderReadDto>> Refund(int id, CancellationToken ct)
        => Ok(await service.RefundAsync(id, ct));

    /// <summary>Payment history for one order.</summary>
    [HttpGet("{id:int}/payments")]
    public async Task<ActionResult<IReadOnlyList<PaymentReadDto>>> Payments(int id, CancellationToken ct)
        => Ok(await service.ListForOrderAsync(id, ct));
}
