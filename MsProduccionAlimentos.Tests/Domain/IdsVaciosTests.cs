using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Entities;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Tests.Domain;

// S27 (REGLAS-MINIMAS D2.1): un id vacío es 400 ID_INVALIDO con el nombre del campo en camelCase,
// el mismo código y el mismo mensaje que en los demás servicios.
public class IdsVaciosTests
{
    private static readonly DateOnly Fecha = new(2026, 11, 20);

    public static TheoryData<string, Action> Casos => new()
    {
        { "ordenId", () => OrdenId.De(Guid.Empty) },
        { "itemId", () => ItemOrdenId.De(Guid.Empty) },
        { "paqueteId", () => PaqueteId.De(Guid.Empty) },
        { "porcionId", () => PorcionId.De(Guid.Empty) },
        { "encargadoCocinaId", () => OrdenProduccion.Generar(Guid.Empty, "LOTE-1", Fecha) },
        { "recetaId", () => ItemOrden.Crear(Guid.Empty, 2) },
        { "recetaId", () => Porcion.Crear(Guid.Empty, 1.5m) },
        { "pacienteId", () => Paquete.Armar(Guid.Empty, OrdenId.Crear(), Etiqueta.Crear("Carlos Pérez", "Av. Principal 123", "12345678"), Fecha) },
        { "pacienteId", () => Paquete.ArmarPendienteRecetas(Guid.Empty, OrdenId.Crear(), Etiqueta.Crear("Carlos Pérez", "Av. Principal 123", "12345678"), Fecha) },
    };

    [Theory]
    [MemberData(nameof(Casos))]
    public void IdVacio_LanzaIdInvalidoConElCampo(string campo, Action accion)
    {
        // Act
        var ex = Assert.Throws<DomainException>(accion);

        // Assert
        Assert.Equal("ID_INVALIDO", ex.Codigo);
        Assert.Equal(TipoError.Validacion, ex.Tipo);
        Assert.Equal($"El identificador '{campo}' no tiene un formato válido.", ex.Message);
    }
}
