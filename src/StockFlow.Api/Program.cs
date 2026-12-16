using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using StockFlow.Domain;
using StockFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key missing")));

builder.Services.AddDbContext<AppDb>(o => o.UseSqlServer(cfg.GetConnectionString("Db")));
builder.Services.AddScoped<OrderService>();
builder.Services.AddHostedService<ExpiryWorker>();
builder.Services.AddHostedService<OutboxWorker>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
    o.TokenValidationParameters = new() { IssuerSigningKey = key, ValidateIssuer = false, ValidateAudience = false });
builder.Services.AddAuthorization();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new() { Type = SecuritySchemeType.Http, Scheme = "bearer" });
    o.AddSecurityRequirement(new() { [new() { Reference = new() { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DomainException e) { await Results.Problem(e.Message, statusCode: 400).ExecuteAsync(ctx); }
    catch (DbUpdateException) { await Results.Problem("Conflict, try again", statusCode: 409).ExecuteAsync(ctx); }
});
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();

var hasher = new PasswordHasher<User>();
static int Uid(ClaimsPrincipal u) => int.Parse(u.FindFirstValue(ClaimTypes.NameIdentifier)!);

app.MapPost("/api/auth/register", async (Credentials c, AppDb db) =>
{
    if (string.IsNullOrWhiteSpace(c.Email) || c.Email.Length > 254 || c.Password is not { Length: >= 8 and <= 128 }) return Results.BadRequest("Email and 8+ char password required");
    var user = new User { Email = c.Email.Trim().ToLowerInvariant() };
    user.PasswordHash = hasher.HashPassword(user, c.Password);
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok();
});

app.MapPost("/api/auth/login", async (Credentials c, AppDb db) =>
{
    var email = (c.Email ?? "").Trim().ToLowerInvariant();
    var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
    if (user is null || hasher.VerifyHashedPassword(user, user.PasswordHash, c.Password ?? "") == PasswordVerificationResult.Failed)
        return Results.Unauthorized();
    var token = new JwtSecurityToken(
        claims: [new(ClaimTypes.NameIdentifier, user.Id.ToString()), new(ClaimTypes.Role, user.Role)],
        expires: DateTime.UtcNow.AddHours(2),
        signingCredentials: new(key, SecurityAlgorithms.HmacSha256));
    return Results.Ok(new { token = new JwtSecurityTokenHandler().WriteToken(token) });
});

var api = app.MapGroup("/api").RequireAuthorization();
var admin = new Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Roles = "Admin" };

api.MapGet("/products", async (AppDb db, string? search, string? stock, int page = 1, int pageSize = 10) =>
{
    var query = db.Products.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(search))
    {
        var term = search.Trim();
        query = query.Where(p => p.Name.Contains(term) || p.Sku.Contains(term));
    }
    query = stock switch
    {
        "low" => query.Where(p => p.OnHand - p.Reserved > 0 && p.OnHand - p.Reserved <= 5),
        "out" => query.Where(p => p.OnHand - p.Reserved == 0),
        "healthy" => query.Where(p => p.OnHand - p.Reserved > 5),
        _ => query
    };
    return await PageResult<Product>.From(query.OrderBy(p => p.Name).ThenBy(p => p.Id), page, pageSize);
});

api.MapGet("/dashboard", async (AppDb db, ClaimsPrincipal u) =>
{
    var isAdmin = u.IsInRole("Admin");
    var uid = Uid(u);
    var orders = db.Orders.AsNoTracking().Where(o => isAdmin || o.UserId == uid);
    var totalProducts = await db.Products.CountAsync();
    var available = await db.Products.SumAsync(p => p.OnHand - p.Reserved);
    var reserved = await db.Products.SumAsync(p => p.Reserved);
    var lowStock = await db.Products.CountAsync(p => p.OnHand - p.Reserved <= 5);
    var pending = await orders.CountAsync(o => o.Status == OrderStatus.Pending);
    var confirmed = await orders.CountAsync(o => o.Status == OrderStatus.Confirmed);
    var cancelled = await orders.CountAsync(o => o.Status == OrderStatus.Cancelled);
    var since = DateTime.UtcNow.Date.AddDays(-6);
    var activity = await orders.Where(o => o.CreatedAt >= since)
        .GroupBy(o => o.CreatedAt.Date)
        .Select(g => new { date = g.Key, count = g.Count() }).ToListAsync();
    var days = Enumerable.Range(0, 7).Select(i => new {
        date = since.AddDays(i).ToString("yyyy-MM-dd"),
        count = activity.FirstOrDefault(a => a.date == since.AddDays(i))?.count ?? 0
    });
    var recent = await orders.Include(o => o.Lines).ThenInclude(l => l.Product)
        .OrderByDescending(o => o.Id).Take(5).ToListAsync();
    var alerts = await db.Products.AsNoTracking().Where(p => p.OnHand - p.Reserved <= 5)
        .OrderBy(p => p.OnHand - p.Reserved).ThenBy(p => p.Id).Take(5).ToListAsync();
    return Results.Ok(new { totalProducts, available, reserved, lowStock, pending, confirmed, cancelled,
        activity = days, recent, alerts });
});

api.MapPost("/products", async (NewProduct n, AppDb db) =>
{
    if (string.IsNullOrWhiteSpace(n.Sku) || n.Sku.Length > 64 || string.IsNullOrWhiteSpace(n.Name) || n.Name.Length > 200 || n.Price < 0 || n.Price > 999999999) return Results.BadRequest("Invalid product");
    var p = new Product { Sku = n.Sku.Trim(), Name = n.Name.Trim(), Price = n.Price };
    db.Products.Add(p);
    await db.SaveChangesAsync();
    return Results.Ok(p);
}).RequireAuthorization(admin);

