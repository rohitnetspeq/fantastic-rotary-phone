namespace ATOGRegistration.Workflow.Models.Enums
{
    /// <summary>Where a user, role or role assignment in the workflow's own directory came from.</summary>
    public enum WfDirectorySource : byte
    {
        /// <summary>Entered by an administrator; never changed by a sync.</summary>
        Local = 1,

        /// <summary>Copied from the single sign-on server; read-only here and replaced on every sync.</summary>
        Sso = 2
    }
}
