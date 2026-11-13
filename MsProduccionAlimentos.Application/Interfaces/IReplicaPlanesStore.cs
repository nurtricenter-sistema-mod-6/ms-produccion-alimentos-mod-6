using MsProduccionAlimentos.Application.ReadModels;

namespace MsProduccionAlimentos.Application.Interfaces;

/// <summary>
/// Acceso a la réplica local de planes nutricionales. Los cambios quedan en el DbContext del
/// scope y se guardan junto con el registro del inbox (misma transacción del consumidor).
/// </summary>
public interface IReplicaPlanesStore
{
    /// <summary>Reemplaza la foto completa del plan (días y recetas) o la crea si no existía.</summary>
    Task ReemplazarPlanAsync(PlanReplica plan, CancellationToken cancellationToken = default);

    /// <summary>
    /// Día del plan con sus recetas: por fecha; si el plan no trae fechas, por número de día.
    /// </summary>
    Task<DiaPlanReplica?> ObtenerDiaAsync(Guid planId, DateOnly fecha, int numeroDia, CancellationToken cancellationToken = default);
}
