using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Estoque.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Rotativa.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddMemoryCache();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("recuperar-senha", contexto => RateLimitPartition.GetFixedWindowLimiter(
        contexto.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 6, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});

var permitirHttp = builder.Configuration.GetValue<bool>("Authentication:AllowHttp");

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("A connection string 'DefaultConnection' não foi configurada.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString,
        builder.Configuration["Database:ServerVersion"] is { Length: > 0 } versao
            ? ServerVersion.Parse(versao)
            : ServerVersion.AutoDetect(connectionString)));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = permitirHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        options.SlidingExpiration = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events.OnValidatePrincipal = async contexto =>
        {
            var email = contexto.Principal?.FindFirstValue(ClaimTypes.Email);
            if (string.IsNullOrEmpty(email))
            {
                contexto.RejectPrincipal();
                return;
            }

            var banco = contexto.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var conta = await banco.Usuarios.AsNoTracking().Where(u => u.Email == email)
                .Select(u => new { u.Ativo, u.Perfil }).FirstOrDefaultAsync(contexto.HttpContext.RequestAborted);
            if (conta?.Ativo != true || contexto.Principal?.IsInRole(conta.Perfil ?? "Usuario") != true)
                contexto.RejectPrincipal();
        };
    });
builder.Services.AddAuthorization(Estoque.Models.PermissoesEstoque.Configurar);

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

if (!permitirHttp)
    app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseRotativa();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute(name: "default", pattern: "{controller=Account}/{action=Login}/{id?}");
app.Run();
