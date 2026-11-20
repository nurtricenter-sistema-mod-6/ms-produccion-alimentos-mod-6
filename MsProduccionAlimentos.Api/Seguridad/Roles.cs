namespace MsProduccionAlimentos.Api.Seguridad;

/// <summary>
/// Matriz de roles del servicio (S3; README, "Roles por endpoint"). El rol
/// viaja en el claim "rol" del JWT emitido por el API Gateway.
/// </summary>
public static class Roles
{
    public const string Admin = "admin";
    public const string AdminCocina = "admin,cocina";
    public const string AdminCocinaRepartidor = "admin,cocina,repartidor";
}
