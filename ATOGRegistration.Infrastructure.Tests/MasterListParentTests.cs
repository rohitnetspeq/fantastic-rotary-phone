using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Infrastructure.Services.Master;
using ATOGRegistration.Infrastructure.Services.Workflow;

namespace ATOGRegistration.Infrastructure.Tests
{
    /// <summary>
    /// A master list under a fixed master (District, Block, GPU, …) or under another list: its items sit under that
    /// master's items, for the Masters screen, form choices, imports and the workflow's jurisdiction levels.
    /// </summary>
    public class MasterListParentTests : IDisposable
    {
        private readonly ApplicationDbContext _db;
        private readonly MasterListService _lists;

        public MasterListParentTests()
        {
            _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options);
            _db.utblMstDistricts.AddRange(
                new utblMstDistrict { DistrictID = 10, DistrictName = "Namchi", IsActive = true, LastUpdatedBy = "seed" },
                new utblMstDistrict { DistrictID = 20, DistrictName = "Gangtok", IsActive = true, LastUpdatedBy = "seed" });
            _db.SaveChanges();
            _lists = new MasterListService(_db);
        }

        public void Dispose() => _db.Dispose();

        private async Task<MasterListDto> RangeListAsync()
        {
            var saved = await _lists.SaveListAsync(new SaveMasterListDto { Code = "forest-range", Name = "Forest range", ParentMaster = "district" }, "admin");
            Assert.True(saved.IsSuccess, saved.Message);
            return saved.Data!;
        }

