using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ATOGRegistration.Payment.Data
{
    /// <summary>
    /// Used only by "dotnet ef" so migrations can be generated without starting a host app.
    /// Creating a migration does not connect to the database. To apply migrations from the CLI, pass the target
    /// explicitly: dotnet ef database update --project ATOGRegistration.Payment --startup-project ATOGRegistration.Api --context PaymentDbContext --connection "..."
    /// </summary>
    public class PaymentDbContextDesignTimeFactory : IDesignTimeDbContextFactory<PaymentDbContext>
    {
        public PaymentDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("PAYMENT_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=PaymentDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

            var options = new DbContextOptionsBuilder<PaymentDbContext>()
                .UseSqlServer(connectionString)
                .Options;

            return new PaymentDbContext(options);
        }
    }
}
