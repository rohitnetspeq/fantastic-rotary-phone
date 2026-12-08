using ATOGRegistration.Workflow.Models.Dtos;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Directory;
using ATOGRegistration.Workflow.Models.Enums;

namespace ATOGRegistration.Workflow.Interfaces
{
    /// <summary>
    /// The users and roles screen: browse the directory and, in the built-in directory, add users, roles and role
    /// assignments of your own. Sign-on entries are read-only. Where a user works is mapped on Jurisdictions.
    /// </summary>
    public interface IWorkflowDirectoryAdmin
    {
        Task<DirectoryInfoDto> GetInfoAsync(CancellationToken cancellationToken = default);

        Task<WorkflowResult<WorkflowPage<DirectoryUserDto>>> ListUsersAsync(DirectoryUserQuery query, CancellationToken cancellationToken = default);

        Task<WorkflowResult<DirectoryUserDetailDto>> GetUserAsync(string userId, CancellationToken cancellationToken = default);

        Task<WorkflowResult<IReadOnlyList<DirectoryRoleDto>>> ListRolesAsync(CancellationToken cancellationToken = default);

        // Built-in directory only

        /// <summary>Adds a user (e.g. before their first sign-in) or updates one added here.</summary>
        Task<WorkflowResult<DirectoryUserDto>> SaveUserAsync(SaveDirectoryUserRequest request, CancellationToken cancellationToken = default);

        Task<WorkflowResult<DirectoryRoleDto>> SaveRoleAsync(SaveDirectoryRoleRequest request, CancellationToken cancellationToken = default);

        /// <summary>Roles added here, while no workflow step and no open task uses them.</summary>
        Task<WorkflowResult> DeleteRoleAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>Replaces the role assignments made here; those from the sign-on server stay.</summary>
        Task<WorkflowResult> SetUserRolesAsync(string userId, SetUserRolesRequest request, CancellationToken cancellationToken = default);
    }

    /// <summary>Copies users and roles from the sign-on server into the built-in directory.</summary>
    public interface IWorkflowDirectorySync
    {
        /// <summary>A sign-on server address and client credentials are configured.</summary>
        bool IsConfigured { get; }

        /// <summary>Copies every role and user of this application. Users no longer listed lose their sign-on roles.</summary>
        Task<WorkflowResult<DirectorySyncDto>> SyncAllAsync(string? startedById, CancellationToken cancellationToken = default);

