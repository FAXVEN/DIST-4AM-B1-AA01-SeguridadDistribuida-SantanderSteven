using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var generarSql = args.Contains("--sql-esquema");
if (!generarSql)
{
    Secret.Read(builder.Configuration, "Interno:Clave");
}
builder.Services.AddControllers();
builder.Services.AddDbContext<CorreoDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("SqlServer")));
var app = builder.Build();
if (generarSql)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CorreoDb>();
    Console.WriteLine(db.Database.GenerateCreateScript());
    return;
}
if (args.Contains("--crear-bd"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<CorreoDb>().Database.EnsureCreatedAsync();
    return;
}
app.UseHttpsRedirection();
app.MapControllers();
app.Run();
