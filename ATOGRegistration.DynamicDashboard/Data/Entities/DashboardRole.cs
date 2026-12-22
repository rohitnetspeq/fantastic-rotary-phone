namespace ATOGRegistration.DynamicDashboard.Data.Entities
{
    internal class DashboardRole
    {
        public long DashboardID { get; set; }
        public string Role { get; set; } = default!;

        // Navigation property
        public Dashboard Dashboard { get; set; } = default!;
    }
}