        /// <summary>Refreshes one user and their roles (e.g. on sign-in).</summary>
        Task<WorkflowResult> SyncUserAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Call when someone signs in: adds or updates the user (name, e-mail, mobile from the token) and, when the
        /// sign-on server is configured, refreshes their roles. Never throws; failures are logged.
        /// </summary>
        Task SignInAsync(DirectorySignIn signIn, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Departments / sections (a tree), designations and users' postings, kept by the workflow for every directory
    /// (the sign-on server supplies only users and roles). Steps can be assigned by them on top of role and
    /// jurisdiction, and conditions can read the applicant's posting.
    /// </summary>
    public interface IWorkflowOrganisation
    {
        /// <summary>Every unit, each listed under its parent, with its path and number of users posted.</summary>
        Task<IReadOnlyList<OrgUnitDto>> ListUnitsAsync(bool includeInactive = true, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<DesignationDto>> ListDesignationsAsync(bool includeInactive = true, CancellationToken cancellationToken = default);

        /// <summary>
        /// Copies the departments / sections and designations from the master lists (<see cref="WorkflowOrganisationOptions"/>):
        /// items are matched on their id (the first time on the code), removed items become inactive.
        /// </summary>
        Task<WorkflowResult<OrganisationSyncResult>> SyncFromMastersAsync(CancellationToken cancellationToken = default);

        Task<IReadOnlyList<UserPostingDto>> GetPostingsAsync(string userId, CancellationToken cancellationToken = default);

        /// <summary>Replaces the user's postings (unit and/or designation each; both optional).</summary>
        Task<WorkflowResult> SavePostingsAsync(string userId, SaveUserPostingsRequest request, string? actorId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Every active user of the directory with their postings, filtered by name, unit (including the units under
        /// it), designation, or "not mapped yet".
        /// </summary>
        Task<WorkflowPage<PostedUserDto>> ListUsersAsync(PostedUserQuery query, CancellationToken cancellationToken = default);

        /// <summary>Quick mapping of many users at once: changes their primary posting.</summary>
        Task<WorkflowResult<int>> SetPrimaryPostingsAsync(SetPrimaryPostingsRequest request, string? actorId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Jurisdiction levels (each a master list: District › Block › GPU, District › Office › Location, Division › Range ›
    /// Beat, …), a read-only copy of their values synced from the masters, officers' mappings to values (each covering
    /// everything under it) and the transfer dialog's choices. Kept by the workflow, so it works with every directory.
    /// </summary>
    public interface IWorkflowJurisdictions
    {
        Task<IReadOnlyList<JurisdictionLevelDto>> ListLevelsAsync(CancellationToken cancellationToken = default);

        /// <summary>The master lists that are or can be levels.</summary>
        Task<IReadOnlyList<JurisdictionMasterDto>> ListMastersAsync(CancellationToken cancellationToken = default);

        /// <summary>Adds a master as a level (its values are synced at once), or renames / (de)activates a level.</summary>
        Task<WorkflowResult<JurisdictionLevelDto>> SaveLevelAsync(SaveJurisdictionLevelRequest request, CancellationToken cancellationToken = default);

        /// <summary>Only a level added here, with no levels under it and no application or officer using its values.</summary>
        Task<WorkflowResult> DeleteLevelAsync(int id, CancellationToken cancellationToken = default);

        Task<JurisdictionValuePage> ListValuesAsync(JurisdictionValueQuery query, CancellationToken cancellationToken = default);

        /// <summary>
        /// Active values of a level for the transfer dialog's cascading dropdowns (under a parent value when given).
        /// Value = the master item's id (as the form's answer holds it).
        /// </summary>
        Task<IReadOnlyList<LookupItem>> ChoicesAsync(string levelCode, string? parentValue, CancellationToken cancellationToken = default);

        /// <summary>
        /// A form question's choices of a level (form builder "Choices from master → Jurisdiction: …"), read from the
        /// master now: under the answer of the question it depends on (a value of <paramref name="parentLevelCode"/>, default
        /// the level above), and with <paramref name="formId"/> only values that lead to an answer of each level the
        /// form asks below it and to the values its application type offers. Value = the master item's id.
        /// </summary>
        Task<IReadOnlyList<LookupItem>> FormChoicesAsync(string levelCode, string? parentLevelCode, string? parentValue, string? formId,
            CancellationToken cancellationToken = default);

        Task<UserJurisdictionPage> ListMappingsAsync(UserJurisdictionQuery query, CancellationToken cancellationToken = default);

        /// <summary>Maps each officer to each value (no values: the whole state); existing mappings are skipped. Returns how many were added.</summary>
        Task<WorkflowResult<int>> MapUsersAsync(MapJurisdictionUsersRequest request, string? actorId, CancellationToken cancellationToken = default);
        Task<WorkflowResult> UnmapAsync(long mappingId, CancellationToken cancellationToken = default);

        /// <summary>One row per officer (same filters as <see cref="ListMappingsAsync"/>), paged by officer, by name.</summary>
        Task<OfficerJurisdictionsPage> ListOfficersAsync(UserJurisdictionQuery query, CancellationToken cancellationToken = default);

        /// <summary>Replaces one officer's mappings (the map dialog for a single officer). Returns the officer's mapping count.</summary>
        Task<WorkflowResult<int>> SetOfficerAsync(SetOfficerJurisdictionsRequest request, string? actorId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Brings each level's values up to date from its master (items the master no longer lists are deactivated). With
        /// <paramref name="copyOfficers"/> (and always while no officer is mapped yet) the earlier officer mappings are
        /// copied too: the host's officer zones and the built-in directory's zones; existing mappings are kept. Running
        /// applications and open tasks from before are filled in.
        /// </summary>
        Task<WorkflowResult<JurisdictionSyncResult>> SyncAsync(bool copyOfficers, string? actorId, CancellationToken cancellationToken = default);

        /// <summary>Syncs these levels' values (and the levels above them, first) from the masters now; the values added.</summary>
        Task<int> SyncLevelsAsync(IEnumerable<int> levelIds, CancellationToken cancellationToken = default);

        /// <summary>
        /// The values an application type offers its applicants, per level (none at a level: every active value), with
        /// every level's active values to choose from.
        /// </summary>
        Task<ServiceOfferedValuesDto> GetOfferedValuesAsync(Guid serviceId, CancellationToken cancellationToken = default);

        /// <summary>Replaces the values an application type offers (any levels; empty: every value of every level).</summary>
        Task<WorkflowResult> SaveOfferedValuesAsync(Guid serviceId, SaveOfferedValuesRequest request, CancellationToken cancellationToken = default);
    }
}
