using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

public static class Secret
{
    public static byte[] Read(IConfiguration config, string name)
    {
        var value = config[name];
        if (string.IsNullOrWhiteSpace(value) || Convert.FromBase64String(value).Length < 32)
            throw new InvalidOperationException($"Configura {name} con al menos 32 bytes en Base64.");
        return Convert.FromBase64String(value);
    }
}

public sealed class InternoAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var expected = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Interno:Clave"];
        var actual = context.HttpContext.Request.Headers["X-Servicio"].ToString();
        if (string.IsNullOrEmpty(expected) || !CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(actual), System.Text.Encoding.UTF8.GetBytes(expected)))
            context.Result = new UnauthorizedResult();
    }
}
