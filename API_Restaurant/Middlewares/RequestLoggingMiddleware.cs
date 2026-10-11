
using System.Diagnostics;

namespace API_Restaurant.Middlewares
{
    public class RequestLoggingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<RequestLoggingMiddleware> _logger;

        public RequestLoggingMiddleware(
            RequestDelegate next,
            ILogger<RequestLoggingMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var stopwatch = Stopwatch.StartNew();

            var method = context.Request.Method;
            var path = context.Request.Path;

            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                if (!context.Response.HasStarted)
                {
                    context.Response.StatusCode =
                        StatusCodes.Status500InternalServerError;
                }

                _logger.LogError(
                    ex,
                    "Request failed: {Method} {Path}",
                    method,
                    path
                );

                throw;
            }
            finally
            {
                stopwatch.Stop();

                var statusCode = context.Response.StatusCode;
                var elapsedMs = stopwatch.ElapsedMilliseconds;

                if (statusCode >= 500)
                {
                    _logger.LogError(
                        "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
                        method,
                        path,
                        statusCode,
                        elapsedMs
                    );
                }
                else if (statusCode >= 400)
                {
                    _logger.LogWarning(
                        "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
                        method,
                        path,
                        statusCode,
                        elapsedMs
                    );
                }
                else
                {
                    _logger.LogInformation(
                        "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms",
                        method,
                        path,
                        statusCode,
                        elapsedMs
                    );
                }
            }
        }
    }
}
