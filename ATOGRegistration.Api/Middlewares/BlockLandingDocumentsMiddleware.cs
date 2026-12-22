using Microsoft.AspNetCore.Http;

namespace ATOGRegistration.Api.Middlewares
{
    public sealed class BlockLandingDocumentsMiddleware
    {
        private readonly RequestDelegate _next;
        public BlockLandingDocumentsMiddleware(RequestDelegate next) => _next = next;

        public Task InvokeAsync(HttpContext context)
        {
            if (context.Request.Path.StartsWithSegments("/uploads/CMSdocuments", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }
            return _next(context);
        }
    }
}
