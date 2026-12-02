namespace Bookshop_App_BE.Auth;

// The sign-in cookie is SameSite=None, so other sites could make the browser send it with a form post.
// Requiring a custom header blocks that: browsers only add it after a CORS preflight, which only our React app passes.
public static class RequestedWithHeaderMiddleware
{
    public const string HeaderName = "X-Requested-With";

    public static IApplicationBuilder UseRequestedWithHeaderCheck(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var isSafe = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) ||
                         HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method);

            if (!isSafe && !context.Request.Headers.ContainsKey(HeaderName))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync($"Missing {HeaderName} header");
                return;
            }

            await next();
        });
}
