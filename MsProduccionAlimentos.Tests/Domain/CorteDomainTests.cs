using MsProduccionAlimentos.Domain.Aggregates;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Tests.Domain;

// S11: orden y paquetes generados por el corte D-1 (decisiones D2, D3 y D5 del plan P5).
public class CorteDomainTests
{
    private static readonly DateOnly Fecha = new(2026, 11, 14);

    [Fact]
    public void CrearDesdeCorte_CreaOrdenPendienteConOrigenCorteYSinEncargado()
    {
        // Act
        var orden = OrdenProduccion.CrearDesdeCorte(Fecha);

        // Assert
        Assert.Equal(OrigenOrden.Corte, orden.Origen);
        Assert.Equal(EstadoOrden.Pendiente, orden.Estado);
        Assert.Equal(Fecha, orden.Fecha);
        Assert.Null(orden.EncargadoCocinaId);
        Assert.Equal("CORTE-20261114", orden.LoteProduccion);
    }

    [Fact]
    public void Generar_CreaOrdenConOrigenManual()
    {
        // Act
        var orden = OrdenProduccion.Generar(Guid.NewGuid(), "LOTE-1", Fecha);

        // Assert
        Assert.Equal(OrigenOrden.Manual, orden.Origen);
    }

    [Fact]
    public void ArmarPendienteRecetas_CreaPaqueteSinPorcionesEnEstadoPendienteRecetas()
    {
        // Act
        var paquete = Paquete.ArmarPendienteRecetas(Guid.NewGuid(), OrdenId.Crear(), EtiquetaCompleta(), Fecha);

        // Assert
        Assert.Equal(EstadoPaquete.PendienteRecetas, paquete.Estado);
        Assert.Empty(paquete.Porciones);
    }

    [Fact]
    public void MarcarListo_PaquetePendienteRecetas_LanzaRecetasPendientes()
    {
        // Arrange
        var paquete = Paquete.ArmarPendienteRecetas(Guid.NewGuid(), OrdenId.Crear(), EtiquetaCompleta(), Fecha);

        // Act
        var ex = Assert.Throws<DomainException>(() => paquete.MarcarListo());

        // Assert
        Assert.Equal("RECETAS_PENDIENTES", ex.Codigo);
        Assert.Equal(TipoError.Conflicto, ex.Tipo);
    }

    [Fact]
    public void AgregarPorcion_PaquetePendienteRecetas_AgregaLaPorcionYPasaAEnPreparacion()
    {
        // Arrange
        var paquete = Paquete.ArmarPendienteRecetas(Guid.NewGuid(), OrdenId.Crear(), EtiquetaCompleta(), Fecha);

        // Act
        paquete.AgregarPorcion(Guid.NewGuid(), 1.5m);

        // Assert
        Assert.Equal(EstadoPaquete.EnPreparacion, paquete.Estado);
        Assert.Single(paquete.Porciones);
    }

    [Fact]
    public void CrearConPendientes_SinDireccion_MarcaDireccionPendienteSinInventarla()
    {
        // Act
        var etiqueta = Etiqueta.CrearConPendientes("Ana García", null, "87654321");

        // Assert
        Assert.True(etiqueta.DireccionPendiente);
        Assert.Null(etiqueta.DireccionEntrega);
        Assert.False(etiqueta.DatosPacientePendientes);
    }

    [Fact]
    public void CrearConPendientes_SinNombreNiNumeroId_MarcaDatosPacientePendientes()
    {
        // Act
        var etiqueta = Etiqueta.CrearConPendientes("  ", "Av. Busch 100", null);

        // Assert
        Assert.True(etiqueta.DatosPacientePendientes);
        Assert.Null(etiqueta.NombrePaciente);
        Assert.Null(etiqueta.NumeroId);
        Assert.False(etiqueta.DireccionPendiente);
    }

    [Fact]
    public void EntregarALogistica_ConDireccionPendiente_LanzaDireccionPendiente()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes("Ana García", null, "87654321"));

        // Act
        var ex = Assert.Throws<DomainException>(() => paquete.EntregarALogistica());

        // Assert
        Assert.Equal("DIRECCION_PENDIENTE", ex.Codigo);
        Assert.Equal(EstadoPaquete.Listo, paquete.Estado);
    }

    [Fact]
    public void EntregarALogistica_ConDatosPacientePendientes_LanzaDatosPacientePendientes()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes(null, "Av. Busch 100", null));

        // Act
        var ex = Assert.Throws<DomainException>(() => paquete.EntregarALogistica());

        // Assert
        Assert.Equal("DATOS_PACIENTE_PENDIENTES", ex.Codigo);
    }

    [Fact]
    public void ResolverDireccion_ConDireccionPendiente_PermiteEntregarALogistica()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes("Ana García", null, "87654321"));

        // Act
        paquete.ResolverDireccion("Calle Sucre 45");
        paquete.EntregarALogistica();

        // Assert
        Assert.Equal("Calle Sucre 45", paquete.Etiqueta.DireccionEntrega);
        Assert.Equal(EstadoPaquete.EntregadoLogistica, paquete.Estado);
    }

    [Fact]
    public void CompletarDatosPaciente_ConDatosPendientes_LosCompletaEnLaEtiqueta()
    {
        // Arrange
        var paquete = PaqueteListo(Etiqueta.CrearConPendientes(null, "Av. Busch 100", null));

        // Act
        paquete.CompletarDatosPaciente("Ana García", "87654321");

        // Assert
        Assert.False(paquete.Etiqueta.DatosPacientePendientes);
        Assert.Equal("Ana García", paquete.Etiqueta.NombrePaciente);
    }

    private static Etiqueta EtiquetaCompleta() => Etiqueta.Crear("Ana García", "Av. Busch 100", "87654321");

    private static Paquete PaqueteListo(Etiqueta etiqueta)
    {
        var paquete = Paquete.Armar(Guid.NewGuid(), OrdenId.Crear(), etiqueta, Fecha);
        paquete.AgregarPorcion(Guid.NewGuid(), 1.5m).Envasar();
        paquete.MarcarListo();
        return paquete;
    }
}
