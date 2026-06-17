namespace FamilyHub.Web.Middleware;

public class BlockCrawlersMiddleware(RequestDelegate next, IHostEnvironment env)
{
    private static readonly string[] BlockedAgents =
    [
        // Search engines
        "Googlebot",
        "Googlebot-Image",
        "Googlebot-News",
        "Googlebot-Video",
        "Bingbot",
        "Slurp",
        "DuckDuckBot",
        "Baiduspider",
        "YandexBot",
        "Sogou",
        "Exabot",
        "facebot",
        "ia_archiver",
        // AI crawlers and training bots
        "GPTBot",
        "ChatGPT-User",
        "Google-Extended",
        "anthropic-ai",
        "ClaudeBot",
        "Claude-Web",
        "PerplexityBot",
        "Bytespider",
        "CCBot",
        "cohere-ai",
        "Diffbot",
        "Omgilibot",
        "omgili",
        "Applebot-Extended",
        "Amazonbot",
        "meta-externalagent",
        "YouBot",
        "Ai2Bot",
        "ImagesiftBot",
        "FacebookBot",
        "PetalBot",
        "SemrushBot",
        "AhrefsBot",
        "MJ12bot",
        "DotBot",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        if (!env.IsDevelopment())
        {
            var userAgent = context.Request.Headers.UserAgent.ToString();
            if (!string.IsNullOrEmpty(userAgent)
                && BlockedAgents.Any(bot => userAgent.Contains(bot, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive, nosnippet, noimageindex";
                return Task.CompletedTask;
            });
        }

        await next(context);
    }
}
