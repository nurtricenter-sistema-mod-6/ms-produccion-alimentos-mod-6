using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.Entities;

namespace MsProduccionAlimentos.Tests.Domain;

public class ItemOrdenTests
{
    // --- MarcarPreparado ---

    [Fact]
    public void MarcarPreparado_CantidadValida_SumaCantidadPreparada()
    {
        // Arrange
        var item = ItemOrden.Crear(Guid.NewGuid(), 5);

        // Act
        item.MarcarPreparado(3);

        // Assert
        Assert.Equal(3, item.CantidadPreparada);
    }

    [Fact]
    public void MarcarPreparado_ExcedeCantidadRequerida_LanzaDomainException()
    {
        // Arrange
        var item = ItemOrden.Crear(Guid.NewGuid(), 2);

        // Act & Assert
        var ex = Assert.Throws<DomainException>(() => item.MarcarPreparado(3));
        Assert.Equal("CANTIDAD_EXCEDE_REQUERIDA", ex.Codigo);
    }

    // --- EstaCompleto ---

    [Fact]
    public void EstaCompleto_CuandoCantidadPreparadaIgualARequerida_RetornaTrue()
    {
        // Arrange
        var item = ItemOrden.Crear(Guid.NewGuid(), 4);
        item.MarcarPreparado(4);

        // Act
        var resultado = item.EstaCompleto();

        // Assert
        Assert.True(resultado);
    }

    [Fact]
    public void EstaCompleto_CuandoCantidadPreparadaMenorARequerida_RetornaFalse()
    {
        // Arrange
        var item = ItemOrden.Crear(Guid.NewGuid(), 4);
        item.MarcarPreparado(2);

        // Act
        var resultado = item.EstaCompleto();

        // Assert
        Assert.False(resultado);
    }
}
