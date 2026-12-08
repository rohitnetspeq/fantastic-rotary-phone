using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces.Master;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Master;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// Masters → My lists: a list's managers (roles or users) keep its items, limited to their jurisdiction when the list
    /// says so; the Under filters reach any level above; export, a checked import, and long lists' paged choices.
    /// </summary>
    public class MasterListManagerTests : IDisposable
    {
        private readonly ApplicationDbContext _db;
        private readonly FakeJurisdiction _jurisdiction = new();
        private readonly MasterListService _lists;

        private static readonly MasterListUser Clerk = new() { UserId = "clerk", Roles = new[] { "ATOGRegistration Trade Section" } };
        private static readonly MasterListUser Gangtok = new() { UserId = "dc-gangtok", Roles = Array.Empty<string>() };
        private static readonly MasterListUser Stranger = new() { UserId = "someone", Roles = new[] { "ATOGRegistration Citizen" } };

        public MasterListManagerTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
            _db.utblMstDistricts.AddRange(
                new utblMstDistrict { DistrictID = 10, DistrictName = "Namchi", IsActive = true, LastUpdatedBy = "seed" },
                new utblMstDistrict { DistrictID = 20, DistrictName = "Gangtok", IsActive = true, LastUpdatedBy = "seed" });
            _db.SaveChanges();
            _lists = new MasterListService(_db, _jurisdiction);
        }

        public void Dispose() => _db.Dispose();

        /// <summary>Office (under District) › Location (under Office), each district with an office and two locations.</summary>
        private async Task<(MasterListDto Office, MasterListDto Location)> OfficesAsync()
        {
            var office = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "office", Name = "Office", ParentMaster = "district" }, "admin")).Data!;
            var location = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "location", Name = "Location", ParentListID = office.ListID }, "admin")).Data!;
            await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = office.ListID, Text = "SDM Namchi,NMC,Namchi\nSDM Gangtok,GTK,Gangtok" }, "admin");
            await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = location.ListID, Text = "Temi,TMI,NMC\nRavangla,RVG,NMC\nRanka,RNK,GTK\nRumtek,RMT,GTK" }, "admin");
            return (office, location);
        }

        [Fact]
        public async Task Managers_by_role_or_name_see_their_lists_and_keep_items_without_deleting()
        {
            var (_, location) = await OfficesAsync();
            Assert.Empty(await _lists.GetManagedListsAsync(Clerk));

            var saved = await _lists.SaveManagersAsync(new SaveMasterListManagersDto { ListID = location.ListID, Roles = { "ATOGRegistration Trade Section" }, UserIds = { "dc-gangtok" } }, "admin");
            Assert.True(saved.IsSuccess, saved.Message);
            Assert.Equal(new[] { "ATOGRegistration Trade Section" }, saved.Data!.Roles);
            Assert.Equal("DC Gangtok", Assert.Single(saved.Data.Users).DisplayName);
            Assert.Equal(2, (await _lists.GetListsAsync()).Single(l => l.Code == "location").ManagerCount);

            // By role and by name; nobody else
            var mine = Assert.Single(await _lists.GetManagedListsAsync(Clerk));
            Assert.Equal(("location", 4), (mine.Code, mine.ItemCount));
            Assert.Equal(new[] { "district", "office" }, mine.Levels.Select(l => l.Code));
            Assert.Single(await _lists.GetManagedListsAsync(Gangtok));
            Assert.Equal(0, (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID }, manager: Stranger)).Total);
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = location.ListID, Name = "X", ParentItemID = 1 }, "someone", manager: Stranger)).IsSuccess);

            // A manager edits but keeps the administrators' order and extra fields
            var temi = (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, Search = "Temi" })).Items.Single();
            await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = temi.ItemID, ListID = location.ListID, ParentItemID = temi.ParentItemID, Name = "Temi", SortOrder = 7, AttributesJson = "{\"hill\":true}" }, "admin");
            var edited = await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = temi.ItemID, ListID = location.ListID, ParentItemID = temi.ParentItemID, Name = "Temi Tea Garden", IsActive = false, SortOrder = 0, AttributesJson = null }, "clerk", manager: Clerk);
            Assert.True(edited.IsSuccess, edited.Message);
            Assert.Equal(("Temi Tea Garden", false, 7, "{\"hill\":true}", "clerk"), (edited.Data!.Name, edited.Data.IsActive, edited.Data.SortOrder, edited.Data.AttributesJson, edited.Data.LastUpdatedBy));

            // Removing the managers leaves it to administrators
            Assert.True((await _lists.SaveManagersAsync(new SaveMasterListManagersDto { ListID = location.ListID }, "admin")).IsSuccess);
            Assert.Empty(await _lists.GetManagedListsAsync(Clerk));
        }

        [Fact]
        public async Task A_list_limited_by_jurisdiction_shows_and_takes_only_the_managers_places()
        {
            var (_, location) = await OfficesAsync();
            Assert.False((await _lists.SaveManagersAsync(new SaveMasterListManagersDto { ListID = location.ListID, UserIds = { "dc-gangtok" }, ByJurisdiction = true }, "admin")).IsSuccess);
            _jurisdiction.LevelCodes.Add("district");
            Assert.True((await _lists.GetManagersAsync(location.ListID))!.CanUseJurisdiction);
            Assert.True((await _lists.SaveManagersAsync(new SaveMasterListManagersDto { ListID = location.ListID, UserIds = { "dc-gangtok", "clerk" }, ByJurisdiction = true }, "admin")).IsSuccess);
            _jurisdiction.Map("dc-gangtok", "district", 20);
            _jurisdiction.WholeState.Add("clerk");

            // Gangtok's locations only (under its office), counted on My lists
            var items = await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID }, manager: Gangtok);
            Assert.Equal(new[] { "Ranka", "Rumtek" }, items.Items.Select(i => i.Name).OrderBy(n => n));
            Assert.Equal(2, (await _lists.GetManagedListsAsync(Gangtok)).Single().ItemCount);
            Assert.Equal(4, (await _lists.GetManagedListsAsync(new MasterListUser { UserId = "clerk" })).Single().ItemCount);

            // The Under pickers offer only their places
            Assert.Equal(new[] { "Gangtok" }, (await _lists.GetLevelItemsAsync(new MasterLevelItemQuery { ListID = location.ListID, Level = 0 }, manager: Gangtok)).Select(i => i.Name));
            var offices = await _lists.GetLevelItemsAsync(new MasterLevelItemQuery { ListID = location.ListID, Level = 1 }, manager: Gangtok);
            var gtkOffice = Assert.Single(offices);
            Assert.Equal("SDM Gangtok - GTK", gtkOffice.Name);
            var nmcOffice = (await _lists.GetLevelItemsAsync(new MasterLevelItemQuery { ListID = location.ListID, Level = 1, Search = "Namchi" })).Single();

            // New items only under their office; items of another district cannot be changed
            Assert.True((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = location.ListID, Name = "Sichey", ParentItemID = gtkOffice.ItemID }, "dc-gangtok", manager: Gangtok)).IsSuccess);
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = location.ListID, Name = "Yangang", ParentItemID = nmcOffice.ItemID }, "dc-gangtok", manager: Gangtok)).IsSuccess);
            var ravangla = (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, Search = "Ravangla" })).Items.Single();
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = ravangla.ItemID, ListID = location.ListID, ParentItemID = ravangla.ParentItemID, Name = "Ravangla Bazaar" }, "dc-gangtok", manager: Gangtok)).IsSuccess);

            // Import: rows outside their places are skipped
            var import = await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = location.ListID, Text = "Tadong,TDG,GTK\nNamthang,NMT,NMC\nRavangla,RVG,NMC" }, "dc-gangtok", manager: Gangtok);
            Assert.True(import.IsSuccess, import.Message);
            Assert.Equal((1, 0, 2), (import.Data!.Added, import.Data.Updated, import.Data.Errors.Count));

            // Somebody with no places sees nothing
            Assert.Equal(0, (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID }, manager: new MasterListUser { UserId = "clerk2" })).Total);
        }

        [Fact]
        public async Task Items_filter_under_any_level_by_status_sort_and_export()
        {
            var (_, location) = await OfficesAsync();
            var ranka = (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, Search = "Ranka" })).Items.Single();
            await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = ranka.ItemID, ListID = location.ListID, ParentItemID = ranka.ParentItemID, Name = "Ranka", Code = "RNK", IsActive = false }, "admin");

            // Under the district (two levels up), not only under an office
            var namchi = await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, UnderLevel = 0, UnderItemID = 10, Sort = "name" });
            Assert.Equal(new[] { "Ravangla", "Temi" }, namchi.Items.Select(i => i.Name));
            Assert.Equal(new[] { "Rumtek" }, (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, UnderLevel = 0, UnderItemID = 20, Status = "active" })).Items.Select(i => i.Name));
            Assert.Equal(new[] { "Ranka" }, (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, Status = "inactive" })).Items.Select(i => i.Name));
            Assert.Equal("Temi", (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = location.ListID, Sort = "name", Descending = true })).Items[0].Name);

            var csv = await _lists.ExportItemsAsync(new MasterListItemQuery { ListID = location.ListID, Status = "all", Sort = "name" });
            var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal("Name,Code,Under,Active,Last updated", lines[0]);
            Assert.StartsWith("Ranka,RNK,SDM Gangtok,No,", lines[1]);
            Assert.Equal(5, lines.Length);
        }

        [Fact]
        public async Task An_import_can_be_checked_first_and_long_lists_page_their_choices()
        {
            var trades = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "trade", Name = "Trade" }, "admin")).Data!;
            var text = string.Join("\n", Enumerable.Range(1, 120).Select(i => $"Trade {i:000},T{i:000}"));
            var check = await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = trades.ListID, Text = text, DryRun = true }, "admin");
            Assert.Equal((120, "120 to add, 0 to update."), (check.Data!.Added, check.Message));
            Assert.Equal(0, await _db.utblMstListItems.CountAsync());
            Assert.True((await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = trades.ListID, Text = text }, "admin")).IsSuccess);

            var page = await _lists.GetChoicePageAsync("trade", Array.Empty<long>(), new Dictionary<string, IReadOnlyCollection<string>>(), null, 50, 50);
            Assert.Equal((120, 50, "Trade 051 - T051"), (page.Total, page.Items.Count, page.Items[0].Name));
            var found = await _lists.GetChoicePageAsync("trade", Array.Empty<long>(), new Dictionary<string, IReadOnlyCollection<string>>(), "T11", 0, 50);
            Assert.Equal(10, found.Total);

            var names = await _lists.GetChoiceNamesAsync("trade", found.Items.Take(2).Select(i => i.Id).ToList());
            Assert.Equal(new[] { "Trade 110 - T110", "Trade 111 - T111" }, names.Select(n => n.Name).OrderBy(n => n));
        }

        private sealed class FakeJurisdiction : IMasterJurisdictionSource
        {
            public HashSet<string> LevelCodes { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> WholeState { get; } = new();
            private readonly Dictionary<string, MasterUserJurisdiction> _users = new();

            public void Map(string userId, string code, long id)
            {
                if (!_users.TryGetValue(userId, out var user))
                    _users[userId] = user = new MasterUserJurisdiction();
                if (!user.Items.TryGetValue(code, out var ids))
                    user.Items[code] = ids = new HashSet<long>();
                ids.Add(id);
            }

            public Task<MasterUserJurisdiction> ForUserAsync(string userId, CancellationToken cancellationToken = default) =>
                Task.FromResult(WholeState.Contains(userId) ? new MasterUserJurisdiction { WholeState = true } : _users.GetValueOrDefault(userId) ?? new MasterUserJurisdiction());

            public Task<IReadOnlyCollection<string>> LevelCodesAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyCollection<string>>(LevelCodes);

            public Task<MasterListManagerUserDto?> FindUserAsync(string userId, CancellationToken cancellationToken = default) =>
                Task.FromResult<MasterListManagerUserDto?>(userId is "dc-gangtok" or "clerk"
                    ? new MasterListManagerUserDto { UserId = userId, DisplayName = userId == "clerk" ? "Clerk" : "DC Gangtok" }
                    : null);
        }
    }
}
