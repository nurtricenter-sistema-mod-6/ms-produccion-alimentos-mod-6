using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Application.Interfaces;

public interface IOrdenRepository
{
    Task Agregar(OrdenProduccion orden);
    Task<OrdenProduccion?> ObtenerPorId(OrdenId id);
    Task<List<OrdenProduccion>> ObtenerTodos();

    /// <summary>D5 (S11): ¿ya existe la orden del corte D-1 de esa fecha?</summary>
    Task<bool> ExisteOrdenDeCorteAsync(DateOnly fecha, CancellationToken cancellationToken = default);
}
