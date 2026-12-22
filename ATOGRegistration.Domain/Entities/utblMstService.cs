namespace ATOGRegistration.Domain.Entities
{
    public class utblMstService
    {
        public long ServiceID { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }
        public bool IsActive { get; set; }
    }
}