api.MapPost("/products/{id:int}/receive", async (int id, Receive r, AppDb db, ClaimsPrincipal u) =>
{
    var p = await db.Products.FindAsync(id);
    if (p is null) return Results.NotFound();
    p.Receive(r.Quantity);
    db.Movements.Add(new StockMovement { ProductId = id, OnHandDelta = r.Quantity, Reason = "Receive", UserId = Uid(u) });
    await db.SaveChangesAsync();
    return Results.Ok(p);
}).RequireAuthorization(admin);

api.MapGet("/products/{id:int}/movements", (int id, AppDb db) =>
    db.Movements.Where(m => m.ProductId == id).OrderByDescending(m => m.Id).Take(100).ToListAsync())
    .RequireAuthorization(admin);

api.MapGet("/movements", async (AppDb db, int? productId, string? reason, int page = 1, int pageSize = 10) =>
{
    var query = db.Movements.AsNoTracking().Include(m => m.Product).AsQueryable();
    if (productId.HasValue) query = query.Where(m => m.ProductId == productId.Value);
    if (!string.IsNullOrWhiteSpace(reason)) query = query.Where(m => m.Reason == reason);
    return await PageResult<StockMovement>.From(query.OrderByDescending(m => m.Id), page, pageSize);
}).RequireAuthorization(admin);

api.MapGet("/orders", async (AppDb db, ClaimsPrincipal u, string? status, string? search, int page = 1, int pageSize = 10) =>
{
    var id = Uid(u);
    var all = u.IsInRole("Admin");
    var query = db.Orders.AsNoTracking().Include(o => o.Lines).ThenInclude(l => l.Product)
        .Where(o => all || o.UserId == id);
    if (Enum.TryParse<OrderStatus>(status, true, out var parsed) && Enum.IsDefined(parsed))
        query = query.Where(o => o.Status == parsed);
    if (int.TryParse(search, out var orderId)) query = query.Where(o => o.Id == orderId);
    else if (!string.IsNullOrWhiteSpace(search))
    {
        var term = search.Trim();
        query = query.Where(o => o.Lines.Any(l => l.Product!.Name.Contains(term) || l.Product.Sku.Contains(term)));
    }
    return await PageResult<Order>.From(query.OrderByDescending(o => o.Id), page, pageSize);
});

api.MapPost("/orders", async (NewOrder n, HttpRequest req, OrderService s, ClaimsPrincipal u) =>
    Results.Ok(await s.CreateAsync(Uid(u), req.Headers["Idempotency-Key"].ToString(), n.Lines)));

api.MapPost("/orders/{id:int}/confirm", async (int id, OrderService s, ClaimsPrincipal u) =>
{ await s.ConfirmAsync(id, Uid(u), u.IsInRole("Admin")); return Results.NoContent(); });

api.MapPost("/orders/{id:int}/cancel", async (int id, OrderService s, ClaimsPrincipal u) =>
{ await s.CancelAsync(id, Uid(u), u.IsInRole("Admin")); return Results.NoContent(); });

// Wait for SQL Server, create schema, seed the admin
for (var i = 1; ; i++)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        await db.Database.MigrateAsync();
        if (!await db.Users.AnyAsync(u => u.Role == "Admin"))
        {
            var a = new User { Email = cfg["Seed:AdminEmail"]!.ToLowerInvariant(), Role = "Admin" };
            a.PasswordHash = hasher.HashPassword(a, cfg["Seed:AdminPassword"]!);
            db.Users.Add(a);
            await db.SaveChangesAsync();
        }
        break;
    }
    catch (Exception e) when (i < 20) { app.Logger.LogWarning("DB not ready: {m}", e.Message); await Task.Delay(3000); }
}
app.Run();

public partial class Program { }

record PageResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public static async Task<PageResult<T>> From(IQueryable<T> query, int page, int pageSize)
    {
        pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new(items, total, page, pageSize);
    }
}

record Credentials(string Email, string Password);
record NewProduct(string Sku, string Name, decimal Price);
record Receive(int Quantity);
record NewOrder(List<LineRequest> Lines);

class ExpiryWorker(IServiceScopeFactory scopes, ILogger<ExpiryWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<OrderService>().ExpireAsync();
            }
            catch (Exception e) { log.LogError(e, "Expiry failed"); }
        }
    }
}

// At-least-once delivery, meant for a single API instance
class OutboxWorker(IServiceScopeFactory scopes, ILogger<OutboxWorker> log, IConfiguration cfg) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDb>();
                var batch = await db.Outbox.Where(m => m.ProcessedAt == null).OrderBy(m => m.Id).Take(20).ToListAsync(stop);
                foreach (var m in batch)
                {
                    log.LogWarning("{Alert}", m.Message);
                    if (cfg["Smtp:Host"] is { Length: > 0 } host)
                    {
                        using var smtp = new System.Net.Mail.SmtpClient(host, 1025); // local Mailpit
                        await smtp.SendMailAsync("alerts@stockflow.local", cfg["Seed:AdminEmail"]!, "Low stock", m.Message, stop);
                    }
                    m.ProcessedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync(stop); // a failed send stays pending
                }
            }
            catch (Exception e) when (!stop.IsCancellationRequested) { log.LogError(e, "Outbox failed"); }
        }
    }
}
