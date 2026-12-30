namespace ATOGRegistration.Application.Interfaces
{
    /// <summary>
    /// After an application's details were changed under control (an after-end "edit" action that refreshes documents),
    /// the licence and documents issued for it print the new details (their number and validity stay).
    /// </summary>
    public interface ILicenceSnapshotRefresher
    {
        /// <summary>How many licences and documents now print the new details (0 when none was issued).</summary>
        Task<int> RefreshAsync(string applicationId, CancellationToken cancellationToken = default);
    }
}
