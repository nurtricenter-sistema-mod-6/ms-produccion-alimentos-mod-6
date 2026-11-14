using MsProduccionAlimentos.Domain.Errores;
using Moq;
using MsProduccionAlimentos.Application.Commands.EntregarALogistica;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.IntegrationEvents;
using MsProduccionAlimentos.Application.ReadModels;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Tests.Application;

public class EntregarALogisticaCommandHandlerTests
{
    private static Paquete CrearPaqueteSinPorciones()
    {
        var ordenId = OrdenId.De(Guid.NewGuid());
        var etiqueta = Etiqueta.Crear("Ana López", "Calle 1", "12345");
        return Paquete.Armar(Guid.NewGuid(), ordenId, etiqueta, DateOnly.FromDateTime(DateTime.Today));
    }

    private static Mock<IReplicaCateringStore> ReplicaCon(Paquete paquete, Guid? contratoId)
    {
        var replica = new Mock<IReplicaCateringStore>();
        replica.Setup(r => r.ObtenerPacienteAsync(paquete.PacienteId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PacienteCatering { PacienteId = paquete.PacienteId, ContratoCateringId = contratoId });
        return replica;
    }

    [Fact]
    public async Task Handle_PaqueteListoConContratoEnLaReplica_PublicaPaquetesListosConEseContrato()
    {
        // Arrange
        var paquete = CrearPaqueteSinPorciones();
        var contratoId = Guid.NewGuid();

        var repoMock = new Mock<IPaqueteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync(paquete);

        var uowMock = new Mock<IUnitOfWork>();
        uowMock.Setup(u => u.GuardarCambios(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        object? publicado = null;
        var outboxMock = new Mock<IIntegrationEventOutbox>();
        outboxMock.Setup(o => o.Enqueuear("paquetes.listos", It.IsAny<object>()))
            .Callback<string, object>((_, evento) => publicado = evento);

        var command = new EntregarALogisticaCommand(Guid.NewGuid());
        var handler = new EntregarALogisticaCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object, ReplicaCon(paquete, contratoId).Object);

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        var evento = Assert.IsType<PaquetesListosParaEntregaIntegrationEvent>(publicado);
        Assert.Equal(contratoId, Assert.Single(evento.Paquetes).ContratoCateringId);
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Handle_SinContratoEnLaReplica_LanzaContratoPendienteYNoPublica(bool hayReplica)
    {
        // Arrange — D6: nunca se publica un contratoCateringId inventado (Guid.Empty)
        var paquete = CrearPaqueteSinPorciones();

        var repoMock = new Mock<IPaqueteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync(paquete);

        var uowMock = new Mock<IUnitOfWork>();
        var outboxMock = new Mock<IIntegrationEventOutbox>();
        var replica = hayReplica ? ReplicaCon(paquete, null) : new Mock<IReplicaCateringStore>();

        var command = new EntregarALogisticaCommand(Guid.NewGuid());
        var handler = new EntregarALogisticaCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object, replica.Object);

        // Act
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));

        // Assert
        Assert.Equal("CONTRATO_PENDIENTE", ex.Codigo);
        outboxMock.Verify(o => o.Enqueuear(It.IsAny<string>(), It.IsAny<object>()), Times.Never);
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_PaqueteNoExiste_LanzaDomainException()
    {
        // Arrange
        var repoMock = new Mock<IPaqueteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync((Paquete?)null);

        var uowMock = new Mock<IUnitOfWork>();

        var command = new EntregarALogisticaCommand(Guid.NewGuid());
        var handler = new EntregarALogisticaCommandHandler(repoMock.Object, uowMock.Object, new Mock<IIntegrationEventOutbox>().Object, new Mock<IReplicaCateringStore>().Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Equal("PAQUETE_NO_ENCONTRADO", ex.Codigo);
    }

    [Fact]
    public async Task Handle_PaqueteConPorcionSinEnvasar_LanzaDomainException()
    {
        // Arrange — una porción sin envasar impide que MarcarListo() complete
        var paquete = CrearPaqueteSinPorciones();
        paquete.AgregarPorcion(Guid.NewGuid(), 1); // porción no envasada

        var repoMock = new Mock<IPaqueteRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<PaqueteId>())).ReturnsAsync(paquete);

        var uowMock = new Mock<IUnitOfWork>();

        var command = new EntregarALogisticaCommand(Guid.NewGuid());
        var handler = new EntregarALogisticaCommandHandler(repoMock.Object, uowMock.Object, new Mock<IIntegrationEventOutbox>().Object, new Mock<IReplicaCateringStore>().Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Equal("PORCIONES_SIN_ENVASAR", ex.Codigo);
    }
}
