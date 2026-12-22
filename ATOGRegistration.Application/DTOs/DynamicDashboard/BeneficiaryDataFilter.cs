namespace ATOGRegistration.Application.DTOs.DynamicDashboard
{
    public sealed class BeneficiaryMetadata
    {
        // Survey Details
        public DateTime? SurveyDate { get; set; }

        // Personal Details
        public string? Name { get; set; }
        public string? Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public int? Age { get; set; }
        public string? FatherName { get; set; }
        public string? MotherName { get; set; }

        // Permanent Address
        public string? PermanentAddress { get; set; }
        public long? District { get; set; }
        public long? Block { get; set; }
        public long? Gpu { get; set; }
        public string? HouseNo { get; set; }
        public long? PinNumber { get; set; }

        // Present Address
        public string? SameAsPermanentAddress { get; set; }
        public string? PresentAddress { get; set; }
        public long? PresentDistrict { get; set; }
        public long? PresentBlock { get; set; }
        public long? PresentGPU { get; set; }

        // Contact Details
        public string? ContactNumber { get; set; }
        public string? AlternateMobileNumber { get; set; }
        public string? AdditionalContactPerson { get; set; }
        public string? AdditionalContactNumber { get; set; }

        // Identity Details
        public string? ResidencyStatus { get; set; }
        public string? DocumentType { get; set; }
        public string? DocumentNumber { get; set; }
        public string? IdProofNumber { get; set; }
        public string? VoterEPIC { get; set; }
        public long? AadhaarNumber { get; set; }
        public string? UdidNo { get; set; }

        // Social / Personal Details
        public string? MaritalStatus { get; set; }
        public string? Education { get; set; }
        public string? InstituteSchool { get; set; }
        public string? Occupation { get; set; }
        public string? CumulativeAnnualIncome { get; set; }
        public string? PlaceOfEmployment { get; set; }

        // Household Details
        public string? HouseType { get; set; }
        public string? NumberOfFamilyMembers { get; set; }
        public List<string>? FacilitiesAtHome { get; set; }
        public string? AccessibilityFacilityDetails { get; set; }
        public string? LanguageSpokenAtHome { get; set; }

        // Disability Details
        public long? DisabilityType { get; set; }
        public string? Percentage { get; set; }
        public string? CertificateType { get; set; }
        public string? PlaceOfIssue { get; set; }
        public DateTime? IssueDate { get; set; }
        public DateTime? ValidTill { get; set; }

        // Aids & Appliances
        public List<string>? AidsAndAppliances { get; set; }

        // Benefits
        public List<OtherBenefit>? OtherBenefits { get; set; }

        // Pension
        public string? PensionReceiving { get; set; }
        public long? PensionScheme { get; set; }
        public int? PensionSince { get; set; }

        // Medical Details
        public string? AssociatedMedicalProblem { get; set; }
        public int? MedicalProblemSince { get; set; }

        // Services
        public List<long>? ServicesReceiving { get; set; }

        // Caregiver
        public string? Caregiver { get; set; }
        public long? CaregiverType { get; set; }
        public string? CaregiverName { get; set; }
        public string? CaregiverSalary { get; set; }

        // Other
        public int? EffectiveDobYear { get; set; }
    }


    public sealed class OtherBenefit
    {
        public string? Benefit { get; set; }
    }

    public sealed class DeserializedBeneficiaryData
    {
        public string Id { get; set; } = string.Empty;
        public BeneficiaryMetadata Data { get; set; } = new BeneficiaryMetadata();
    }
}
