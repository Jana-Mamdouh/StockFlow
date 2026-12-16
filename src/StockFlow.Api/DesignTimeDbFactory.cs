using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using StockFlow.Infrastructure;

// Enables dotnet ef without running the web host or requiring a seeded admin.
public sealed class DesignTimeDbFactory : IDesignTimeDbContextFactory<AppDb>
{
    public AppDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Db")
            ?? "Server=localhost,1433;Database=StockFlow;Integrated Security=True;TrustServerCertificate=True";
        return new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlServer(connection).Options);
    }
}
