using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Eventa.Api.Data;

public sealed class EventaDbContextFactory : IDesignTimeDbContextFactory<EventaDbContext>
{
    public EventaDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EventaDbContext>()
            .UseSqlite("Data Source=eventa.design.db")
            .Options;

        return new EventaDbContext(options);
    }
}
