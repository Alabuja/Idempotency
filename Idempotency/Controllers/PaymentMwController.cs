using Microsoft.AspNetCore.Mvc;

namespace Idempotency.Controllers
{
    [ApiController]
    [Route("api/mw/[controller]")]
    public class PaymentMwController : ControllerBase
    {
        public record CreatePaymentRequest(decimal Amount, string Currency);

        [HttpPost]
        public IActionResult Create([FromBody] CreatePaymentRequest request)
        {
            var id = Guid.NewGuid().ToString("N");
            return CreatedAtAction(nameof(Get), new { id }, new
            {
                id,
                source = "middleware",
                status = "processed",
                amount = request.Amount,
                currency = request.Currency
            });
        }

        [HttpGet("{id}")]
        public IActionResult Get(string id) => Ok(new { id, source = "middleware", status = "processed" });
    }
}
