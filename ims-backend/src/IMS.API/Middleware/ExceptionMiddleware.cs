using IMS.Application.Common.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IMS.API.Middleware
{
    public class ExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionMiddleware> _logger;
        private readonly IHostEnvironment _env;

        public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger, IHostEnvironment env)
        {
            _next = next;
            _logger = logger;
            _env = env;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                var statusCode = ex switch
                {
                    UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
                    ForbiddenAccessException => StatusCodes.Status403Forbidden,
                    NotFoundException => StatusCodes.Status404NotFound,
                    BadRequestException => StatusCodes.Status400BadRequest,
                    DbUpdateConcurrencyException => StatusCodes.Status409Conflict,
                    DbUpdateException { InnerException: PostgresException
                        { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation } }
                        => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status500InternalServerError
                };

                var isServerError = statusCode == StatusCodes.Status500InternalServerError;
                if (isServerError)
                    _logger.LogError(ex, "Unhandled exception");

                context.Response.StatusCode = statusCode;
                await context.Response.WriteAsJsonAsync(new
                {
                    success = false,
                    // Internal error text (SQL etc.) must not reach production clients.
                    message = statusCode == StatusCodes.Status409Conflict
                        ? "The record was changed, already exists or is in use. Please reload and try again."
                        : isServerError && !_env.IsDevelopment() ? "An unexpected error occurred." : ex.Message,
                    statusCode
                });
            }
        }
    }
}
