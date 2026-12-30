namespace ATOGRegistration.Api.Controllers.Workflow
{
    /// <summary>
    /// Documents attached to workflow actions are uploaded like dynamic form files (api/files/upload, folder
    /// "documents", through FileStorageService and its security scan) and stored in the API's
    /// wwwroot/uploads/documents/. The action then refers to the stored path; the workflow keeps it in its history.
    /// </summary>
    public static class WorkflowDocuments
    {
        public const string PathPrefix = "/uploads/documents/";

        /// <summary>A path in the uploaded documents folder (callers still check that the file exists).</summary>
        public static bool IsDocumentPath(string? path) =>
            !string.IsNullOrWhiteSpace(path)
            && path.StartsWith(PathPrefix, StringComparison.OrdinalIgnoreCase)
            && !path.Contains("..") && !path.Contains('\\')
            && path.Length <= 500;
    }
}
