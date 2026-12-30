using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ATOGRegistration.Workflow.Data
{
    /// <summary>
    /// Used only by "dotnet ef" so migrations can be generated without starting a host app.
    /// Creating a migration does not connect to the database. To apply migrations from the CLI, pass the target
    /// explicitly: dotnet ef database update --project ATOGRegistration.Workflow --startup-project ATOGRegistration.Api --connection "..."
    /// </summary>
    public class WorkflowDbContextDesignTimeFactory : IDesignTimeDbContextFactory<WorkflowDbContext>
    {
        public WorkflowDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("WORKFLOW_DESIGNTIME_CONNECTION")
                ?? "Server=.;Database=WorkflowDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

            var options = new DbContextOptionsBuilder<WorkflowDbContext>()
                .UseSqlServer(connectionString)
                .Options;

            return new WorkflowDbContext(options);
        }
    }
}
