using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Definitions;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;

namespace ATOGRegistration.Workflow.Tests.Infrastructure
{
    /// <summary>
    /// Real engine + services over SQLite in-memory, with fake host adapters.
    /// Each call to <see cref="Scope"/> gives fresh scoped services (like a new HTTP request).
    /// </summary>
    public sealed class WorkflowTestHost : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _provider;

        public FakeSubjectProvider Subjects { get; } = new();
        public FakeDirectory Directory { get; } = new();
        public FakeFormCatalog Forms { get; } = new();
        public FakeMigrationSource Migration { get; } = new();
        public FakeNotifier Notifier { get; } = new();
        public FakeSubjectFields Fields { get; } = new();
        public FakeSubjectAnswers Answers { get; } = new();

        /// <param name="configure">Extra registrations after the defaults (e.g. a built-in directory replacing the fake).</param>
        public WorkflowTestHost(bool withNotifier = true, Action<IServiceCollection, SqliteConnection>? configure = null)
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddWorkflow(options => options
                .UseSqlite(_connection)
                .ReplaceService<IModelCustomizer, SqliteModelCustomizer>());
            services.AddSingleton<IWorkflowSubjectProvider>(Subjects);
            services.AddSingleton<IWorkflowDirectory>(Directory);
            services.AddSingleton<IWorkflowFormCatalog>(Forms);
            services.AddSingleton<IWorkflowMigrationSource>(Migration);
            services.AddSingleton<IWorkflowSubjectFields>(Fields);
            services.AddSingleton<IWorkflowSubjectAnswers>(Answers);
            if (withNotifier)
                services.AddSingleton<IWorkflowNotifier>(Notifier);
            configure?.Invoke(services, _connection);
            _provider = services.BuildServiceProvider();

            using var scope = _provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<WorkflowDbContext>().Database.EnsureCreated();
        }

        public IServiceScope Scope() => _provider.CreateScope();

        public T Get<T>(IServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

        /// <summary>Creates, publishes and binds a workflow to a new service. Returns the service code.</summary>
        public async Task<string> PublishServiceAsync(string definitionJson, string code = "TEST_SERVICE") =>
            (await PublishServiceWithIdAsync(definitionJson, code)).Code;

        public async Task<(string Code, Guid Id)> PublishServiceWithIdAsync(string definitionJson, string code = "TEST_SERVICE")
        {
            using var scope = Scope();
            var definitions = Get<IWorkflowDefinitionService>(scope);

            var created = await definitions.CreateAsync(new CreateDefinitionRequest
            {
                Code = code + "_WF",
                Name = code + " workflow",
                DefinitionJson = definitionJson
            }, Admin);
            Assert.True(created.Success, created.Message);

            var published = await definitions.PublishAsync(created.Data!.Id, Admin);
            Assert.True(published.Success, published.Message);

            var service = await Get<IWorkflowServiceCatalog>(scope).CreateAsync(new SaveServiceRequest
            {
                Code = code,
                Name = code,
                WorkflowCode = code + "_WF",
                UseWorkflowEngine = true
            }, Admin);
            Assert.True(service.Success, service.Message);

            return (code, service.Data!.Id);
        }

        public async Task<List<utblWfTask>> OpenTasksAsync(string subjectId)
        {
            using var scope = Scope();
            return await Get<WorkflowDbContext>(scope).utblWfTasks
                .Where(t => t.Instance.SubjectId == subjectId
                    && (t.Status == Models.Enums.WfTaskStatus.Pending || t.Status == Models.Enums.WfTaskStatus.Claimed || t.Status == Models.Enums.WfTaskStatus.Waiting))
                .OrderBy(t => t.CreatedOn)
                .ToListAsync();
        }

        public async Task<utblWfTask> SingleOpenTaskAsync(string subjectId)
        {
            var tasks = await OpenTasksAsync(subjectId);
            return Assert.Single(tasks);
        }

        public async Task<utblWfInstance> InstanceAsync(string subjectId)
        {
            using var scope = Scope();
            return await Get<WorkflowDbContext>(scope).utblWfInstances.SingleAsync(i => i.SubjectId == subjectId);
        }

        public static WorkflowActor Actor(string userId) => new() { UserId = userId, DisplayName = userId };

        public static WorkflowActor Admin => Actor("admin");

        public void Dispose()
        {
            _provider.Dispose();
            _connection.Dispose();
        }

        /// <summary>SQLite has no GETUTCDATE() or rowversion; strip SQL Server specifics for tests.</summary>
        private sealed class SqliteModelCustomizer : RelationalModelCustomizer
        {
            public SqliteModelCustomizer(ModelCustomizerDependencies dependencies) : base(dependencies)
            {
            }

            public override void Customize(ModelBuilder modelBuilder, DbContext context)
            {
                base.Customize(modelBuilder, context);
                foreach (var entity in modelBuilder.Model.GetEntityTypes())
                {
                    foreach (var property in entity.GetProperties())
                    {
                        if (property.GetDefaultValueSql() != null)
                            property.SetDefaultValueSql(null);

                        if (property.Name == "RowVersion")
                        {
                            property.ValueGenerated = ValueGenerated.Never;
                            property.IsConcurrencyToken = false;
                        }
                    }
                }
            }
        }
    }
}
