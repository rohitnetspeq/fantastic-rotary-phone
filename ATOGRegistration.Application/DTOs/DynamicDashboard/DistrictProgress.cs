namespace ATOGRegistration.Application.DTOs.DynamicDashboard
{
    public class DistrictProgressItem
    {
        public long DistrictID { get; set; }
        public string District { get; set; } = string.Empty;
        public int Records { get; set; }
        public int Approved { get; set; }
        public decimal Progress { get; set; }
    }
}