        [Fact]
        public async Task A_list_can_sit_under_a_fixed_master_and_its_items_under_that_masters_items()
        {
            var list = await RangeListAsync();
            Assert.Equal(("district", "District", (int?)null), (list.ParentMaster, list.ParentListName, list.ParentListID));
            Assert.Contains(_lists.GetFixedMasters(), m => m.Code == "gpu" && m.ParentCode == "block");

            // An item needs a district, and a real one
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = list.ListID, Name = "Ranka" }, "admin")).IsSuccess);
            Assert.False((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = list.ListID, Name = "Ranka", ParentItemID = 99 }, "admin")).IsSuccess);
            var ranka = await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = list.ListID, Name = "Ranka", Code = "RNK", ParentItemID = 20 }, "admin");
            Assert.True(ranka.IsSuccess, ranka.Message);
            Assert.Equal(20, ranka.Data!.ParentItemID);
            var stored = await _db.utblMstListItems.SingleAsync();
            Assert.Equal(((long?)null, (long?)20), (stored.ParentItemID, stored.ParentMasterItemID));

            // Pasted rows name the district by name (or id)
            var import = await _lists.ImportItemsAsync(new ImportMasterListItemsDto { ListID = list.ListID, Text = "Name,Code,District\nTemi,TMI,Namchi\nRumtek,RMT,20\nNowhere,NWH,Mars" }, "admin");
            Assert.Equal((2, 1), (import.Data!.Added, import.Data.Errors.Count));

            // The Masters screen, form choices and the workflow see the district above each item
            var underGangtok = await _lists.GetItemsAsync(new MasterListItemQuery { ListID = list.ListID, ParentItemID = 20 });
            Assert.Equal(new[] { "Ranka", "Rumtek" }, underGangtok.Items.Select(i => i.Name).OrderBy(n => n));
            Assert.All(underGangtok.Items, i => Assert.Equal("Gangtok", i.ParentName));
            Assert.Equal(new[] { "Temi - TMI" }, (await _lists.GetChoicesAsync("forest-range", 10)).Select(c => c.Name));

            var catalog = new WorkflowMasterCatalog(_db);
            Assert.Equal("district", (await catalog.GetListsAsync()).Single(l => l.Code == "forest-range").ParentCode);
            Assert.Equal("20", (await catalog.GetItemsAsync("forest-range")).Single(i => i.Name == "Ranka").ParentId);
            Assert.Equal(2, (await catalog.GetItemsAsync("district")).Count);
        }

        [Fact]
        public async Task Choices_follow_every_item_ticked_and_other_answers()
        {
            // Trade items › sub-items, each sub-item for some business types
            var items = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "trade-items", Name = "Trade items" }, "admin")).Data!;
            var subs = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "trade-subitems", Name = "Sub-items", ParentListID = items.ListID }, "admin")).Data!;
            async Task<long> ItemAsync(int listId, string name, long? parent = null, string? attributes = null)
            {
                var saved = await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = listId, Name = name, ParentItemID = parent, AttributesJson = attributes }, "admin");
                Assert.True(saved.IsSuccess, saved.Message);
                return saved.Data!.ItemID;
            }
            var food = await ItemAsync(items.ListID, "Food");
            var hardware = await ItemAsync(items.ListID, "Hardware");
            var cloth = await ItemAsync(items.ListID, "Cloth");
            await ItemAsync(subs.ListID, "Bakery", food, """{ "businessType": ["Shop", "Factory"] }""");
            await ItemAsync(subs.ListID, "Restaurant", food, """{ "businessType": "Shop" }""");
            await ItemAsync(subs.ListID, "Paint", hardware, """{ "businessType": "Shop" }""");
            await ItemAsync(subs.ListID, "Weaving", cloth, """{ "businessType": "Factory" }""");

            async Task<string[]> ChoicesAsync(long[] parents, string? businessType = null) =>
                (await _lists.GetChoicesAsync("trade-subitems", parents,
                    businessType == null ? new Dictionary<string, IReadOnlyCollection<string>>() : new() { ["businessType"] = MasterChoiceQuery.Values(businessType) }))
                .Select(c => c.Name).OrderBy(n => n).ToArray();

            Assert.Equal(new[] { "Bakery", "Paint", "Restaurant" }, await ChoicesAsync(new[] { food, hardware }));
            Assert.Equal(new[] { "Bakery", "Weaving" }, await ChoicesAsync(new[] { food, hardware, cloth }, "factory"));
            Assert.Equal(new[] { "Bakery", "Paint", "Restaurant", "Weaving" }, await ChoicesAsync(new[] { food, hardware, cloth }, "[\"Shop\",\"Factory\"]"));
            Assert.Equal(new[] { "12", "15" }, MasterChoiceQuery.Values("[12, 15]"));
        }

        [Fact]
        public void Every_fixed_masters_items_translate_to_sql_server()
        {
            // The in-memory provider runs any LINQ; SQL Server must translate the filter and sort (no connection is opened)
            using var sqlServer = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlServer("Server=localhost;Database=TranslationOnly;Trusted_Connection=True;TrustServerCertificate=True")
                .Options);
            foreach (var master in FixedMasters.All)
            {
                var sql = FixedMasters.Query(sqlServer, master.Code, new long[] { 10, 20 }).ToQueryString();
                Assert.Contains("ORDER BY", sql);
                Assert.Contains("IN", sql);
            }
        }

        [Fact]
        public async Task What_a_list_sits_under_is_fixed_once_it_has_items_and_one_master_at_a_time()
        {
            var list = await RangeListAsync();
            Assert.True((await _lists.SaveItemAsync(new SaveMasterListItemDto { ListID = list.ListID, Name = "Ranka", ParentItemID = 20 }, "admin")).IsSuccess);

            var move = await _lists.SaveListAsync(new SaveMasterListDto { ListID = list.ListID, Code = "forest-range", Name = "Forest range", ParentMaster = "block" }, "admin");
            Assert.Contains("cannot change", move.Message);

            var division = (await _lists.SaveListAsync(new SaveMasterListDto { Code = "forest-division", Name = "Division" }, "admin")).Data!;
            var both = await _lists.SaveListAsync(new SaveMasterListDto { Code = "beat", Name = "Beat", ParentMaster = "district", ParentListID = division.ListID }, "admin");
            Assert.False(both.IsSuccess);
            Assert.False((await _lists.SaveListAsync(new SaveMasterListDto { Code = "beat", Name = "Beat", ParentMaster = "planet" }, "admin")).IsSuccess);
            Assert.False((await _lists.SaveListAsync(new SaveMasterListDto { Code = "pension-scheme", Name = "Pension" }, "admin")).IsSuccess); // a fixed master's code
        }
    }
}
