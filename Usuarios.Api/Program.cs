using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var generarSql = args.Contains("--sql-esquema");
if (!generarSql)
{
    Secret.Read(builder.Configuration, "Interno:Clave");
    Secret.Read(builder.Configuration, "Jwt:Key");
}
builder.Services.AddControllers();
builder.Services.AddSingleton<Jwt>();
builder.Services.AddScoped<IEstadoCuenta, EstadoRemoto>();
builder.Services.AddHttpClient("Auth", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["AuthUrl"] ?? "https://localhost:7161");
    client.Timeout = TimeSpan.FromSeconds(5);
    client.DefaultRequestHeaders.Add("X-Servicio", builder.Configuration["Interno:Clave"]);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddAuthentication("Bearer").AddScheme<AuthenticationSchemeOptions, BearerHandler>("Bearer", null);
builder.Services.AddAuthorization();
builder.Services.AddDbContext<UsuariosDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServer")));
var app = builder.Build();
if (generarSql)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<UsuariosDb>();
    Console.WriteLine(db.Database.GenerateCreateScript());
    return;
}
if (args.Contains("--crear-bd"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<UsuariosDb>().Database.EnsureCreatedAsync();
    return;
}
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public class EstadoRemoto(IHttpClientFactory clients, ILogger<EstadoRemoto> logger) : IEstadoCuenta
{
    public async Task<bool> Activa(string? id, string[] roles, CancellationToken ct)
    {
        if (id == null) return false;
        try
        {
            using var client = clients.CreateClient("Auth");
            using var response = await client.PostAsJsonAsync("api/auth/interno/estado", new { usuarioId = id, roles }, ct);
            return response.StatusCode == System.Net.HttpStatusCode.NoContent;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning("No se pudo verificar el estado de la cuenta en Auth.");
            return false;
        }
    }
}
