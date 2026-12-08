namespace ATOGRegistration.Domain.Entities
{
    public class utblMstCaregiverType
    {
        public long CaregiverTypeID { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsPaid { get; set; }
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }
        public bool IsActive { get; set; }
    }
}
