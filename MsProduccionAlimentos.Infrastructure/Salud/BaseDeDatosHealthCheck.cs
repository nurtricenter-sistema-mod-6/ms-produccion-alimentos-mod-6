using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MsProduccionAlimentos.Infrastructure.Persistence;

namespace MsProduccionAlimentos.Infrastructure.Salud;

/// <summary>
/// S8 (REGLAS-MINIMAS H2): abre una conexión real a SQL Server y ejecuta SELECT 1. No usa la
/// estrategia de reintentos del DbContext para que una base caída se informe en segundos.
/// </summary>
public sealed class BaseDeDatosHealthCheck : IHealthCheck
{
    private const int SegundosConexion = 3;
    private readonly NurTricenterDbContext _context;

    public BaseDeDatosHealthCheck(NurTricenterDbContext context)
    {
        _context = context;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var cadena = new SqlConnectionStringBuilder(_context.Database.GetConnectionString()) { ConnectTimeout = SegundosConexion };
            await using var conexion = new SqlConnection(cadena.ConnectionString);
            await conexion.OpenAsync(cancellationToken);
            await using var comando = new SqlCommand("SELECT 1", conexion) { CommandTimeout = SegundosConexion };
            await comando.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy("SQL Server responde.");
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException or TimeoutException)
        {
            return HealthCheckResult.Unhealthy("SQL Server no responde.", ex);
        }
    }
}
