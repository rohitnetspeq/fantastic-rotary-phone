namespace ATOGRegistration.Application.DTOs.DynamicDashboard
{
    public class BeneficiaryDetailListItem
    {
        public string ApplicationID { get; set; } = default!;
        public string Beneficiary { get; set; } = default!;
        public string ApplicationNumber { get; set; } = default!;
        public string FormDefinitionID { get; set; } = default!;
        public string Form { get; set; } = default!;
        public string Survey { get; set; } = default!;
        public string District { get; set; } = default!;
        public string Block { get; set; } = default!;
        public string GPU { get; set; } = default!;
        public int? Age { get; set; }
        public string? Gender { get; set; }
        public string Disability { get; set; } = default!;
        public string Status { get; set; } = default!;
        public bool IsConverted { get; set; }
        public bool IsDeceased { get; set; }
        public List<TableAction> Actions { get; set; } = [];
    }
}
