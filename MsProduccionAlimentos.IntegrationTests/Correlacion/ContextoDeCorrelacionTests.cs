using MsProduccionAlimentos.Infrastructure.Correlacion;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Correlacion;

// H3: el contexto de correlación (AsyncLocal). Sin base: no usa la colección del contenedor.
public class ContextoDeCorrelacionTests
{
    [Fact]
    public void Establecer_AlLiberarse_RestauraElValorAnterior()
    {
        // Arrange
        using var externo = ContextoDeCorrelacion.Establecer("externo");

        // Act
        using (ContextoDeCorrelacion.Establecer("interno"))
            Assert.Equal("interno", ContextoDeCorrelacion.Actual);

        // Assert
        Assert.Equal("externo", ContextoDeCorrelacion.Actual);
    }

    [Theory]
    [InlineData("abc-123_X.y")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
    public void ValidoONuevo_ConValorValido_LoConserva(string valor)
    {
        // Act
        var id = ContextoDeCorrelacion.ValidoONuevo(valor);

        // Assert
        Assert.Equal(valor, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("con espacios")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
    public void ValidoONuevo_ConValorAusenteOInvalido_GeneraUnGuidSinGuiones(string? valor)
    {
        // Act
        var id = ContextoDeCorrelacion.ValidoONuevo(valor);

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", id);
    }
}
