using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Domain.Events;

public sealed record OrdenCancelada(
    OrdenId OrdenId,
    string Motivo,
    DateTime FechaCancelacion) : IDomainEvent
{
    // S21 (INC-19): el instante llega del handler, que lo toma del TimeProvider inyectado.
    public static OrdenCancelada Crear(OrdenId ordenId, string motivo, DateTime fechaCancelacion) =>
        new(ordenId, motivo, fechaCancelacion);
}
