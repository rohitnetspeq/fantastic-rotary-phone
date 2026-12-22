using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Master;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// Built-in masters kept as lists (Masters → Master lists): their items are their own tables' rows, so ids never
    /// change; the grid, choices, import and managers work as for any list; they are deactivated, not deleted.
    /// </summary>
    public class BuiltInMasterListTests : IDisposable
    {
        private readonly ApplicationDbContext _db;
        private readonly MasterListService _lists;

        public BuiltInMasterListTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
            _db.utblMstDistricts.AddRange(
                new utblMstDistrict { DistrictID = 10, DistrictName = "Namchi", IsActive = true, LastUpdatedBy = "seed" },
                new utblMstDistrict { DistrictID = 20, DistrictName = "Gangtok", IsActive = true, LastUpdatedBy = "seed" });
            _db.utblMstBlocks.Add(new utblMstBlock { BlockID = 101, DistrictID = 10, BlockName = "Namchi Block", IsActive = true, LastUpdatedBy = "seed" });
            _db.utblMstCaregiverTypes.AddRange(
                new utblMstCaregiverType { CaregiverTypeID = 1, Name = "Family Member", IsActive = true },
                new utblMstCaregiverType { CaregiverTypeID = 2, Name = "Hired", IsPaid = true, IsActive = true });
            // As the migration seeds them
            foreach (var (code, name, parent, order) in new[] { ("district", "District", (string?)null, 1), ("block", "Block", "district", 2), ("gpu", "GPU", "block", 3), ("caregiver-type", "Caregiver type", null, 7) })
                _db.utblMstLists.Add(new utblMstList { Code = code, Name = name, ParentMaster = parent, BuiltIn = code, SortOrder = order, LastUpdatedBy = "system" });
            // A list item whose id equals a district's: never confused with it
            _db.utblMstLists.Add(new utblMstList { ListID = 50, Code = "trade", Name = "Trade", LastUpdatedBy = "seed" });
            _db.utblMstListItems.Add(new utblMstListItem { ItemID = 10, ListID = 50, Name = "Bakery", LastUpdatedBy = "seed" });
            _db.SaveChanges();
            _lists = new MasterListService(_db);
        }

        public void Dispose() => _db.Dispose();

        private async Task<MasterListDto> ListAsync(string code) => (await _lists.GetListsAsync()).Single(l => l.Code == code);

        [Fact]
        public async Task Built_in_masters_are_lists_over_their_own_tables()
        {
            var district = await ListAsync("district");
            Assert.Equal(("district", 2), (district.BuiltIn, district.ItemCount));
            var gpu = await ListAsync("gpu");
            Assert.Equal(new[] { "district", "block" }, gpu.Levels.Select(l => l.Code));

            // Their code and place are fixed; only the name changes; they are not deleted
            var renamed = await _lists.SaveListAsync(new SaveMasterListDto { ListID = district.ListID, Code = "zilla", Name = "Zilla", ParentMaster = "block" }, "admin");
            Assert.Equal(("district", "Zilla", (string?)null), (renamed.Data!.Code, renamed.Data.Name, renamed.Data.ParentMaster));
            Assert.False((await _lists.DeleteListAsync(district.ListID)).IsSuccess);

            // A GPU added under a block takes the block's district; the same name twice is refused
            var block = await ListAsync("block");
            var saved = await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = gpu.ListID, Name = "Assangthang", ParentItemID = 101 }, "admin");
            Assert.True(saved.IsSuccess, saved.Message);
            var row = await _db.utblMstGPUs.SingleAsync();
            Assert.Equal((101L, 10L, "admin"), (row.BlockID, row.DistrictID, row.LastUpdatedBy));
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = gpu.ListID, Name = "Assangthang", ParentItemID = 101 }, "admin")).IsSuccess);
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = gpu.ListID, Name = "Nowhere" }, "admin")).IsSuccess);
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = block.ListID, Name = "X", ParentItemID = 999 }, "admin")).IsSuccess);

            // The grid filters under any level above, like a list's
            var namchiGpus = await _lists.GetItemsAsync(new MasterListItemQuery { ListID = gpu.ListID, UnderLevel = 0, UnderItemID = 10 });
            Assert.Equal(("Assangthang", "Namchi Block"), (namchiGpus.Items.Single().Name, namchiGpus.Items.Single().ParentName));
            Assert.Equal(0, (await _lists.GetItemsAsync(new MasterListItemQuery { ListID = gpu.ListID, UnderLevel = 0, UnderItemID = 20 })).Total);

            // Deactivated, not deleted: the district with id 10 and the trade item with id 10 are different things
            Assert.False((await _lists.DeleteItemAsync(10, listId: district.ListID)).IsSuccess);
            Assert.True(await _db.utblMstListItems.AnyAsync(i => i.ItemID == 10));
            var off = await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = 20, ListID = district.ListID, Name = "Gangtok", IsActive = false }, "admin");
            Assert.True(off.IsSuccess, off.Message);
            Assert.False((await _db.utblMstDistricts.SingleAsync(d => d.DistrictID == 20)).IsActive);
        }

        [Fact]
        public async Task Forms_take_built_in_choices_from_the_same_endpoint_as_lists()
        {
            var districts = await _lists.GetChoicesAsync("district", null);
            Assert.Equal(new[] { "Gangtok", "Namchi" }, districts.Select(c => c.Name));
            Assert.Equal(new[] { 101L }, (await _lists.GetChoicesAsync("block", 10)).Select(c => c.Id));
            Assert.Empty(await _lists.GetChoicesAsync("block", 20));

            // A caregiver type's "isPaid" filters like any extra field
            var paid = await _lists.GetChoicesAsync("caregiver-type", Array.Empty<long>(),
                new Dictionary<string, IReadOnlyCollection<string>> { ["isPaid"] = new[] { "true" } });
            Assert.Equal("Hired", Assert.Single(paid).Name);
            Assert.Equal("Namchi", (await _lists.GetChoiceNamesAsync("district", new[] { 10L })).Single().Name);
            Assert.Equal("Bakery", (await _lists.GetChoiceNamesAsync("trade", new[] { 10L })).Single().Name);

            // Extra fields set "isPaid"; a manager cannot change it
            var caregiver = await ListAsync("caregiver-type");
            await _lists.SaveManagersAsync(new SaveMasterListManagersDto { ListID = caregiver.ListID, UserIds = { "clerk" } }, "admin");
            var clerk = new MasterListUser { UserId = "clerk" };
            Assert.True((await _lists.SaveItemAsync(new SaveMasterListItemDto { ItemID = 2, ListID = caregiver.ListID, Name = "Hired help", AttributesJson = "{\"isPaid\":false}" }, "clerk", manager: clerk)).IsSuccess);
            Assert.True((await _db.utblMstCaregiverTypes.SingleAsync(c => c.CaregiverTypeID == 2)).IsPaid);
            Assert.True((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = caregiver.ListID, Name = "Nurse", AttributesJson = "{\"isPaid\":true}" }, "admin")).IsSuccess);
            Assert.True((await _db.utblMstCaregiverTypes.SingleAsync(c => c.Name == "Nurse")).IsPaid);
        }

        [Fact]
        public async Task Built_in_masters_import_name_and_parent()
        {
            var block = await ListAsync("block");
            var text = "Name,District\nGangtok Block,Gangtok\nNamchi Block,10\nTemi,Mars\nRavangla,Namchi\nRavangla,Namchi";
            var check = await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = block.ListID, Text = text, DryRun = true }, "admin");
            Assert.Equal((2, 1, 2), (check.Data!.Added, check.Data.Updated, check.Data.Errors.Count));
            Assert.Equal(1, await _db.utblMstBlocks.CountAsync());

            Assert.True((await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = block.ListID, Text = text }, "admin")).IsSuccess);
            Assert.Equal(new[] { "Gangtok Block", "Namchi Block", "Ravangla" }, await _db.utblMstBlocks.OrderBy(b => b.BlockName).Select(b => b.BlockName).ToListAsync());
            Assert.Equal(20, (await _db.utblMstBlocks.SingleAsync(b => b.BlockName == "Gangtok Block")).DistrictID);
        }
    }
}
