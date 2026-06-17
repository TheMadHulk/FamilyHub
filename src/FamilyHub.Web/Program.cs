using System.Security.Claims;
using FamilyHub.Application.Options;
using AppGoogleOptions = FamilyHub.Application.Options.GoogleOptions;
using FamilyHub.Infrastructure;
using FamilyHub.Web.Auth;
using FamilyHub.Web.Components;
using FamilyHub.Web.Middleware;
using FamilyHub.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.HttpOverrides;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.Configure<OpenAiOptions>(builder.Configuration.GetSection(OpenAiOptions.SectionName));
builder.Services.Configure<AppGoogleOptions>(builder.Configuration.GetSection(AppGoogleOptions.SectionName));
builder.Services.Configure<MongoDbOptions>(builder.Configuration.GetSection(MongoDbOptions.SectionName));
builder.Services.Configure<VaultOptions>(builder.Configuration.GetSection(VaultOptions.SectionName));
builder.Services.Configure<RotaOptions>(builder.Configuration.GetSection(RotaOptions.SectionName));

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = GoogleDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;
    options.Cookie.MaxAge = TimeSpan.FromDays(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
})
.AddGoogle(options =>
{
    var google = builder.Configuration.GetSection(AppGoogleOptions.SectionName);
    options.ClientId = google["ClientId"] ?? "";
    options.ClientSecret = google["ClientSecret"] ?? "";
    options.Scope.Add("email");
    options.Scope.Add("profile");
    options.Scope.Add("https://www.googleapis.com/auth/calendar");
    options.AccessType = "offline";
    options.SaveTokens = true;
    options.Events.OnCreatingTicket = async context =>
    {
        var userService = context.HttpContext.RequestServices.GetRequiredService<FamilyHub.Application.Interfaces.IUserService>();
        var googleCalendar = context.HttpContext.RequestServices.GetRequiredService<FamilyHub.Application.Interfaces.IGoogleCalendarService>();
        var subject = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "";
        var email = context.Principal?.FindFirst(ClaimTypes.Email)?.Value ?? "";
        var name = context.Principal?.FindFirst(ClaimTypes.Name)?.Value ?? email;
        if (!string.IsNullOrEmpty(subject))
        {
            await userService.UpsertFromGoogleAsync(subject, email, name);
            var userId = await userService.GetUserIdByEmailAsync(email);
            var refreshToken = context.Properties?.GetTokenValue("refresh_token");
            if (userId.HasValue && !string.IsNullOrEmpty(refreshToken))
                await googleCalendar.StoreRefreshTokenAsync(userId.Value, refreshToken);
        }
    };
});

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddMudServices();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

await app.Services.InitializeDatabaseAsync();

if (!app.Environment.IsDevelopment())
{
    var forwardedHeaders = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };
    forwardedHeaders.KnownIPNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
    app.UseForwardedHeaders(forwardedHeaders);

    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseMiddleware<BlockCrawlersMiddleware>();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<GoogleWhitelistMiddleware>();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

if (!app.Environment.IsDevelopment())
    app.MapGet("/robots.txt", () => Results.Content(RobotsTxt.Content, "text/plain"));

app.MapGet("/signin", () =>
{
    var props = new AuthenticationProperties
    {
        RedirectUri = "/",
        IsPersistent = true,
        ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30)
    };
    return Results.Challenge(props, [GoogleDefaults.AuthenticationScheme]);
});
app.MapGet("/signout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
});

app.Run();
