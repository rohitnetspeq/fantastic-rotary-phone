using ATOGRegistration.Application.DTOs;

namespace ATOGRegistration.Application.Interfaces.Master
{
    /// <summary>
    /// What master lists need from the workflow's jurisdictions (Workflows → Jurisdictions): a user's places, the masters
    /// that are jurisdiction levels, and users' names for a list's managers.
    /// </summary>
    public interface IMasterJurisdictionSource
    {
        /// <summary>The places a user is mapped to, by master code (list or fixed master) → item ids.</summary>
        Task<MasterUserJurisdiction> ForUserAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>Codes of the masters that are jurisdiction levels.</summary>
        Task<IReadOnlyCollection<string>> LevelCodesAsync(CancellationToken cancellationToken = default);

        /// <summary>A user of the directory, or null when unknown.</summary>
        Task<MasterListManagerUserDto?> FindUserAsync(string userId, CancellationToken cancellationToken = default);
    }

    public class MasterUserJurisdiction
    {
        /// <summary>Mapped to the whole state: every item of every list.</summary>
        public bool WholeState { get; set; }

        /// <summary>Master code → the item ids mapped (each covering everything under it).</summary>
        public Dictionary<string, HashSet<long>> Items { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
