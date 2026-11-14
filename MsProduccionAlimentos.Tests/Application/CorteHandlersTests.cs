using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsProduccionAlimentos.Application.Commands.EntregarALogistica;
using MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Tests.Application;

// S11 (D2, D3, D5) en los manejadores de Application, con los puertos simulados.
public class CorteHandlersTests
{
    private static readonly DateOnly Fecha = new(2026, 11, 14);
    private static readonly Guid PacienteId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private readonly Mock<IOrdenRepository> _ordenes = new();
    private readonly Mock<IPaqueteRepository> _paquetes = new();
    private readonly Mock<IReplicaCateringStore> _catering = new();
    private readonly Mock<IReplicaPlanesStore> _planes = new();

    private EntregasDelDiaConfirmadasManejador Manejador() =>
        new(_ordenes.Object, _paquetes.Object, _catering.Object, _planes.Object, NullLogger<EntregasDelDiaConfirmadasManejador>.Instance);

    private static string Corte(string planId) => $$"""
        { "fecha_entrega": "2026-11-14", "entregas": [
          { "entrega_id": "{{Guid.NewGuid()}}", "calendario_id": "{{Guid.NewGuid()}}", "contrato_id": null,
            "paciente_id": "{{PacienteId}}", "plan_nutricional_id": {{planId}}, "numero_dia": 3,
            "direccion_entrega": { "direccion": "Av. Busch 100", "referencia": null, "zona": null, "latitud": null, "longitud": null },
            "direccion_pendiente": false } ] }
        """;

    [Fact]
    public async Task Corte_FechaYaConOrdenDeCorte_NoCreaNada()
    {
        // Arrange
        _ordenes.Setup(o => o.ExisteOrdenDeCorteAsync(Fecha, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await Manejador().ManejarAsync(Corte("null"), CancellationToken.None);

        // Assert
        _ordenes.Verify(o => o.Agregar(It.IsAny<OrdenProduccion>()), Times.Never);
        _paquetes.Verify(p => p.Agregar(It.IsAny<Paquete>()), Times.Never);
    }

    [Fact]
    public async Task Corte_SinEntregas_LanzaFormatException()
    {
        // Act & Assert
        await Assert.ThrowsAsync<FormatException>(() =>
            Manejador().ManejarAsync("""{ "fecha_entrega": "2026-11-14", "entregas": [] }""", CancellationToken.None));
    }

    [Fact]
    public async Task Corte_EntregaConPlanSinDiaReplicado_ArmaPaquetePendienteRecetas()
    {
        // Arrange
        Paquete? agregado = null;
        _paquetes.Setup(p => p.Agregar(It.IsAny<Paquete>())).Callback<Paquete>(p => agregado = p).Returns(Task.CompletedTask);

        // Act
        await Manejador().ManejarAsync(Corte($"\"{Guid.NewGuid()}\""), CancellationToken.None);

        // Assert
        Assert.NotNull(agregado);
        Assert.Equal(EstadoPaquete.PendienteRecetas, agregado.Estado);
        Assert.True(agregado.Etiqueta.DatosPacientePendientes);
    }

    [Fact]
    public async Task Corte_PlanSinFechas_ResuelveElDiaPorNumeroDia()
    {
        // Arrange
        var planId = Guid.NewGuid();
        var recetaId = Guid.NewGuid();
        _planes.Setup(p => p.ObtenerDiaAsync(planId, Fecha, 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DiaPlanReplica { NumeroDia = 3, Recetas = { new RecetaDiaPlanReplica { RecetaId = recetaId, Cantidad = 1.5m, Nombre = "Avena", TipoComida = "DESAYUNO" } } });
        OrdenProduccion? orden = null;
        _ordenes.Setup(o => o.Agregar(It.IsAny<OrdenProduccion>())).Callback<OrdenProduccion>(o => orden = o).Returns(Task.CompletedTask);

        // Act
        await Manejador().ManejarAsync(Corte($"\"{planId}\""), CancellationToken.None);

        // Assert
        Assert.NotNull(orden);
        var item = Assert.Single(orden.Items);
        Assert.Equal(recetaId, item.RecetaId);
        Assert.Equal(1, item.CantidadRequerida);
    }

    [Fact]
    public async Task EntregarALogistica_DireccionPendienteSinCambioDelDia_LanzaDireccionPendiente()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes("Ana García", null, "87654321"));
        _paquetes.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync(paquete);
        var uow = new Mock<IUnitOfWork>();
        var handler = new EntregarALogisticaCommandHandler(_paquetes.Object, uow.Object, new Mock<IIntegrationEventOutbox>().Object, _catering.Object);

        // Act
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new EntregarALogisticaCommand(paquete.Id.Valor), CancellationToken.None));

        // Assert
        Assert.Equal("DIRECCION_PENDIENTE", ex.Codigo);
        uow.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task EntregarALogistica_DatosPendientesConReplica_LosCompletaYEntrega()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes(null, "Av. Busch 100", null));
        _paquetes.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync(paquete);
        _catering.Setup(c => c.ObtenerPacienteAsync(paquete.PacienteId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PacienteCatering { PacienteId = paquete.PacienteId, ContratoCateringId = Guid.NewGuid(), Nombre = "Ana García", NroIdentificacion = "87654321" });
        var handler = new EntregarALogisticaCommandHandler(_paquetes.Object, new Mock<IUnitOfWork>().Object, new Mock<IIntegrationEventOutbox>().Object, _catering.Object);

        // Act
        await handler.Handle(new EntregarALogisticaCommand(paquete.Id.Valor), CancellationToken.None);

        // Assert
        Assert.Equal(EstadoPaquete.EntregadoLogistica, paquete.Estado);
        Assert.Equal("Ana García", paquete.Etiqueta.NombrePaciente);
    }

    private static Paquete PaqueteListo(Etiqueta etiqueta)
    {
        var paquete = Paquete.Armar(PacienteId, OrdenId.Crear(), etiqueta, Fecha);
        paquete.AgregarPorcion(Guid.NewGuid(), 1m).Envasar();
        return paquete;
    }
}
