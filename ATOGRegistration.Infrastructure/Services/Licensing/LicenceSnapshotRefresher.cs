using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Licensing.Interfaces;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>Takes a new snapshot of the application (LicenceSnapshotBuilder) for its licence and documents still in force.</summary>
    public class LicenceSnapshotRefresher : ILicenceSnapshotRefresher
    {
        private readonly LicenceSnapshotBuilder _snapshots;
        private readonly ILicensingService _licensing;

        public LicenceSnapshotRefresher(LicenceSnapshotBuilder snapshots, ILicensingService licensing)
        {
            _snapshots = snapshots;
            _licensing = licensing;
        }

        public async Task<int> RefreshAsync(string applicationId, CancellationToken cancellationToken = default) =>
            await _licensing.RefreshSnapshotAsync(applicationId, await _snapshots.BuildAsync(applicationId, cancellationToken), cancellationToken);
    }
}
