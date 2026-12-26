namespace ATOGRegistration.Application.DTOs
{
    public class DashboardStatsDto
    {
        public int TONewApplicationsCount { get; set; }
        public int TOReturnedByDTOCount { get; set; }
        public int TOInspectionReportCount { get; set; }
        public int TOResubmittedByCitizenCount { get; set; }
        public int IANewInspectionCount { get; set; }
        public int IAReInspectionCount { get; set; }
        public int DTOReceivedFromTOCount { get; set; }
        public int DTOPaymentVerificationCount { get; set; }
        public int DTOResubmittedByApplicantCount { get; set; }
    }

}
