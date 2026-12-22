namespace ATOGRegistration.Domain.Entities
{
    public class utblMstBlock
    {
        public long BlockID { get; set; }

        public long DistrictID { get; set; }

        public string BlockName { get; set; } = string.Empty;

        public string LastUpdatedBy { get; set; } = string.Empty;

        public DateTime TransDate { get; set; }

        public bool IsActive { get; set; }

        public virtual utblMstDistrict District { get; set; } = null!;

        public virtual ICollection<utblMstGPU> GPUs { get; set; } = new List<utblMstGPU>();
    }
}
