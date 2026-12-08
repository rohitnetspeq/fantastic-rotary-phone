using System.ComponentModel.DataAnnotations;
using ATOGRegistration.Domain.Enums;

namespace ATOGRegistration.Domain.Entities
{
    public class utblEmployee
    {
        [Key]
        public int EmployeeID { get; set; }
        [Required(ErrorMessage = "Enter Name")]
        [Display(Name = "Name")]
        public string? EmployeeName { get; set; }
        [Required(ErrorMessage = "Enter Address")]
        [Display(Name = "Address")]
        public string? EmployeeAddress { get; set; }
        [Required(ErrorMessage = "Enter Contact")]
        [Display(Name = "Contact")]
        public string? EmployeeContact { get; set; }
        [Required(ErrorMessage = "Select Designation")]
        [Display(Name = "Designation")]
        public int DesignationID { get; set; }
        public string? EmployeeEmail { get; set; }
        public EmpStatusType EmpStatus { get; set; }
        public string? LastUpdatedBy { get; set; }
        public string? EmployeePhoto { get; set; }
        public string? EmployeeProfile { get; set; }
        public string? EmployeeFile { get; set; }
        public DateTime TransDate { get; set; }
    }
}
