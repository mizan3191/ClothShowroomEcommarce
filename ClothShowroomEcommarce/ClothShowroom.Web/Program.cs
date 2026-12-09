using ClothShowroom.DataAccess;
using ClothShowroom.DataAccess.DependencyInjection;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Web.Components;
using ClothShowroom.Web.Logging;
using ClothShowroom.Web.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Components;
using ClothShowroom.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(options =>
    {
        options.MaximumReceiveMessageSize = 10 * 1024 * 1024;
    });

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.Cookie.Name = "ClothShowroom.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Staff", policy => policy.RequireRole("Admin", "Manager", "Cashier"));
    options.AddPolicy("PageAccess", policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.AddRequirements(PageAccessRequirement.Instance);
    });
});
builder.Services.AddSingleton<IAuthorizationHandler, PageAccessHandler>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped(sp =>
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

builder.Services.AddDataAccessManagers();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<ShopperSession>();
builder.Services.AddSingleton<StorefrontAnalytics>();
builder.Services.AddSingleton<ChatService>();
builder.Services.AddScoped<InvoicePdfService>();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromDays(10);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ILoggerProvider, DbErrorLoggerProvider>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await DatabaseSeeder.SeedAsync(scope.ServiceProvider);
}

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        if (exception is not null)
        {
            try
            {
                var scopeFactory = context.RequestServices.GetRequiredService<IServiceScopeFactory>();
                await ExceptionLogWriter.WriteAsync(
                    scopeFactory,
                    exception,
                    context.Request.Path,
                    context.User.Identity?.Name);
            }
            catch
            {
                // The error page must still load even if logging fails.
            }
        }

        if (context.Response.HasStarted) return;

        context.Response.Clear();

        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new
            {
                error = "Something went wrong. The problem has been recorded."
            });
            return;
        }

        context.Response.Redirect("/error");
    });
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();
app.UseSession();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapGet("/api/images/{id:int}", async (int id, IImageManager images, HttpContext ctx) =>
{
    var img = await images.GetAsync(id);
    if (img is null) return Results.NotFound();
    ctx.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
    return Results.File(img.Data, img.ContentType);
});

app.MapGet("/api/invoice/{id:int}/pdf", async (int id, InvoicePdfService svc) =>
{
    var bytes = await svc.GenerateAsync(id);
    return Results.File(bytes, "application/pdf", $"invoice-{id}.pdf");
}).RequireAuthorization("Staff");

app.Run();
