using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>
    /// The fixed masters (their own tables and tabs on Admin → Masters): District › Block › GPU, disability types,
    /// pension schemes, services receiving and caregiver types. A master list may sit under one of them; forms and the
    /// workflow name them by these codes.
    /// </summary>
    public static class FixedMasters
    {
        public sealed record Info(string Code, string Name, string? ParentCode);

        /// <summary>A master's item. Built with an initializer (not a constructor) so EF can filter and sort on it in SQL.</summary>
        public sealed class Item
        {
            public long Id { get; init; }
            public string Name { get; init; } = string.Empty;
            public long? ParentId { get; init; }
            public bool IsActive { get; init; }
        }

        public static readonly IReadOnlyList<Info> All = new List<Info>
        {
            new("district", "District", null),
            new("block", "Block", "district"),
            new("gpu", "GPU", "block"),
            new("disability-type", "Disability type", null),
            new("pension-scheme", "Pension scheme", null),
            new("service-receiving", "Service receiving", null),
            new("caregiver-type", "Caregiver type", null)
        };

        public static Info? Find(string? code) =>
            string.IsNullOrWhiteSpace(code) ? null : All.FirstOrDefault(m => string.Equals(m.Code, code.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>The master's items (all, or only <paramref name="ids"/>), by name.</summary>
        public static async Task<List<Item>> ItemsAsync(ApplicationDbContext db, string code, IReadOnlyCollection<long>? ids = null,
            CancellationToken cancellationToken = default)
        {
            var items = Query(db, code, ids);
            return items is IAsyncEnumerable<Item> ? await items.ToListAsync(cancellationToken) : items.ToList();
        }

        /// <summary>A master's row as a list item (Masters → Master lists shows built-in masters as lists).</summary>
        public sealed class Row
        {
            public long Id { get; init; }
            public string? Code { get; init; }
            public string Name { get; init; } = string.Empty;
            public long? ParentId { get; init; }
            public string? ParentName { get; init; }
            public int SortOrder { get; init; }
            public bool IsActive { get; init; }
            public string? AttributesJson { get; init; }
            public DateTime? TransDate { get; init; }
            public string? LastUpdatedBy { get; init; }
        }

        /// <summary>The longest name each master's table takes.</summary>
        public static int NameLength(string code) => code is "pension-scheme" or "service-receiving" or "caregiver-type" ? 255 : 50;

        /// <summary>A master's rows with what the items grid shows (translated to SQL). Caregiver types carry {"isPaid": …}.</summary>
        public static IQueryable<Row> Rows(ApplicationDbContext db, string code) => Find(code)?.Code switch
        {
            "district" => db.utblMstDistricts.AsNoTracking().Select(d => new Row { Code = null, ParentId = null, ParentName = null, SortOrder = 0, AttributesJson = null, Id = d.DistrictID, Name = d.DistrictName, IsActive = d.IsActive, TransDate = d.TransDate, LastUpdatedBy = d.LastUpdatedBy }),
            "block" => db.utblMstBlocks.AsNoTracking().Select(b => new Row { Code = null, SortOrder = 0, AttributesJson = null, Id = b.BlockID, Name = b.BlockName, ParentId = b.DistrictID, ParentName = b.District.DistrictName, IsActive = b.IsActive, TransDate = b.TransDate, LastUpdatedBy = b.LastUpdatedBy }),
            "gpu" => db.utblMstGPUs.AsNoTracking().Select(g => new Row { Code = null, SortOrder = 0, AttributesJson = null, Id = g.GPUID, Name = g.GPUName, ParentId = g.BlockID, ParentName = g.Block.BlockName, IsActive = g.IsActive, TransDate = g.TransDate, LastUpdatedBy = g.LastUpdatedBy }),
            "disability-type" => db.utblMstDisabilityTypes.AsNoTracking().Select(d => new Row { Code = null, ParentId = null, ParentName = null, SortOrder = 0, AttributesJson = null, Id = d.DisabilityTypeID, Name = d.Name, IsActive = d.IsActive, TransDate = d.TransDate, LastUpdatedBy = d.LastUpdatedBy }),
            "pension-scheme" => db.utblMstPensionSchemes.AsNoTracking().Select(p => new Row { Code = null, ParentId = null, ParentName = null, SortOrder = 0, AttributesJson = null, Id = p.PensionSchemeID, Name = p.Name, IsActive = p.IsActive, TransDate = p.TransDate, LastUpdatedBy = p.LastUpdatedBy }),
            "service-receiving" => db.utblMstServices.AsNoTracking().Select(v => new Row { Code = null, ParentId = null, ParentName = null, SortOrder = 0, AttributesJson = null, Id = v.ServiceID, Name = v.Name, IsActive = v.IsActive, TransDate = v.TransDate, LastUpdatedBy = v.LastUpdatedBy }),
            "caregiver-type" => db.utblMstCaregiverTypes.AsNoTracking().Select(c => new Row
            {
                Code = null, ParentId = null, ParentName = null, SortOrder = 0,
                Id = c.CaregiverTypeID, Name = c.Name, IsActive = c.IsActive, TransDate = c.TransDate, LastUpdatedBy = c.LastUpdatedBy,
                AttributesJson = c.IsPaid ? "{\"isPaid\":true}" : "{\"isPaid\":false}"
            }),
            _ => Enumerable.Empty<Row>().AsQueryable()
        };

        /// <summary>
        /// Adds or changes a master's row (not saved: the caller saves). The parent is the row above (a block's district,
        /// a GPU's block); a caregiver type's "isPaid" comes from its extra fields. Returns the row's id once saved, or an error.
        /// </summary>
        public static async Task<(Func<long>? Id, string? Error)> StageAsync(ApplicationDbContext db, string code, long? id, string name, long? parentId,
            bool isActive, string? attributesJson, string userId, CancellationToken cancellationToken = default)
        {
            var master = Find(code);
            if (master == null)
                return (null, "Not a built-in master.");
            if (name.Length == 0 || name.Length > NameLength(master.Code))
                return (null, $"Enter the name (at most {NameLength(master.Code)} characters).");
            if (master.ParentCode != null && parentId == null)
                return (null, $"Choose the {Find(master.ParentCode)!.Name.ToLowerInvariant()} it sits under.");
            if (master.ParentCode != null && !await Query(db, master.ParentCode, new[] { parentId!.Value }).AnyAsync(cancellationToken))
                return (null, $"What it sits under must be a {Find(master.ParentCode)!.Name.ToLowerInvariant()}.");
            var parent = master.ParentCode == null ? null : parentId;
            if (await Query(db, master.Code).AnyAsync(i => i.Id != (id ?? 0) && i.ParentId == parent && i.Name == name, cancellationToken))
                return (null, $"Another {master.Name.ToLowerInvariant()} is already called \"{name}\"" + (parent == null ? "." : " there."));
            var now = DateTime.Now;

            switch (master.Code)
            {
                case "district":
                {
                    var row = id == null ? db.utblMstDistricts.Add(new utblMstDistrict()).Entity : await db.utblMstDistricts.FirstOrDefaultAsync(d => d.DistrictID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.DistrictName = name; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.DistrictID, null);
                }
                case "block":
                {
                    var row = id == null ? db.utblMstBlocks.Add(new utblMstBlock()).Entity : await db.utblMstBlocks.FirstOrDefaultAsync(b => b.BlockID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.BlockName = name; row.DistrictID = parent!.Value; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.BlockID, null);
                }
                case "gpu":
                {
                    var row = id == null ? db.utblMstGPUs.Add(new utblMstGPU()).Entity : await db.utblMstGPUs.FirstOrDefaultAsync(g => g.GPUID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.GPUName = name; row.BlockID = parent!.Value;
                    row.DistrictID = await db.utblMstBlocks.Where(b => b.BlockID == parent).Select(b => b.DistrictID).FirstAsync(cancellationToken);
                    row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.GPUID, null);
                }
                case "disability-type":
                {
                    var row = id == null ? db.utblMstDisabilityTypes.Add(new utblMstDisabilityType()).Entity : await db.utblMstDisabilityTypes.FirstOrDefaultAsync(d => d.DisabilityTypeID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.Name = name; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.DisabilityTypeID, null);
                }
                case "pension-scheme":
                {
                    var row = id == null ? db.utblMstPensionSchemes.Add(new utblMstPensionScheme()).Entity : await db.utblMstPensionSchemes.FirstOrDefaultAsync(p => p.PensionSchemeID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.Name = name; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.PensionSchemeID, null);
                }
                case "service-receiving":
                {
                    var row = id == null ? db.utblMstServices.Add(new utblMstService()).Entity : await db.utblMstServices.FirstOrDefaultAsync(v => v.ServiceID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    row.Name = name; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    return (() => row.ServiceID, null);
                }
                case "caregiver-type":
                {
                    var row = id == null ? db.utblMstCaregiverTypes.Add(new utblMstCaregiverType()).Entity : await db.utblMstCaregiverTypes.FirstOrDefaultAsync(c => c.CaregiverTypeID == id, cancellationToken);
                    if (row == null) return (null, "The item was not found.");
                    var paid = MasterItemAttributes.Parse(attributesJson).FirstOrDefault(f => string.Equals(f.Key, "isPaid", StringComparison.OrdinalIgnoreCase)).Value;
                    row.Name = name; row.IsActive = isActive; row.LastUpdatedBy = userId; row.TransDate = now;
                    row.IsPaid = paid is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<bool>(out var isPaid) ? isPaid : id == null ? false : row.IsPaid;
                    return (() => row.CaregiverTypeID, null);
                }
                default:
                    return (null, "Not a built-in master.");
            }
        }

        /// <summary>The query behind <see cref="ItemsAsync"/> (translated to SQL; nothing is read until it runs).</summary>
        public static IQueryable<Item> Query(ApplicationDbContext db, string code, IReadOnlyCollection<long>? ids = null)
        {
            IQueryable<Item> items = Find(code)?.Code switch
            {
                "district" => db.utblMstDistricts.AsNoTracking().Select(d => new Item { ParentId = null, Id = d.DistrictID, Name = d.DistrictName, IsActive = d.IsActive }),
                "block" => db.utblMstBlocks.AsNoTracking().Select(b => new Item { Id = b.BlockID, Name = b.BlockName, ParentId = b.DistrictID, IsActive = b.IsActive }),
                "gpu" => db.utblMstGPUs.AsNoTracking().Select(g => new Item { Id = g.GPUID, Name = g.GPUName, ParentId = g.BlockID, IsActive = g.IsActive }),
                "disability-type" => db.utblMstDisabilityTypes.AsNoTracking().Select(d => new Item { ParentId = null, Id = d.DisabilityTypeID, Name = d.Name, IsActive = d.IsActive }),
                "pension-scheme" => db.utblMstPensionSchemes.AsNoTracking().Select(p => new Item { ParentId = null, Id = p.PensionSchemeID, Name = p.Name, IsActive = p.IsActive }),
                "service-receiving" => db.utblMstServices.AsNoTracking().Select(v => new Item { ParentId = null, Id = v.ServiceID, Name = v.Name, IsActive = v.IsActive }),
                "caregiver-type" => db.utblMstCaregiverTypes.AsNoTracking().Select(c => new Item { ParentId = null, Id = c.CaregiverTypeID, Name = c.Name, IsActive = c.IsActive }),
                _ => Enumerable.Empty<Item>().AsQueryable()
            };
            if (ids != null)
                items = items.Where(i => ids.Contains(i.Id));
            return items.OrderBy(i => i.Name);
        }
    }
}
