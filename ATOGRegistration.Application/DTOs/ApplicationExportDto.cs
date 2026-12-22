namespace ATOGRegistration.Application.DTOs
{
    public class ApplicationExportDto
    {
        // Application / Survey
        //public string ApplicationID { get; set; } = default!;
        public string? ApplicationNumber { get; set; }
        public string? Survey { get; set; }
        public DateTime? SurveyDate { get; set; }

        // Personal Details
        public string? Beneficiary { get; set; }
        public string? Gender { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public int? Age { get; set; }
        public string? FatherName { get; set; }
        public string? MotherName { get; set; }
        public string? MaritalStatus { get; set; }

        // Address
        public string? PermanentAddress { get; set; }
        public string? PresentAddress { get; set; }
        public string? District { get; set; }
        public string? Block { get; set; }
        public string? GPU { get; set; }
        public string? PresentDistrict { get; set; }
        public string? PresentBlock { get; set; }
        public string? PresentGPU { get; set; }
        public string? HouseNo { get; set; }
        public string? PinNumber { get; set; }
        public string? SameAsPermanentAddress { get; set; }

        // Contact Details
        public string? ContactNumber { get; set; }
        public string? AlternateMobileNumber { get; set; }
        public string? AdditionalContactPerson { get; set; }
        public string? AdditionalContactNumber { get; set; }

        // Identity
        public string? AadhaarNumber { get; set; }
        public string? ResidencyStatus { get; set; }
        public string? DocumentType { get; set; }
        public string? DocumentNumber { get; set; }
        public string? IdProofNumber { get; set; }
        public string? VoterEPIC { get; set; }

        // Education / Employment
        public string? Education { get; set; }
        public string? InstituteSchool { get; set; }
        public string? Occupation { get; set; }
        public string? PlaceOfEmployment { get; set; }
        public string? CumulativeAnnualIncome { get; set; }

        // Household
        public string? HouseType { get; set; }
        public string? NumberOfFamilyMembers { get; set; }
        public string? Facilities { get; set; } = string.Empty;
        public string? AccessibilityFacilityDetails { get; set; }
        public string? LanguageSpokenAtHome { get; set; }

        // Disability
        public string? Disability { get; set; }
        public string? DisabilityPercentage { get; set; }
        public string? CertificateType { get; set; }
        public string? CertificatePlaceOfIssue { get; set; }
        public DateTime? CertificateIssueDate { get; set; }
        public DateTime? CertificateValidTill { get; set; }
        public string? UDIDNo { get; set; }

        // Aids & Appliances
        public string? AidsAndAppliances { get; set; }

        // Pension
        public string? PensionReceiving { get; set; }
        public string? PensionScheme { get; set; }
        public int? PensionSince { get; set; }

        // Medical
        public string? AssociatedMedicalProblem { get; set; }
        public int? MedicalProblemSince { get; set; }

        // Services
        public string? ServiceReceiving { get; set; }

        // Benefits
        public string? OtherBenefits { get; set; }

        // Caregiver
        public string? Caregiver { get; set; }
        public string? CaregiverType { get; set; }
        public string? CaregiverName { get; set; }
        public string? CaregiverSalary { get; set; }

        // Submitted
        public string? SubmittedBy { get; set; }
    }
}
