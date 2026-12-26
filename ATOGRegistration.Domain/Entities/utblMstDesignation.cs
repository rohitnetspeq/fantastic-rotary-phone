using System.ComponentModel.DataAnnotations;

namespace ATOGRegistration.Domain.Entities
{
    public class utblMstDesignation
    {
        [Key]
        public int DesignationID { get; set; }
        [Required(ErrorMessage = "Enter Designation Name")]
        public string? DesignationName { get; set; }
        public string? LastUpdatedBy { get; set; }
        public DateTime TransDate { get; set; }
    }
}
