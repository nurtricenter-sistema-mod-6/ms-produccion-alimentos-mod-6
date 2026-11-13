using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Application.Interfaces;

public interface IPaqueteRepository
{
    Task Agregar(Paquete paquete);
    Task<Paquete?> ObtenerPorId(PaqueteId id);

    /// <summary>D3 (S11): paquetes de un paciente para una fecha (para resolver la dirección pendiente).</summary>
    Task<List<Paquete>> ObtenerPorPacienteYFechaAsync(Guid pacienteId, DateOnly fecha, CancellationToken cancellationToken = default);
}
