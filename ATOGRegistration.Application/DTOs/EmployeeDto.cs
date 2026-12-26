using Microsoft.AspNetCore.Http;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Domain.Enums;

namespace ATOGRegistration.Application.DTOs
{
    public class EmployeeListItemDto
    {
        public int EmployeeID { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeAddress { get; set; }
        public string? EmployeeContact { get; set; }
        public int DesignationID { get; set; }
        public string? DesignationName { get; set; }
        public string? EmployeeEmail { get; set; }
        public EmpStatusType EmpStatus { get; set; }
        public string? EmployeePhoto { get; set; }
        public string? EmployeeProfile { get; set; } = string.Empty;
        public string? EmployeeFile { get; set; } = string.Empty;
    }
    public class EmployeeManageDto
    {
        public utblEmployee Employee { get; set; }
        public IEnumerable<DesignationListItemDto>? DesignationLists { get; set; }
        public IFormFile? UploadFile { get; set; }
    }
}
