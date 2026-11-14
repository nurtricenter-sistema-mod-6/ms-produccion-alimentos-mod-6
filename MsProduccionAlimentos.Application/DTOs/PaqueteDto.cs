namespace MsProduccionAlimentos.Application.DTOs;

/// <summary>Fechas de auditoría en UTC-4 (S23).</summary>
public record PaqueteDto(
    Guid Id,
    Guid PacienteId,
    Guid OrdenId,
    DateOnly Fecha,
    string Estado,
    string? NombrePaciente,
    bool DireccionPendiente,
    bool DatosPacientePendientes,
    int TotalPorciones,
    IReadOnlyList<PorcionDto> Porciones,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);

/// <summary>A5: el cliente obtiene el porcionId para envasarla.</summary>
public record PorcionDto(Guid Id, Guid RecetaId, decimal Cantidad, bool EstaEnvasada);
