using Microsoft.AspNetCore.Identity;

namespace ATOGRegistration.Domain.Entities
{
    public class utblMstSurvey
    {
        public long SurveyID { get; set; }
        public string SurveyName { get; set; } = string.Empty;
        public string Period { get; set; } = string.Empty;
        public bool Status { get; set; }
        public DateTime TransDate { get; set; }
        public string? LastUpdatedBy { get; set; }
        public virtual IdentityUser? LastUpdatedByUser { get; set; }
    }
}
