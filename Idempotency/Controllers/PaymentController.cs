using Idempotency.Attributes;
using Microsoft.AspNetCore.Mvc;

namespace Idempotency.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PaymentController : ControllerBase
    {
        public record CreatePaymentRequest(decimal Amount, string Currency);

        [HttpPost]
        [Idempotent(30)]
        public IActionResult Create([FromBody] CreatePaymentRequest request)
        {
            var id = Guid.NewGuid().ToString("N");
            return CreatedAtAction(nameof(Get), new { id }, new
            {
                id,
                source = "action-filter",
                status = "processed",
                amount = request.Amount,
                currency = request.Currency
            });
        }

        [HttpGet("{id}")]
        public IActionResult Get(string id) => Ok(new { id, source = "action-filter", status = "processed" });
    }
}
