namespace ATOGRegistration.Domain.Entities
{
    public class utblOfficialZoneMapping
    {
        public long OfficialZoneMappingID { get; set; }
        public string OfficialID { get; set; } = default!;
        public byte ZoneLevel { get; set; }
        public long? DistrictID { get; set; }
        public long? BlockID { get; set; }
        public long? GPUID { get; set; }
        public string? LastUpdatedBy { get; set; }
        public DateTime TransDate { get; set; }

        public virtual utblMstDistrict? District { get; set; }
        public virtual utblMstBlock? Block { get; set; }
        public virtual utblMstGPU? GPU { get; set; }
    }
}
