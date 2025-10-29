using Idempotency.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Idempotency.Attributes;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class IdempotentAttribute : TypeFilterAttribute
{
    public IdempotentAttribute(int cacheTimeInMinutes = 60, string headerName = "Idempotency-Key")
        : base(typeof(IdempotencyFilterFactory))
    {
        Arguments = new object[] { cacheTimeInMinutes, headerName };
    }
}
