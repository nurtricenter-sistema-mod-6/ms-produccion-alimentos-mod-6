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
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);
