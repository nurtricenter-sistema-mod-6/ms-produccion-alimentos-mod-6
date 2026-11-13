using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Domain.Aggregates;

namespace MsProduccionAlimentos.Tests.Arquitectura;

// REGLAS-MINIMAS A2 (S9): Application no usa el ORM y Domain no importa ORM, web ni broker.
public class CapasTests
{
    [Fact]
    public void Application_NoReferenciaEntityFrameworkCore()
    {
        // Arrange
        var ensamblado = typeof(IUnitOfWork).Assembly;

        // Act
        var referencias = ensamblado.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        // Assert
        Assert.DoesNotContain(referencias, n => n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Domain_NoReferenciaOrmNiMensajeria()
    {
        // Arrange
        var ensamblado = typeof(OrdenProduccion).Assembly;

        // Act
        var referencias = ensamblado.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

        // Assert
        Assert.DoesNotContain(referencias, n =>
            n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || n.StartsWith("RabbitMQ", StringComparison.Ordinal)
            || n.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
