namespace ATOGRegistration.Domain.Entities
{
    public class utblMstGPU
    {
        public long GPUID { get; set; }

        public long DistrictID { get; set; }

        public long BlockID { get; set; }

        public string GPUName { get; set; } = string.Empty;

        public string LastUpdatedBy { get; set; } = string.Empty;

        public DateTime TransDate { get; set; }

        public bool IsActive { get; set; }

        public virtual utblMstDistrict District { get; set; } = null!;

        public virtual utblMstBlock Block { get; set; } = null!;
    }
}
