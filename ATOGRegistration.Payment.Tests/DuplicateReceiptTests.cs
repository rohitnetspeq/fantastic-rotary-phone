using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Payment.Interfaces;
using ATOGRegistration.Payment.Models.Dtos;

namespace ATOGRegistration.Payment.Tests
{
    /// <summary>A bank receipt number is used once (Payment:DuplicateReceipts), compared without spaces, '-', '/' and case.</summary>
    public class DuplicateReceiptTests
    {
        private static async Task<PaymentTestHost> HostAsync(string scope = DuplicateReceiptScopes.Global)
        {
            var host = new PaymentTestHost(o => o.DuplicateReceipts = scope);
            await host.SetUpServiceAsync();
            host.Subjects.Add("a1");
            host.Subjects.Add("a2");
            using var s = host.Scope();
            Assert.True((await host.Get<IPaymentAdminService>(s).SaveCollectPointAsync(null, new SaveCollectPointRequest
            {
                ServiceCode = "SERVICE_A", StageKey = "submit", AllowOffline = true
            }, "admin")).Success);
            return host;
        }

        private static async Task<PaymentResult<TransactionDto>> UploadAsync(PaymentTestHost host, string subjectId, string number)
        {
            var challan = await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().GenerateChallanAsync(
                new GenerateChallanRequest { SubjectId = subjectId, StageKey = "submit" }, "u1"));
            return await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().SubmitOfflineAsync(new SubmitOfflinePaymentRequest
            {
                SubjectId = subjectId, StageKey = "submit", ChallanId = challan.Data!.Id, ReceiptNumber = number, PaidOn = DateTime.Today,
                ReceiptPath = "/uploads/documents/br.pdf"
            }, "u1"));
        }

        [Fact]
        public async Task A_receipt_number_already_used_elsewhere_is_refused()
        {
            using var host = await HostAsync();
            Assert.True((await UploadAsync(host, "a1", "2627N-11001-02231")).Success);

            var again = await UploadAsync(host, "a2", " 2627n 11001/02231 ");
            Assert.False(again.Success);
            Assert.Contains("already used", again.Message);

            Assert.True((await UploadAsync(host, "a2", "2627N-11001-09999")).Success);
        }

        [Fact]
        public async Task A_rejected_receipt_number_can_be_used_again()
        {
            using var host = await HostAsync();
            var first = (await UploadAsync(host, "a1", "BR-77")).Data!;
            Assert.True((await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().VerifyOfflineAsync(
                new VerifyOfflinePaymentRequest { TransactionId = first.Id, Approve = false, Remarks = "Wrong application" }, "officer1"))).Success);

            Assert.True((await UploadAsync(host, "a2", "BR-77")).Success);
        }

        [Fact]
        public async Task A_challan_or_receipt_can_be_verified_publicly_with_the_payer_masked()
        {
            using var host = await HostAsync();
            var receipt = (await UploadAsync(host, "a1", "BR-901")).Data!;

            var challan = await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().FindProofAsync(receipt.ChallanNumber!));
            Assert.Equal(("challan", true), (challan!.Kind, challan.IsValid));
            Assert.StartsWith("Valid until", challan.State);
            Assert.DoesNotContain("Applicant User", challan.PayerName);

            var waiting = await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().FindProofAsync("br-901"));
            Assert.Equal(("payment", "Bank receipt being verified", false), (waiting!.Kind, waiting.State, waiting.IsValid));
            Assert.Null(await host.WithAsync(sp => sp.GetRequiredService<IPaymentService>().FindProofAsync("nothing-like-this")));
            Assert.Equal("Ra•••• Sh••••", ATOGRegistration.Payment.Services.PayerDetails.Mask("Ramesh Sharma"));
        }

        [Fact]
        public async Task The_check_can_be_switched_off()
        {
            using var host = await HostAsync(DuplicateReceiptScopes.Off);
            Assert.True((await UploadAsync(host, "a1", "BR-5")).Success);
            Assert.True((await UploadAsync(host, "a2", "BR-5")).Success);
        }
    }
}
