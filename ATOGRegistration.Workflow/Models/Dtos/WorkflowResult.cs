namespace ATOGRegistration.Workflow.Models.Dtos
{
    public enum WorkflowErrorCode
    {
        None = 0,
        NotFound = 1,
        Forbidden = 2,
        Conflict = 3,
        Validation = 4,
        InvalidState = 5
    }

    public class WorkflowResult
    {
        public bool Success { get; init; }
        public string? Message { get; init; }
        public WorkflowErrorCode ErrorCode { get; init; }

        public static WorkflowResult Ok(string? message = null) => new() { Success = true, Message = message };

        public static WorkflowResult Fail(WorkflowErrorCode code, string message) =>
            new() { Success = false, ErrorCode = code, Message = message };
    }

    public sealed class WorkflowResult<T> : WorkflowResult
    {
        public T? Data { get; init; }

        public static WorkflowResult<T> Ok(T data, string? message = null) =>
            new() { Success = true, Data = data, Message = message };

        public static new WorkflowResult<T> Fail(WorkflowErrorCode code, string message) =>
            new() { Success = false, ErrorCode = code, Message = message };
    }

    public class WorkflowPage<T>
    {
        public IReadOnlyList<T> Items { get; init; } = Array.Empty<T>();
        public int TotalCount { get; init; }
        public int PageNumber { get; init; }
        public int PageSize { get; init; }
    }

    /// <summary>Thrown inside the engine to abort the current transaction with a user-facing error.</summary>
    public class WorkflowException : Exception
    {
        public WorkflowErrorCode Code { get; }

        public WorkflowException(WorkflowErrorCode code, string message) : base(message)
        {
            Code = code;
        }
    }
}
