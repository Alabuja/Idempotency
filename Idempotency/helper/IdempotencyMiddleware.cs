
using Idempotency.Data.Entities;
using Idempotency.Data;
using Microsoft.EntityFrameworkCore;

namespace Idempotency.helper
{
    public class IdempotencyMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly IdempotencyOptions _options;

        public IdempotencyMiddleware(RequestDelegate next, IdempotencyOptions options)
        {
            _next = next;
            _options = options;
        }

        public async Task InvokeAsync(HttpContext context, AppDbContext db)
        {
            var method = context.Request.Method;
            if (!_options.AppliesTo(method))
            {
                await _next(context);
                return;
            }

            if (!context.Request.Headers.TryGetValue(_options.HeaderName, out var keyValues))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync($"Missing {_options.HeaderName} header.");
                return;
            }

            var key = keyValues.ToString().Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync($"{_options.HeaderName} cannot be empty.");
                return;
            }

            var path = context.Request.Path.ToString();

            var existing = await db.IdempotentRequests
                .AsNoTracking()
                .Where(x => x.Key == key)
                .FirstOrDefaultAsync(context.RequestAborted);

            if (existing is not null)
            {
                await WriteStoredResponse(context, existing);
                return;
            }

            var originalBody = context.Response.Body;
            await using var memStream = new MemoryStream();
            context.Response.Body = memStream;

            try
            {
                await _next(context);

                memStream.Position = 0;
                var bodyBytes = memStream.ToArray();
                var status = context.Response.StatusCode;
                var contentType = context.Response.ContentType;

                var record = new IdempotentRequest
                {
                    Key = key,
                    Method = method,
                    Path = path,
                    RequestHash = "",
                    StatusCode = status,
                    ContentType = contentType,
                    Body = bodyBytes,
                    CreatedAtUtc = DateTime.UtcNow,
                    ExpiresAtUtc = _options.Ttl is null ? null : DateTime.UtcNow.Add(_options.Ttl.Value)
                };

                db.IdempotentRequests.Add(record);

                try
                {
                    await db.SaveChangesAsync(context.RequestAborted);
                }
                catch (DbUpdateException)
                {
                    var stored = await db.IdempotentRequests
                        .AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Key == key, context.RequestAborted);

                    if (stored is not null)
                    {
                        await WriteStoredResponse(context, stored);
                        return;
                    }
                }

                memStream.Position = 0;
                await memStream.CopyToAsync(originalBody, context.RequestAborted);
            }
            finally
            {
                context.Response.Body = originalBody;
            }
        }

        private static async Task WriteStoredResponse(HttpContext context, IdempotentRequest stored)
        {
            context.Response.StatusCode = stored.StatusCode;
            if (!string.IsNullOrEmpty(stored.ContentType))
                context.Response.ContentType = stored.ContentType;

            if (stored.Body is { Length: > 0 })
                await context.Response.Body.WriteAsync(stored.Body, 0, stored.Body.Length, context.RequestAborted);
        }
    }
}