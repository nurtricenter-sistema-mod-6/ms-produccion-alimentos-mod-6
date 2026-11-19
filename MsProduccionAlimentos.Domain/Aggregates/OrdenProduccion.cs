using MsProduccionAlimentos.Domain.Entities;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.Events;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Domain.Aggregates;

public class OrdenProduccion
{
    private readonly List<ItemOrden> _items = new();
    private readonly List<IDomainEvent> _eventos = new();

    public OrdenId Id { get; }
    public DateOnly Fecha { get; }
    public EstadoOrden Estado { get; private set; }
    // D6: la orden del corte D-1 no tiene encargado asignado; es null, nunca Guid.Empty.
    public Guid? EncargadoCocinaId { get; }
    public OrigenOrden Origen { get; }
    public string LoteProduccion { get; }
    public IReadOnlyList<ItemOrden> Items => _items.AsReadOnly();
    public IReadOnlyList<IDomainEvent> EventosOcurridos => _eventos.AsReadOnly();

    private OrdenProduccion() { LoteProduccion = null!; }  // EF Core

    private OrdenProduccion(OrdenId id, DateOnly fecha, Guid? encargadoCocinaId, string loteProduccion, OrigenOrden origen)
    {
        Origen = origen;
        Id = id;
        Fecha = fecha;
        Estado = EstadoOrden.Pendiente;
        EncargadoCocinaId = encargadoCocinaId;
        LoteProduccion = loteProduccion;
    }

    public static OrdenProduccion Generar(Guid encargadoCocinaId, string loteProduccion, DateOnly fecha)
    {
        if (encargadoCocinaId == Guid.Empty)
            throw ErroresProduccion.IdInvalido("encargadoCocinaId");
        if (string.IsNullOrWhiteSpace(loteProduccion))
            throw ErroresProduccion.LoteProduccionRequerido();

        return new(OrdenId.Crear(), fecha, encargadoCocinaId, loteProduccion, OrigenOrden.Manual);
    }

    /// <summary>
    /// S11: orden del corte D-1 (entregas_del_dia.confirmadas). Hay una sola por fecha (D5: índice
    /// único filtrado sobre Fecha con Origen = CORTE); el lote se deriva de la fecha.
    /// </summary>
    public static OrdenProduccion CrearDesdeCorte(DateOnly fecha) =>
        new(OrdenId.Crear(), fecha, null, $"CORTE-{fecha:yyyyMMdd}", OrigenOrden.Corte);

    public void AgregarItem(Guid recetaId, int cantidadRequerida)
    {
        if (Estado != EstadoOrden.Pendiente)
            throw ErroresProduccion.OrdenNoPendiente(Estado.ToString());

        _items.Add(ItemOrden.Crear(recetaId, cantidadRequerida));
    }

    public void MarcarItemPreparado(ItemOrdenId itemOrdenId, int cantidad)
    {
        var item = _items.FirstOrDefault(i => i.Id.Equals(itemOrdenId))
            ?? throw ErroresProduccion.ItemOrdenNoEncontrado(itemOrdenId.Valor);

        item.MarcarPreparado(cantidad);
    }

    public void Completar()
    {
        if (_items.Any(i => !i.EstaCompleto()))
            throw ErroresProduccion.OrdenConItemsIncompletos();

        Estado = EstadoOrden.Completada;
    }

    // S21 (INC-19): el agregado no lee el reloj; recibe el instante (UTC) de la cancelación.
    public void Cancelar(string motivo, DateTime fechaCancelacion)
    {
        if (Estado == EstadoOrden.Completada)
            throw ErroresProduccion.OrdenYaCompletada();
        if (string.IsNullOrWhiteSpace(motivo))
            throw ErroresProduccion.MotivoCancelacionRequerido();

        Estado = EstadoOrden.Cancelada;
        _eventos.Add(OrdenCancelada.Crear(Id, motivo, fechaCancelacion));
    }

    public void LimpiarEventos() => _eventos.Clear();
}
