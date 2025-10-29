using Idempotency.Data;

namespace Idempotency.helper;

public static class IdempotencyExtensions
{
    public static IApplicationBuilder UseIdempotency(this IApplicationBuilder app, Action<IdempotencyOptions>? configure = null)
    {
        var opts = new IdempotencyOptions();
        configure?.Invoke(opts);
        return app.Use(async (ctx, next) =>
        {
            var mw = new IdempotencyMiddleware(next, opts);
            await mw.InvokeAsync(ctx, ctx.RequestServices.GetRequiredService<AppDbContext>());
        });
    }
}
