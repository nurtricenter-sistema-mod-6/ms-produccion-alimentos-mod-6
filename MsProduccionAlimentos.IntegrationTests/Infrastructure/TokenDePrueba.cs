using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace MsProduccionAlimentos.IntegrationTests.Infrastructure;

/// <summary>
/// Genera un JWT con el mismo secreto, issuer y audience que el API Gateway (el secreto lo inyecta
/// la fábrica como Jwt:Secret), para probar los endpoints protegidos sin levantar el Gateway.
/// </summary>
public static class TokenDePrueba
{
    /// <summary>Secreto que solo existe en los tests (S6): appsettings.json no trae ninguno y la fábrica lo inyecta.</summary>
    public const string Secreto = "secreto-de-pruebas-de-integracion-de-al-menos-32-bytes";

    public static string Generar(string rol) => Generar(new[] { rol });

    // Un claim "rol" por elemento: con más de uno, el JWT lleva "rol" como lista (S8).
    public static string Generar(string[] roles)
    {
        var credenciales = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secreto)),
            SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, "tests") };
        claims.AddRange(roles.Select(r => new Claim("rol", r)));

        var token = new JwtSecurityToken(
            issuer: "nurtricenter-gateway",
            audience: "nurtricenter-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: credenciales);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
