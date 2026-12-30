using ATOGRegistration.Payment.Data;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Entities;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>Where the unpaid fees of several records stand, for lists and for buttons that need settled fees.</summary>
    public class PaymentStateTests : IDisposable
    {
        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private async Task AddAsync(string subjectId, string purpose, PayStatus status, int minutesAgo, string? receipt = null, string? message = null)
        {
            using var scope = _host.Scope();
            var db = _host.Get<PaymentDbContext>(scope);
            db.utblPayTransactions.Add(new utblPayTransaction
            {
                OrderId = "ORD" + Guid.NewGuid().ToString("N")[..10],
                ServiceCode = "SVC",
                SubjectId = subjectId,
                Purpose = purpose,
                PayerUserId = "citizen1",
                PayerName = "Applicant",
                Amount = 100,
                Status = status,
                IsOffline = receipt != null,
                BankReference = receipt,
                StatusMessage = message,
                CreatedOn = DateTime.UtcNow.AddMinutes(-minutesAgo)
            });
            await db.SaveChangesAsync();
        }

        [Fact]
        public async Task Each_record_shows_its_most_pressing_unpaid_fee()
        {
            // Failed online, then a bank receipt rejected: the receipt is what to fix
            await AddAsync("a", "payment", PayStatus.Failed, 30);
            await AddAsync("a", "payment", PayStatus.Rejected, 10, "BR-1", "Amount differs");
            // Awaiting verification
            await AddAsync("b", "payment", PayStatus.AwaitingVerification, 5, "BR-2");
            // Paid after a failed try: nothing to say
            await AddAsync("c", "payment", PayStatus.Failed, 20);
            await AddAsync("c", "payment", PayStatus.Success, 10);
            // One fee paid, another cancelled
            await AddAsync("d", "payment", PayStatus.Success, 20);
            await AddAsync("d", "renewal", PayStatus.Cancelled, 5);
            // Never reached the gateway
            await AddAsync("e", "payment", PayStatus.Created, 1);

            using var scope = _host.Scope();
            var states = await _host.Get<IPaymentService>(scope).GetPaymentStatesAsync(new[] { "a", "b", "c", "d", "e", "none" });

            Assert.Equal(new[] { "a", "b", "d" }, states.Keys.OrderBy(k => k));
            Assert.Equal((SubjectPaymentStates.ReceiptRejected, "BR-1", "Amount differs"), (states["a"].State, states["a"].ReceiptNumber, states["a"].Remarks));
            Assert.Equal(SubjectPaymentStates.AwaitingVerification, states["b"].State);
            Assert.Equal((SubjectPaymentStates.Cancelled, "renewal"), (states["d"].State, states["d"].Purpose));
            Assert.Equal("danger", SubjectPaymentStates.Color(states["a"].State));
        }
    }
}
