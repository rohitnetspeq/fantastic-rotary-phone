using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;
using ATOGRegistration.Payment.Models.Enums;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>
    /// Payments a service's own code took (its own BillDesk SDK page, a CSC wallet…), recorded by its payment code: pending
    /// then success, a success final and counted like any payment.
    /// </summary>
    public class ExternalPaymentTests : IDisposable
    {
        private readonly PaymentTestHost _host = new();

        public void Dispose() => _host.Dispose();

        private Task<PaymentResult<TransactionDto>> RecordAsync(PayStatus status, string code = "LSRS-1001", decimal amount = 3000, string subject = "a1") =>
            _host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().RecordExternalAsync(new RecordExternalPaymentRequest
            {
                SubjectId = subject, Purpose = "application-fee", Amount = amount, Provider = "BillDesk SDK", OrderId = code,
                GatewayPaymentId = status == PayStatus.Success ? "BD-778" : null, Status = status, StageKey = "submit", AutoSubmit = true
            }, "integration:lsrs"));

        [Fact]
        public async Task A_payment_taken_by_the_service_s_own_code_settles_the_fee_once()
        {
            await _host.SetUpServiceAsync();
            _host.Subjects.Add("a1");
            _host.Subjects.Add("a2");

            var pending = await RecordAsync(PayStatus.Pending);
            Assert.True(pending.Success, pending.Message);
            Assert.Equal((PayStatus.Pending, PayGateway.External, "BillDesk SDK"), (pending.Data!.Status, pending.Data.Gateway, pending.Data.ExternalProvider));
            Assert.Empty(_host.Succeeded.Calls);

            // The callback and the pending-payments job may both report the success: the fee is settled once
            var paid = await RecordAsync(PayStatus.Success);
            Assert.Equal(PayStatus.Success, paid.Data!.Status);
            Assert.Equal(PayStatus.Success, (await RecordAsync(PayStatus.Failed)).Data!.Status);
            var call = Assert.Single(_host.Succeeded.Calls);
            Assert.Equal(("a1", "application-fee", 3000m, "BD-778", true, "submit"), (call.SubjectId, call.Purpose, call.Amount, call.GatewayPaymentId, call.AutoSubmit, call.StageKey));

            // The same code for another application, or another amount, is refused
            Assert.Equal(PaymentErrorCode.Conflict, (await RecordAsync(PayStatus.Success, subject: "a2")).ErrorCode);
            Assert.True((await RecordAsync(PayStatus.Pending, code: "LSRS-1002", amount: 1500)).Success);
            Assert.Contains("was recorded for", (await RecordAsync(PayStatus.Success, code: "LSRS-1002", amount: 3500)).Message);
            Assert.Equal(PaymentErrorCode.Validation, (await RecordAsync((PayStatus)99)).ErrorCode);
        }
    }
}
