namespace ATOGRegistration.Application.DTOs
{
    public class DesignationListItemDto
    {
        public int DesignationID { get; set; }
        public string? DesignationName { get; set; }
        public string? LastUpdatedBy { get; set; }
        public DateTime TransDate { get; set; }
    }
}
