namespace ATOGRegistration.Workflow.Models.Enums
{
    /// <summary>
    /// Zone level of older workflows (State means no zone filter). New steps name a jurisdiction level by code instead
    /// (AssignmentParams.JurisdictionLevel): any master list, e.g. District › Office › Location or Division › Range › Beat.
    /// </summary>
    public enum WfZoneLevel : byte
    {
        State = 0,
        District = 1,
        Block = 2,
        GPU = 3
    }
}
