namespace MsProduccionAlimentos.Application.DTOs;

/// <summary>Origen: MANUAL (HTTP) o CORTE (entregas_del_dia.confirmadas). Fechas en UTC-4 (S23).</summary>
public record OrdenDto(
    Guid Id,
    DateOnly Fecha,
    string Estado,
    string LoteProduccion,
    int TotalItems,
    int ItemsCompletos,
    IReadOnlyList<ItemOrdenDto> Items,
    DateTimeOffset FechaCreacion,
    DateTimeOffset FechaModificacion);

/// <summary>A5: el cliente obtiene el itemId para marcarlo preparado.</summary>
public record ItemOrdenDto(Guid Id, Guid RecetaId, int CantidadRequerida, int CantidadPreparada);
