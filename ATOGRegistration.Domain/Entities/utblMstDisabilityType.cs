namespace ATOGRegistration.Domain.Entities
{
    public class utblMstDisabilityType
    {
        public long DisabilityTypeID { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }
        public bool IsActive { get; set; }

    }
}
