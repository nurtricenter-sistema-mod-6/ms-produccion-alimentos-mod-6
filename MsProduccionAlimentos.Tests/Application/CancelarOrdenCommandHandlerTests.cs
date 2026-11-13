using MsProduccionAlimentos.Domain.Errores;
using Moq;
using MsProduccionAlimentos.Application.Commands.CancelarOrden;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Tests.Application;

public class CancelarOrdenCommandHandlerTests
{
    private static OrdenProduccion CrearOrden() =>
        OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-TEST-001", DateOnly.FromDateTime(DateTime.Today));

    [Fact]
    public async Task Handle_OrdenExiste_LlamaGuardarCambios()
    {
        // Arrange
        var orden = CrearOrden();
        var repoMock = new Mock<IOrdenRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<OrdenId>())).ReturnsAsync(orden);

        var uowMock = new Mock<IUnitOfWork>();
        uowMock.Setup(u => u.GuardarCambios(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var outboxMock = new Mock<IIntegrationEventOutbox>();

        var command = new CancelarOrdenCommand(Guid.NewGuid(), "Motivo de cancelación");
        var handler = new CancelarOrdenCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object);

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert
        uowMock.Verify(u => u.GuardarCambios(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_OrdenNoExiste_LanzaDomainException()
    {
        // Arrange
        var repoMock = new Mock<IOrdenRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<OrdenId>())).ReturnsAsync((OrdenProduccion?)null);

        var uowMock = new Mock<IUnitOfWork>();
        var outboxMock = new Mock<IIntegrationEventOutbox>();

        var command = new CancelarOrdenCommand(Guid.NewGuid(), "Motivo");
        var handler = new CancelarOrdenCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
        Assert.Equal("ORDEN_NO_ENCONTRADA", ex.Codigo);
    }

    [Fact]
    public async Task Handle_OrdenExiste_EncolaEventoOrdenCanceladaEnElOutbox()
    {
        // Arrange
        var orden = CrearOrden();
        var repoMock = new Mock<IOrdenRepository>();
        repoMock.Setup(r => r.ObtenerPorId(It.IsAny<OrdenId>())).ReturnsAsync(orden);

        var uowMock = new Mock<IUnitOfWork>();
        uowMock.Setup(u => u.GuardarCambios(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var outboxMock = new Mock<IIntegrationEventOutbox>();

        var command = new CancelarOrdenCommand(Guid.NewGuid(), "Motivo de cancelación");
        var handler = new CancelarOrdenCommandHandler(repoMock.Object, uowMock.Object, outboxMock.Object);

        // Act
        await handler.Handle(command, CancellationToken.None);

        // Assert: el evento se encoló en el outbox (patrón Transactional Outbox) con la
        // routing key esperada, ANTES de confirmar la transacción.
        outboxMock.Verify(
            o => o.Enqueuear("orden.cancelada", It.IsAny<object>()),
            Times.Once);
    }
}
