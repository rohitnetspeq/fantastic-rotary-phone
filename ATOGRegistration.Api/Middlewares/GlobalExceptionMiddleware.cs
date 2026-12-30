using System.Text.Json;
using ATOGRegistration.Shared.Models;

namespace ATOGRegistration.Api.Middlewares
{
    public class GlobalExceptionMiddleware
    {
        // Same casing as the controllers' responses (success / message), so callers can read the message
        private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionMiddleware> _logger;
        private readonly IHostEnvironment _environment;

        public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception.");
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                context.Response.ContentType = "application/json";

                // While developing, the cause is shown where the request was made (e.g. the action's error toast)
                var message = "An error occurred while processing your request.";
                if (_environment.IsDevelopment())
                    message += $" ({ex.GetType().Name}: {ex.GetBaseException().Message})";
                var payload = ApiResponseDto<object>.Error(message);
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, SerializerOptions));
            }
        }
    }
}
