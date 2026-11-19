using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.Events;

namespace MsProduccionAlimentos.Tests.Domain;

public class OrdenProduccionTests
{
    // S21 (INC-19): el instante de la cancelación lo recibe el agregado; nunca lee el reloj.
    private static readonly DateTime Instante = new(2026, 3, 12, 18, 30, 0, DateTimeKind.Utc);

    // --- Generar ---

    [Fact]
    public void Generar_ConDatosValidos_CreaOrdenEnEstadoPendiente()
    {
        // Arrange
        var encargadoId = Guid.NewGuid();
        var lote = "LOTE-001";
        var fecha = DateOnly.FromDateTime(DateTime.Today);

        // Act
        var orden = OrdenProduccion.Generar(encargadoId, lote, fecha);

        // Assert
        Assert.Equal(EstadoOrden.Pendiente, orden.Estado);
    }

    // --- AgregarItem ---

    [Fact]
    public void AgregarItem_CuandoEstaPendiente_AgregaItemCorrectamente()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));
        var recetaId = Guid.NewGuid();

        // Act
        orden.AgregarItem(recetaId, 5);

        // Assert
        Assert.Single(orden.Items);
    }

    [Fact]
    public void AgregarItem_CuandoNoEstaPendiente_LanzaDomainException()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));
        orden.Cancelar("motivo de prueba", Instante);

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() => orden.AgregarItem(Guid.NewGuid(), 3));
        Assert.Equal("ORDEN_NO_PENDIENTE", ex.Codigo);
    }

    // --- Cancelar ---

    [Fact]
    public void Cancelar_CuandoEstaCompletada_LanzaDomainException()
    {
        // Arrange
        var recetaId = Guid.NewGuid();
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));
        orden.AgregarItem(recetaId, 1);
        orden.MarcarItemPreparado(orden.Items[0].Id, 1);
        orden.Completar();

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() => orden.Cancelar("motivo", Instante));
        Assert.Equal("ORDEN_YA_COMPLETADA", ex.Codigo);
    }

    [Fact]
    public void Cancelar_CuandoEstaPendiente_CambiaEstadoACancelada()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));

        // Act
        orden.Cancelar("motivo de cancelación", Instante);

        // Assert
        Assert.Equal(EstadoOrden.Cancelada, orden.Estado);
    }

    [Fact]
    public void Cancelar_CuandoEstaPendiente_PublicaEventoOrdenCancelada()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));

        // Act
        orden.Cancelar("motivo de cancelación", Instante);

        // Assert
        Assert.Contains(orden.EventosOcurridos, e => e is OrdenCancelada);
    }

    [Fact]
    public void Cancelar_CuandoEstaPendiente_FechaCancelacionEsElInstanteRecibido()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", new DateOnly(2026, 3, 12));

        // Act
        orden.Cancelar("motivo de cancelación", Instante);

        // Assert
        var evento = Assert.IsType<OrdenCancelada>(Assert.Single(orden.EventosOcurridos));
        Assert.Equal(Instante, evento.FechaCancelacion);
    }

    // --- Completar ---

    [Fact]
    public void Completar_CuandoTodosLosItemsCompletos_CambiaEstadoACompletada()
    {
        // Arrange
        var recetaId = Guid.NewGuid();
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));
        orden.AgregarItem(recetaId, 2);
        orden.MarcarItemPreparado(orden.Items[0].Id, 2);

        // Act
        orden.Completar();

        // Assert
        Assert.Equal(EstadoOrden.Completada, orden.Estado);
    }

    [Fact]
    public void Completar_CuandoHayItemsIncompletos_LanzaDomainException()
    {
        // Arrange
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-001", DateOnly.FromDateTime(DateTime.Today));
        orden.AgregarItem(Guid.NewGuid(), 3);
        // Item agregado pero no preparado

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() => orden.Completar());
        Assert.Equal("ORDEN_CON_ITEMS_INCOMPLETOS", ex.Codigo);
    }
}
