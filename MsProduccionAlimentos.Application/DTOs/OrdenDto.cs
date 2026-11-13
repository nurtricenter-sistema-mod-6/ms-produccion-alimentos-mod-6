namespace MsProduccionAlimentos.Application.DTOs;

/// <summary>Origen: MANUAL (HTTP) o CORTE (entregas_del_dia.confirmadas). Fechas en UTC-4 (S23).</summary>
public record OrdenDto(
    Guid Id,
    DateOnly Fecha,
    string Estado,
    string LoteProduccion,
    int TotalItems,
    int ItemsCompletos,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);
