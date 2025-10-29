using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Idempotency.Data;
using Idempotency.Data.Entities;

namespace Idempotency.Filters;

/// <summary>
/// EF-backed idempotency as an action filter.
/// Persists responses in IdempotentRequests and replays on duplicate keys.
/// </summary>
public class IdempotencyFilter : IAsyncActionFilter
{
    private readonly AppDbContext _dbContext;
    private readonly TimeSpan _ttl;
    private readonly string _headerName;
    private readonly bool _enforceRequestHash;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    /// <param name="ttl">How long to keep the stored response</param>
    /// <param name="headerName">Header carrying the idempotency key</param>
    /// <param name="enforceRequestHash">If true, reuse of the same key with a different payload returns 409</param>
    public IdempotencyFilter(
        AppDbContext dbContext,
        TimeSpan ttl,
        string headerName = "Idempotency-Key",
        bool enforceRequestHash = true)
    {
        _dbContext = dbContext;
        _ttl = ttl;
        _headerName = headerName;
        _enforceRequestHash = enforceRequestHash;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var req = context.HttpContext.Request;

        // Only apply to mutating verbs
        if (!HttpMethods.IsPost(req.Method) &&
            !HttpMethods.IsPut(req.Method) &&
            !HttpMethods.IsPatch(req.Method) &&
            !HttpMethods.IsDelete(req.Method))
        {
            await next();
            return;
        }

        // Parse Idempotency key
        if (!req.Headers.TryGetValue(_headerName, out var keyValues) ||
            !Guid.TryParse(keyValues.ToString(), out var keyGuid))
        {
            context.Result = new BadRequestObjectResult($"Invalid or missing {_headerName} header");
            return;
        }
        var key = keyGuid.ToString("N");
        var path = req.Path.ToString();

        // Compute a request hash (route + query + body) to guard against key reuse with different payloads
        string? requestHash = await ComputeRequestHashAsync(req);

        // 1) Try replay from DB
        var existing = await _dbContext.IdempotentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, context.HttpContext.RequestAborted);

        if (existing is not null)
        {
            // If enforcing payload match, ensure same hash
            if (_enforceRequestHash && !string.IsNullOrEmpty(existing.RequestHash) && existing.RequestHash != requestHash)
            {
                context.Result = new ConflictObjectResult("Idempotency key was used with a different request payload.");
                return;
            }

            // Expiry check (optional)
            if (existing.ExpiresAtUtc is null || existing.ExpiresAtUtc > DateTime.UtcNow)
            {
                context.Result = BuildResult(existing);
                return;
            }
            // else: treat as missing and proceed to regenerate & overwrite below
        }

        // 2) Execute the action
        var executed = await next();

        // 3) Capture common result types & persist (2xx only)
        int status;
        string? contentType;
        byte[] bodyBytes;

        if (executed.Result is ObjectResult obj && (obj.StatusCode is null or >= 200 and < 300))
        {
            status = obj.StatusCode ?? StatusCodes.Status200OK;
            contentType = "application/json";
            var json = JsonSerializer.Serialize(obj.Value, JsonOpts);
            bodyBytes = Encoding.UTF8.GetBytes(json);
        }
        else if (executed.Result is JsonResult jsonRes)
        {
            status = StatusCodes.Status200OK;
            contentType = "application/json";
            var json = JsonSerializer.Serialize(jsonRes.Value, JsonOpts);
            bodyBytes = Encoding.UTF8.GetBytes(json);
        }
        else if (executed.Result is ContentResult content && (content.StatusCode is null or >= 200 and < 300))
        {
            status = content.StatusCode ?? StatusCodes.Status200OK;
            contentType = string.IsNullOrWhiteSpace(content.ContentType) ? "text/plain" : content.ContentType!;
            bodyBytes = Encoding.UTF8.GetBytes(content.Content ?? string.Empty);
        }
        else
        {
            // Not a supported result type (or non-2xx) — do not persist
            return;
        }

        var record = new IdempotentRequest
        {
            Key = key,
            Method = req.Method,
            Path = path,
            RequestHash = requestHash, // may be null if no body
            StatusCode = status,
            ContentType = contentType,
            Body = bodyBytes,
            CreatedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = DateTime.UtcNow.Add(_ttl)
        };

        _dbContext.IdempotentRequests.Add(record);
        try
        {
            await _dbContext.SaveChangesAsync(context.HttpContext.RequestAborted);
        }
        catch (DbUpdateException)
        {
            var stored = await _dbContext.IdempotentRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key, context.HttpContext.RequestAborted);

            if (stored is not null)
            {
                if (_enforceRequestHash && !string.IsNullOrEmpty(stored.RequestHash) && stored.RequestHash != requestHash)
                {
                    context.Result = new ConflictObjectResult("Idempotency key was used with a different request payload.");
                    return;
                }

                context.Result = BuildResult(stored);
            }
        }
    }

    private static IActionResult BuildResult(IdempotentRequest stored) =>
        new ContentResult
        {
            StatusCode = stored.StatusCode,
            ContentType = stored.ContentType ?? "application/json",
            Content = stored.Body is { Length: > 0 } ? Encoding.UTF8.GetString(stored.Body) : string.Empty
        };

    private static async Task<string?> ComputeRequestHashAsync(HttpRequest request)
    {
        var sb = new StringBuilder();
        sb.Append(request.Path.ToString());
        sb.Append('?').Append(request.QueryString.Value);

        if (request.ContentLength is > 0)
        {
            request.EnableBuffering();
            using var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            var body = await reader.ReadToEndAsync();
            request.Body.Position = 0;
            sb.Append('|').Append(body);
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        return hash;
    }
}
