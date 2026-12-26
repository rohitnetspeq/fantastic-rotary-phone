namespace ATOGRegistration.Domain.Entities
{
    public class utblMstDistrict
    {
        public long DistrictID { get; set; }

        public string DistrictName { get; set; } = string.Empty;

        public string LastUpdatedBy { get; set; } = string.Empty;

        public DateTime TransDate { get; set; }

        public bool IsActive { get; set; }

        public virtual ICollection<utblMstBlock> Blocks { get; set; } = new List<utblMstBlock>();

        public virtual ICollection<utblMstGPU> GPUs { get; set; } = new List<utblMstGPU>();
        public virtual ICollection<utblFormBuilderApplication> Applications { get; set; } = new List<utblFormBuilderApplication>();
    }
}
