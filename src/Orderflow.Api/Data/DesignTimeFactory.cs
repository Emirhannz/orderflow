using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Orderflow.Data;

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<OrderflowDb>
{
    public OrderflowDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Orderflow")
            ?? "Host=127.0.0.1;Database=fulfillment_desk;Username=orderflow";
        return new OrderflowDb(new DbContextOptionsBuilder<OrderflowDb>().UseNpgsql(connection).Options);
    }
}
