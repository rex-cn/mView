using EvidenceIngest.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace EvidenceIngest.Tests.Database;

public static class EvidenceStoreTestFactory
{
    public static EvidenceStore Create()
    {
        var options = new DbContextOptionsBuilder<EvidenceDbContext>().UseInMemoryDatabase($"EvidenceIngest-{Guid.NewGuid():N}").Options;
        var dbContext = new EvidenceDbContext(options);
        return new EvidenceStore(dbContext, new Uuid7Generator(), NullLogger<EvidenceStore>.Instance);
    }
}
