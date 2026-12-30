namespace ATOGRegistration.Payment.Models.Dtos
{
    public enum PaymentErrorCode
    {
        None = 0,
        Validation = 1,
        NotFound = 2,
        Forbidden = 3,
        Conflict = 4,
        InvalidState = 5,

        /// <summary>The gateway refused the request or could not be reached.</summary>
        Gateway = 6
    }

    public class PaymentResult
    {
        public bool Success { get; init; }
        public string? Message { get; init; }
        public PaymentErrorCode ErrorCode { get; init; }

        public static PaymentResult Ok(string? message = null) => new() { Success = true, Message = message };
        public static PaymentResult Fail(PaymentErrorCode code, string message) => new() { ErrorCode = code, Message = message };
    }

    public class PaymentResult<T> : PaymentResult
    {
        public T? Data { get; init; }

        public static PaymentResult<T> Ok(T data, string? message = null) => new() { Success = true, Data = data, Message = message };
        public static new PaymentResult<T> Fail(PaymentErrorCode code, string message) => new() { ErrorCode = code, Message = message };
    }

    public class PaymentException : Exception
    {
        public PaymentErrorCode Code { get; }

        public PaymentException(PaymentErrorCode code, string message, Exception? inner = null)
            : base(message, inner)
        {
            Code = code;
        }
    }
}
