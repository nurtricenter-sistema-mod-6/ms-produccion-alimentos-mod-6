namespace MsProduccionAlimentos.Api.Seguridad;

/// <summary>
/// Matriz de roles del servicio (REGLAS-MINIMAS S3, D8 del plan P5; README, "Roles"). El rol
/// viaja en el claim "rol" del JWT emitido por el API Gateway.
/// </summary>
public static class Roles
{
    public const string Admin = "admin";
    public const string AdminCocina = "admin,cocina";
    public const string AdminCocinaRepartidor = "admin,cocina,repartidor";
}
