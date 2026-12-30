using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Interfaces.Adapters;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>Real payment services over SQLite in-memory, with a scripted gateway and fake host adapters.</summary>
    public sealed class PaymentTestHost : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ServiceProvider _provider;

        public FakeSubjects Subjects { get; } = new();
        public FakeSucceededHandler Succeeded { get; } = new();
        public FakeRejectedHandler Rejected { get; } = new();
        public FakeGateway Gateway { get; } = new();

        public PaymentTestHost(Action<PaymentOptions>? configure = null)
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddPayments(options => options
                .UseSqlite(_connection)
                .ReplaceService<IModelCustomizer, SqliteModelCustomizer>());
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.Configure<PaymentOptions>(o => configure?.Invoke(o));
            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(Gateway);
            services.AddSingleton<IPaymentSubjectProvider>(Subjects);
            services.AddSingleton<IPaymentSucceededHandler>(Succeeded);
            services.AddSingleton<IOfflineReceiptRejectedHandler>(Rejected);
            _provider = services.BuildServiceProvider();

            using var scope = _provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<PaymentDbContext>().Database.EnsureCreated();
        }

        public IServiceScope Scope() => _provider.CreateScope();

        public T Get<T>(IServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

        public async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            using var scope = Scope();
            return await action(scope.ServiceProvider);
        }

        /// <summary>A merchant account (Easebuzz, served by the fake gateway) and fee lines for SERVICE_A.</summary>
        public async Task SetUpServiceAsync(params SaveFeeRuleRequest[] lines)
        {
            using var scope = Scope();
            var admin = Get<IPaymentAdminService>(scope);
            var merchant = await admin.SaveMerchantAsync(null, new SaveMerchantRequest
            {
                ServiceCode = "SERVICE_A",
                DisplayName = "Department",
                Gateway = PayGateway.Easebuzz,
                MerchantKey = "KEY",
                Secret = "SALT"
            }, "admin");
            Assert.True(merchant.Success, merchant.Message);

            foreach (var line in lines.Length > 0 ? lines : new[] { new SaveFeeRuleRequest { ServiceCode = "SERVICE_A", Label = "Application fee", Amount = 100 } })
                Assert.True((await admin.SaveFeeRuleAsync(null, line, "admin")).Success);
        }

        public async Task<utblPayTransaction> TransactionAsync(Guid id)
        {
            using var scope = Scope();
            return await Get<PaymentDbContext>(scope).utblPayTransactions.AsNoTracking().SingleAsync(t => t.Id == id);
        }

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

    public sealed class FakeSubjects : IPaymentSubjectProvider
    {
        public Dictionary<string, PaymentSubject> Subjects { get; } = new();

        /// <summary>Set to refuse paying (e.g. "Nothing is due").</summary>
        public string? Refusal { get; set; }

        public void Add(string subjectId, long districtId = 10, string? dataJson = null) =>
            Subjects[subjectId] = new PaymentSubject
            {
                SubjectId = subjectId,
                SubjectNumber = "APP-" + subjectId,
                ServiceCode = "SERVICE_A",
                DistrictID = districtId,
                DataJson = dataJson,
                Title = "Trade licence"
            };

        public Task<PaymentSubject?> GetSubjectAsync(string subjectId, string? serviceCode, CancellationToken cancellationToken = default)
        {
            var subject = Subjects.GetValueOrDefault(subjectId);
            if (subject != null && serviceCode != null)
                subject = new PaymentSubject { SubjectId = subject.SubjectId, SubjectNumber = subject.SubjectNumber, ServiceCode = serviceCode, DistrictID = subject.DistrictID, DataJson = subject.DataJson };
            return Task.FromResult(subject);
        }

        public Task<PaymentPayer?> GetPayerAsync(string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<PaymentPayer?>(new PaymentPayer { UserId = userId, Name = "Citizen " + userId, Email = userId + "@example.com", Phone = "9876543210" });

        public Task<string?> CheckCanPayAsync(string subjectId, string purpose, string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Refusal);
    }

    public sealed class FakeRejectedHandler : IOfflineReceiptRejectedHandler
    {
        public List<OfflineReceiptRejected> Calls { get; } = new();

        public Task OnReceiptRejectedAsync(OfflineReceiptRejected rejection, CancellationToken cancellationToken = default)
        {
            Calls.Add(rejection);
            return Task.CompletedTask;
        }
    }

    public sealed class FakeSucceededHandler : IPaymentSucceededHandler
    {
        public List<PaymentSucceeded> Calls { get; } = new();
        public int FailTimes { get; set; }

        public Task OnPaymentSucceededAsync(PaymentSucceeded payment, CancellationToken cancellationToken = default)
        {
            if (FailTimes > 0)
            {
                FailTimes--;
                throw new InvalidOperationException("The workflow is busy.");
            }
            Calls.Add(payment);
            return Task.CompletedTask;
        }
    }

    /// <summary>Scripted gateway: returns are "verified" when they carry ok=1; status queries answer <see cref="StatusAnswer"/>.</summary>
    public sealed class FakeGateway : IPaymentGateway
    {
        public PayGateway Gateway => PayGateway.Easebuzz;
        public GatewayOutcome StatusAnswer { get; set; } = new() { Verified = true };
        public int StatusQueries { get; private set; }
        public string? LastReturnUrl { get; private set; }

        public Task<GatewayCheckout> CreateCheckoutAsync(GatewayAccount account, utblPayTransaction transaction, CheckoutContext context, CancellationToken cancellationToken)
        {
            Assert.Equal("SALT", account.Secret);
            LastReturnUrl = context.ReturnUrl;
            return Task.FromResult(new GatewayCheckout { Mode = CheckoutModes.Redirect, Url = "https://gateway.test/pay/" + transaction.OrderId, GatewayOrderId = "G-" + transaction.OrderId });
        }

        public Task<GatewayOutcome> ReadReturnAsync(GatewayAccount account, utblPayTransaction transaction, GatewayMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(new GatewayOutcome
            {
                Verified = message.Fields.GetValueOrDefault("ok") == "1",
                Status = message.Fields.GetValueOrDefault("status") switch
                {
                    "success" => PayStatus.Success,
                    "failure" => PayStatus.Failed,
                    _ => null
                },
                OrderId = message.Fields.GetValueOrDefault("txnid") ?? transaction.OrderId,
                Amount = decimal.TryParse(message.Fields.GetValueOrDefault("amount"), out var amount) ? amount : transaction.Amount,
                GatewayPaymentId = "E-1",
                Payload = message.Fields
            });

        public Task<GatewayOutcome> QueryStatusAsync(GatewayAccount account, utblPayTransaction transaction, CancellationToken cancellationToken)
        {
            StatusQueries++;
            return Task.FromResult(new GatewayOutcome
            {
                Verified = true,
                Status = StatusAnswer.Status,
                OrderId = transaction.OrderId,
                Amount = StatusAnswer.Amount ?? transaction.Amount,
                Message = StatusAnswer.Message
            });
        }

        public Task<GatewayOutcome> ReadWebhookAsync(GatewayAccount account, GatewayMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(new GatewayOutcome
            {
                Verified = message.Headers.GetValueOrDefault("sig") == "good",
                Status = PayStatus.Success,
                OrderId = message.Fields.GetValueOrDefault("txnid"),
                Amount = decimal.Parse(message.Fields.GetValueOrDefault("amount") ?? "0")
            });
    }
}
