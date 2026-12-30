namespace ATOGRegistration.Workflow
{
    /// <summary>
    /// Which master lists hold the organisation (configuration section "Workflow:Organisation"). Departments, sections
    /// and designations are kept in the masters; the workflow keeps a read-only copy (utblWfOrgUnits, utblWfDesignations)
    /// so steps and postings keep their ids.
    /// </summary>
    public class WorkflowOrganisationOptions
    {
        public const string SectionName = "Workflow:Organisation";

        /// <summary>
        /// The top list of departments / sections. Every list under it (Section under Department, Wing under Section, …)
        /// is part of the same tree.
        /// </summary>
        public string UnitList { get; set; } = "department";

        /// <summary>
        /// The list of designations. An item's seniority is its "level" attribute (e.g. {"level": 8}), which conditions
        /// read as applicant.designationLevel.
        /// </summary>
        public string DesignationList { get; set; } = "designation";
    }
}
