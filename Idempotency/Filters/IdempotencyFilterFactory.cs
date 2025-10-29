using Microsoft.AspNetCore.Mvc.Filters;
using Idempotency.Data;

namespace Idempotency.Filters;

public sealed class IdempotencyFilterFactory : IFilterFactory
{
    private readonly int _minutes;
    private readonly string _headerName;
    private readonly bool _enforceHash;

    public IdempotencyFilterFactory(int cacheTimeInMinutes, string headerName, bool enforceRequestHash = true)
    {
        _minutes = cacheTimeInMinutes;
        _headerName = headerName;
        _enforceHash = enforceRequestHash;
    }

    public bool IsReusable => false;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
    {
        var db = serviceProvider.GetRequiredService<AppDbContext>();
        return new IdempotencyFilter(db, TimeSpan.FromMinutes(_minutes), _headerName, _enforceHash);
    }
}
