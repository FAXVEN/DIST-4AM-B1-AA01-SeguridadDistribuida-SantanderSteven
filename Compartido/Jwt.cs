using System.IdentityModel.Tokens.Jwt;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

public sealed class Jwt(IConfiguration config)
{
    private readonly JwtSecurityTokenHandler handler = new() { MapInboundClaims = false };
    private readonly SymmetricSecurityKey key = new(Secret.Read(config, "Jwt:Key"));
    private const string Issuer = "AA01.Auth";
    private const string Audience = "AA01.Servicios";

    public string Emitir(string id, IEnumerable<string> roles)
    {
        var claims = roles.Select(r => new System.Security.Claims.Claim("role", r)).ToList();
        claims.Add(new("sub", id));
        claims.Add(new("jti", Guid.NewGuid().ToString()));
        return handler.WriteToken(new JwtSecurityToken(Issuer, Audience, claims,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(15), new SigningCredentials(key, SecurityAlgorithms.HmacSha256)));
    }

    public System.Security.Claims.ClaimsPrincipal Validar(string token) =>
        handler.ValidateToken(token, new TokenValidationParameters
        {
            ValidIssuer = Issuer, ValidAudience = Audience, IssuerSigningKey = key,
            ValidateIssuerSigningKey = true, ValidateIssuer = true, ValidateAudience = true,
            ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256], RoleClaimType = "role"
        }, out _);
}

public class BearerHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, Jwt jwt) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return AuthenticateResult.NoResult();

        try
        {
            var principal = jwt.Validar(header[7..]);
            var validator = Context.RequestServices.GetService<IEstadoCuenta>();
            if (validator != null && !await validator.Activa(principal.FindFirst("sub")?.Value,
                principal.FindAll("role").Select(c => c.Value).ToArray(), Context.RequestAborted))
                return AuthenticateResult.Fail("Cuenta no disponible.");
            return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return AuthenticateResult.Fail("Token inválido.");
        }
    }
}

public interface IEstadoCuenta
{
    Task<bool> Activa(string? id, string[] roles, CancellationToken ct);
}
