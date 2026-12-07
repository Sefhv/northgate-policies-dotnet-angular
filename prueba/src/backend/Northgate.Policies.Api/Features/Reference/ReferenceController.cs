using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Northgate.Policies.Api.Infrastructure;

namespace Northgate.Policies.Api.Features.Reference;

public sealed record BusinessTypeDto(string Code, string Name, decimal RatePerThousand);

[ApiController]
[Route("api/reference")]
public sealed class ReferenceController(AppDbContext db) : ControllerBase
{
    /// <summary>EP-09: seeded business types and rates (R01-API-6).</summary>
    [HttpGet("business-types")]
    public async Task<IReadOnlyList<BusinessTypeDto>> GetBusinessTypes(CancellationToken ct)
    {
        var types = await db.BusinessTypes.AsNoTracking().ToListAsync(ct);
        return types
            .OrderBy(t => t.RatePerThousand)
            .Select(t => new BusinessTypeDto(t.Code, t.Name, t.RatePerThousand))
            .ToList();
    }
}
