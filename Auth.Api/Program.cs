using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var generarSql = args.Contains("--sql-esquema");
if (!generarSql)
{
    Secret.Read(builder.Configuration, "Interno:Clave");
    Secret.Read(builder.Configuration, "Jwt:Key");
}
builder.Services.AddControllers();
builder.Services.AddSingleton<Jwt>();
builder.Services.AddScoped<IEstadoCuenta, EstadoCuenta>();
builder.Services.AddScoped<Flujos>();
builder.Services.AddDbContext<AuthDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServer")));
builder.Services.AddIdentityCore<Cuenta>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 12;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
}).AddRoles<IdentityRole>().AddEntityFrameworkStores<AuthDb>().AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(o =>
    o.TokenLifespan = TimeSpan.FromMinutes(builder.Configuration.GetValue("RecuperacionMinutos", 15)));

var auth = builder.Services.AddAuthentication("Bearer")
    .AddScheme<AuthenticationSchemeOptions, BearerHandler>("Bearer", null)
    .AddCookie("GoogleTemporal", o => { o.Cookie.SecurePolicy = CookieSecurePolicy.Always; o.ExpireTimeSpan = TimeSpan.FromMinutes(2); });

if (!string.IsNullOrWhiteSpace(builder.Configuration["Google:ClientId"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["Google:ClientSecret"]))
{
    var discovery = new ConfigurationManager<OpenIdConnectConfiguration>(
        "https://accounts.google.com/.well-known/openid-configuration",
        new OpenIdConnectConfigurationRetriever());
    auth.AddOAuth("Google", o =>
    {
        o.SignInScheme = "GoogleTemporal";
        o.ClientId = builder.Configuration["Google:ClientId"]!;
        o.ClientSecret = builder.Configuration["Google:ClientSecret"]!;
        o.AuthorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        o.TokenEndpoint = "https://oauth2.googleapis.com/token";
        o.CallbackPath = "/signin-google";
        o.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
        o.UsePkce = true;
        o.Scope.Add("openid");
        o.Scope.Add("email");
        o.Scope.Add("profile");
        o.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            context.Response.Redirect(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(
                context.RedirectUri, "nonce", context.Properties.Items["nonce"]!));
            return Task.CompletedTask;
        };
        o.Events.OnCreatingTicket = async context =>
        {
            var metadata = await discovery.GetConfigurationAsync(context.HttpContext.RequestAborted);
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(context.TokenResponse.Response!.RootElement.GetProperty("id_token").GetString()!,
                new TokenValidationParameters
                {
                    ValidIssuers = [metadata.Issuer, "accounts.google.com"],
                    ValidAudience = o.ClientId, IssuerSigningKeys = metadata.SigningKeys,
                    ValidateIssuerSigningKey = true, ValidateLifetime = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256], ClockSkew = TimeSpan.Zero
                }, out _);
            var subject = principal.FindFirst("sub")?.Value;
            var email = principal.FindFirst("email")?.Value;
            if (principal.FindFirst("nonce")?.Value != context.Properties.Items["nonce"] ||
                !string.Equals(principal.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
                throw new SecurityTokenValidationException("Identidad externa inválida.");
            context.Identity!.AddClaims([new Claim("sub", subject), new Claim("email", email),
                new Claim("name", principal.FindFirst("name")?.Value ?? email)]);
        };
        o.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = 401;
            return context.Response.WriteAsync("No se pudo autenticar con Google.");
        };
    });
}

builder.Services.AddAuthorization();
foreach (var nombre in new[] { "Usuarios", "Notificaciones" })
{
    builder.Services.AddHttpClient(nombre, client =>
    {
        client.BaseAddress = new Uri(builder.Configuration[$"Servicios:{nombre}"]!);
        client.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Servicios:TimeoutSegundos", 5));
        client.DefaultRequestHeaders.Add("X-Servicio", builder.Configuration["Interno:Clave"]);
    }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
}
var app = builder.Build();
if (generarSql)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AuthDb>();
    Console.WriteLine(db.Database.GenerateCreateScript());
    return;
}
using (var scope = app.Services.CreateScope())
{
    if (args.Contains("--crear-bd"))
        await scope.ServiceProvider.GetRequiredService<AuthDb>().Database.EnsureCreatedAsync();
    await Semilla.Crear(scope.ServiceProvider, builder.Configuration);
}
if (args.Contains("--crear-bd")) return;
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public class Cuenta : IdentityUser
{
    public bool Activa { get; set; }
}
public class AuthDb(DbContextOptions<AuthDb> options) : IdentityDbContext<Cuenta>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Cuenta>().HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex");
    }
}
public class EstadoCuenta(UserManager<Cuenta> users) : IEstadoCuenta
{
    public async Task<bool> Activa(string? id, string[] roles, CancellationToken ct)
    {
        if (id == null) return false;
        var cuenta = await users.FindByIdAsync(id);
        return cuenta is { Activa: true } && (await users.GetRolesAsync(cuenta)).ToHashSet().SetEquals(roles);
    }
}
public static class Semilla
{
    public static async Task Crear(IServiceProvider services, IConfiguration config)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var rol in new[] { "Cliente", "Administrador" })
            if (!await roles.RoleExistsAsync(rol)) Verificar(await roles.CreateAsync(new IdentityRole(rol)));

        var email = config["Admin:Correo"];
        var password = config["Admin:Clave"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return;
        var users = services.GetRequiredService<UserManager<Cuenta>>();
        if ((await users.GetUsersInRoleAsync("Administrador")).Any()) return;
        if (await users.FindByEmailAsync(email) != null)
            throw new InvalidOperationException("El correo del administrador inicial debe ser exclusivo.");
        await using var tx = await services.GetRequiredService<AuthDb>().Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable);
        var cuenta = new Cuenta { Email = email, UserName = email, Activa = true };
        Verificar(await users.CreateAsync(cuenta, password));
        Verificar(await users.AddToRoleAsync(cuenta, "Administrador"));
        if (!await services.GetRequiredService<Flujos>().Perfil(cuenta.Id, "Administrador inicial"))
            throw new InvalidOperationException("Inicia Usuarios.Api para crear el perfil del administrador inicial.");
        await tx.CommitAsync();
    }

    public static void Verificar(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Code)));
    }
}
