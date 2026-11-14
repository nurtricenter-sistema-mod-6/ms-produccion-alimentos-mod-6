namespace MsProduccionAlimentos.Application.DTOs;

/// <summary>A5: respuesta de POST /api/ordenes/desde-pedidos, la orden y sus paquetes como los devuelven sus GET.</summary>
public record OrdenConPaquetesDto(OrdenDto Orden, IReadOnlyList<PaqueteDto> Paquetes);
