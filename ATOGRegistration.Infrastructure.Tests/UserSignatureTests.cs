using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services;
using ATOGRegistration.Infrastructure.Services.Licensing;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>Officers' signature and stamp images, and whose are printed on a certificate.</summary>
    public class UserSignatureTests : IDisposable
    {
        private static readonly DateTime Day = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        private readonly ApplicationDbContext _db =
            new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        private readonly UserSignatureService _service;

        public UserSignatureTests() => _service = new UserSignatureService(_db, new SafeScanner(), NullLogger<UserSignatureService>.Instance);

        public void Dispose() => _db.Dispose();

        private static string Png(byte mark) => Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, mark });

        private void Add(string content, DateTime from, DateTime? to = null)
        {
            _db.utblAppUserSignatures.Add(new utblAppUserSignature
            {
                UserId = "ro", Kind = UserSignatureKind.Signature, Image = Convert.FromBase64String(content), CreatedOn = from, ReplacedOn = to
            });
            _db.SaveChanges();
        }

        [Fact]
        public async Task A_new_image_replaces_the_one_in_use_and_keeps_it()
        {
            Assert.True((await _service.SaveAsync("ro", UserSignatureKind.Signature, Png(1), "admin")).IsSuccess);
            Assert.True((await _service.SaveAsync("ro", UserSignatureKind.Stamp, Png(2), "admin")).IsSuccess);
            Assert.True((await _service.SaveAsync("ro", UserSignatureKind.Signature, Png(3), "admin")).IsSuccess);

            var mine = await _service.GetAsync("ro");
            Assert.EndsWith(Png(3), mine.Signature!.DataUri);
            Assert.EndsWith(Png(2), mine.Stamp!.DataUri);
            Assert.Equal(3, await _db.utblAppUserSignatures.CountAsync());
            Assert.Null((await _service.GetAsync("someone-else")).Signature);
            Assert.All(_db.utblAppUserSignatures, s => Assert.Equal(("admin", s.ReplacedOn == null ? null : "admin"), (s.UploadedById, s.ReplacedById)));
            var uploaded = await _service.UploadedAsync(new[] { "ro", "someone-else" });
            Assert.Equal(2, uploaded.Count);
            Assert.Contains(("ro", UserSignatureKind.Stamp), uploaded);

            Assert.True((await _service.RemoveAsync("ro", UserSignatureKind.Signature, "admin")).IsSuccess);
            Assert.Null((await _service.GetAsync("ro")).Signature);
            Assert.Equal(3, await _db.utblAppUserSignatures.CountAsync());
            Assert.False((await _service.RemoveAsync("ro", UserSignatureKind.Signature, "admin")).IsSuccess);
        }

        [Theory]
        [InlineData("not base64!")]
        [InlineData("")]
        [InlineData("PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciLz4=")] // <svg …/>
        public async Task Only_png_and_jpg_images_are_taken(string content)
        {
            Assert.False((await _service.SaveAsync("ro", UserSignatureKind.Signature, content, "admin")).IsSuccess);
            Assert.False((await _service.SaveAsync("ro", (UserSignatureKind)9, Png(1), "admin")).IsSuccess);
            Assert.Empty(_db.utblAppUserSignatures);
        }

        [Fact]
        public async Task A_certificate_prints_the_image_in_use_when_it_was_approved()
        {
            Add(Png(1), Day, Day.AddDays(10));
            Add(Png(2), Day.AddDays(10), Day.AddDays(20)); // then removed

            Task<string?> At(int day) => _service.GetForApprovalAsync("ro", UserSignatureKind.Signature, Day.AddDays(day));
            Assert.EndsWith(Png(1), await At(5));
            Assert.EndsWith(Png(2), await At(15));
            Assert.Null(await At(25));                 // removed before it was approved
            Assert.EndsWith(Png(2), await At(-1));     // approved before any was uploaded: the latest
            Assert.Null(await _service.GetForApprovalAsync("ro", UserSignatureKind.Stamp, Day.AddDays(5)));
        }

        private static TimelineEntryDto Entry(long id, string actor, int minute, WfActorType type = WfActorType.Official) => new()
        {
            Id = id, EventType = AuditEvents.Action, ActorId = actor, ActorType = type, PerformedOn = Day.AddMinutes(minute)
        };

        [Fact]
        public void The_final_approver_is_who_approved_not_who_acted_last()
        {
            var timeline = new[] { Entry(1, "ro", 0), Entry(2, "surveyor", 5), Entry(3, "ro", 10), Entry(4, "citizen", 20, WfActorType.Applicant), Entry(5, "clerk", 30), Entry(6, "ro", 40) };
            long? Final(string? by, int? minute) => LicenceSnapshotBuilder.FinalApproval(timeline, by, minute == null ? null : Day.AddMinutes(minute.Value))?.Id;

            Assert.Equal(3, Final("ro", 10));       // not the clerk who generated it, nor the approver's later action
            Assert.Equal(3, Final("citizen", 20));  // approved by the applicant's payment: the officer before it
            Assert.Equal(3, Final(null, 20));
            Assert.Equal(6, Final(null, null));     // not approved: the last officer
            Assert.Null(LicenceSnapshotBuilder.FinalApproval(Array.Empty<TimelineEntryDto>(), "ro", Day));
        }

        private sealed class SafeScanner : IFileSecurityScanner
        {
            public Task<FileScanResultDto> ScanAsync(byte[] content, string fileName, CancellationToken cancellationToken = default) =>
                Task.FromResult(FileScanResultDto.Safe(string.Empty, null));
        }
    }
}
