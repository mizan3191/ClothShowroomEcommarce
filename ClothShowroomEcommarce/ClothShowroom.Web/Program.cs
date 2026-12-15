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
builder.Services.Configure<ClothShowroom.Common.PaymentSettings>(builder.Configuration.GetSection("Payments"));
builder.Services.Configure<ClothShowroom.Common.PaymentGatewaySettings>(builder.Configuration.GetSection("PaymentGateway"));
builder.Services.Configure<ClothShowroom.Common.AiSettings>(builder.Configuration.GetSection("AI"));
builder.Services.AddHttpClient("gateway", client => client.Timeout = TimeSpan.FromSeconds(35));
builder.Services.AddHttpClient("ai", client => client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddSingleton<BkashTokenCache>();
builder.Services.AddScoped<PaymentGatewayService>();
builder.Services.AddScoped<AiAnalyticsService>();
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<IPasswordHasher<CustomerAccount>, PasswordHasher<CustomerAccount>>();

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped(sp =>
    sp.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext());

builder.Services.AddDataAccessManagers();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<ShopperSession>();
builder.Services.AddSingleton<StorefrontAnalytics>();
builder.Services.AddSingleton<ChatService>();
// notifications are registered in DataAccess DI as singleton (INotificationManager)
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

// ---------------------------------------------------------------
// Hosted payment gateway endpoints (bKash / Nagad / simulation)
// ---------------------------------------------------------------
app.MapGet("/payment/start/{id:int}", async (int id, IOrderManager orders, PaymentGatewayService gateway, HttpContext ctx) =>
{
    var order = await orders.GetAsync(id);
    if (order is null) return Results.Redirect("/products");
    if (order.DueAmount <= 0 || !gateway.UsesGateway(order.RequestedPaymentMethod))
        return Results.Redirect($"/order-success/{id}");

    var (url, _) = await gateway.StartAsync(order, ctx.Connection.RemoteIpAddress?.ToString());
    return url is null
        ? Results.Redirect($"/order-success/{id}?pay=error")
        : Results.Redirect(url);
});

app.MapGet("/payment/bkash/callback", async (int orderId, IOrderManager orders, PaymentGatewayService gateway, HttpContext ctx) =>
{
    var order = await orders.GetAsync(orderId);
    if (order is null) return Results.Redirect("/products");

    var (paid, status, _) = await gateway.CompleteAsync(orderId, ClothShowroom.Domain.Enums.PaymentMethod.Bkash, ctx.Request.Query, ctx.Connection.RemoteIpAddress?.ToString());
    return Results.Redirect($"/order-success/{orderId}?pay={(paid ? "success" : status)}");
});

app.MapGet("/payment/nagad/callback", async (int orderId, IOrderManager orders, PaymentGatewayService gateway, HttpContext ctx) =>
{
    var order = await orders.GetAsync(orderId);
    if (order is null) return Results.Redirect("/products");

    var (paid, status, _) = await gateway.CompleteAsync(orderId, ClothShowroom.Domain.Enums.PaymentMethod.Nagad, ctx.Request.Query, ctx.Connection.RemoteIpAddress?.ToString());
    return Results.Redirect($"/order-success/{orderId}?pay={(paid ? "success" : status)}");
});

app.MapGet("/payment/simulate/{id:int}", async (int id, IOrderManager orders, PaymentGatewayService gateway) =>
{
    var order = await orders.GetAsync(id);
    if (order is null || !gateway.Simulation) return Results.Redirect("/products");

    var brand = order.RequestedPaymentMethod == ClothShowroom.Domain.Enums.PaymentMethod.Nagad ? "Nagad" : "bKash";
    var accent = order.RequestedPaymentMethod == ClothShowroom.Domain.Enums.PaymentMethod.Nagad ? "#ee7b30" : "#e2136e";
    var html = $$"""
        <!doctype html>
        <html lang="en"><head><meta charset="utf-8" />
        <meta name="viewport" content="width=device-width, initial-scale=1" />
        <title>{{brand}} payment — {{order.OrderNumber}}</title>
        <style>
          *{box-sizing:border-box} body{margin:0;font-family:system-ui,Segoe UI,sans-serif;background:#f6f4ef;color:#20241f;display:grid;place-items:center;min-height:100vh;padding:20px}
          .card{background:#fff;border-radius:18px;padding:30px;max-width:400px;width:100%;box-shadow:0 18px 50px rgba(0,0,0,.12);text-align:center}
          .brand{display:inline-block;background:{{accent}};color:#fff;font-weight:800;padding:6px 16px;border-radius:999px;letter-spacing:.02em}
          h1{font-size:1.3rem;margin:16px 0 4px} .amount{font-size:2rem;font-weight:800;margin:8px 0 2px}
          .muted{color:#6b6f6a;font-size:.85rem} .order{font-family:ui-monospace,monospace;background:#f3f1ec;padding:4px 10px;border-radius:8px;font-size:.8rem}
          .pay{display:block;width:100%;border:0;border-radius:10px;padding:13px;font-size:1rem;font-weight:700;color:#fff;background:{{accent}};cursor:pointer;margin-top:18px}
          .cancel{display:block;width:100%;border:0;background:none;color:#6b6f6a;margin-top:12px;cursor:pointer;text-decoration:underline;font-size:.85rem}
          .tag{margin-top:14px;font-size:.72rem;color:#9a9d98}
        </style></head><body>
        <div class="card">
          <span class="brand">{{brand}}</span>
          <h1>Confirm your payment</h1>
          <div class="muted">Paying {{System.Net.WebUtility.HtmlEncode(order.ContactName)}}</div>
          <div class="amount">৳{{order.DueAmount.ToString("N0")}}</div>
          <div class="order">{{order.OrderNumber}}</div>
          <form method="post">
            <button class="pay" name="decision" value="pay">Pay ৳{{order.DueAmount.ToString("N0")}}</button>
            <button class="cancel" name="decision" value="cancel">Cancel payment</button>
          </form>
          <div class="tag">Simulation mode — no real money is charged.</div>
        </div></body></html>
        """;
    return Results.Content(html, "text/html");
});

app.MapPost("/payment/simulate/{id:int}", async (int id, IOrderManager orders, PaymentGatewayService gateway, HttpContext ctx) =>
{
    var order = await orders.GetAsync(id);
    if (order is null) return Results.Redirect("/products");

    var decision = ctx.Request.Form["decision"].ToString();
    var (ok, error) = await gateway.CompleteSimulationAsync(order, decision == "pay");
    if (ok) return Results.Redirect($"/order-success/{id}?pay=success");
    return Results.Redirect($"/order-success/{id}?pay={(error == "cancelled" ? "cancel" : "failed")}");
});

app.Run();
