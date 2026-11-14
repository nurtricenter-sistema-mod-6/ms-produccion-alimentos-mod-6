using MsProduccionAlimentos.Domain.Entities;
using MsProduccionAlimentos.Domain.Errores;
using MsProduccionAlimentos.Domain.Enums;
using MsProduccionAlimentos.Domain.ValueObjects;

namespace MsProduccionAlimentos.Domain.Aggregates;

public class Paquete
{
    private readonly List<Porcion> _porciones = new();

    public PaqueteId Id { get; }
    public Guid PacienteId { get; }
    public OrdenId OrdenId { get; }
    public DateOnly Fecha { get; }
    public Etiqueta Etiqueta { get; private set; }
    public EstadoPaquete Estado { get; private set; }
    public IReadOnlyList<Porcion> Porciones => _porciones.AsReadOnly();

    private Paquete() { Etiqueta = null!; }  // EF Core

    private Paquete(PaqueteId id, Guid pacienteId, OrdenId ordenId, Etiqueta etiqueta, DateOnly fecha, EstadoPaquete estado)
    {
        Id = id;
        PacienteId = pacienteId;
        OrdenId = ordenId;
        Fecha = fecha;
        Etiqueta = etiqueta;
        Estado = estado;
    }

    public static Paquete Armar(Guid pacienteId, OrdenId ordenId, Etiqueta etiqueta, DateOnly fecha)
    {
        if (pacienteId == Guid.Empty)
            throw ErroresProduccion.IdInvalido("pacienteId");

        return new(PaqueteId.Crear(), pacienteId, ordenId, etiqueta, fecha, EstadoPaquete.EnPreparacion);
    }

    /// <summary>
    /// D2 (S11): paquete del corte D-1 sin recetas resueltas (sin plan o sin réplica del día).
    /// Se produce sin porciones; no puede marcarse listo mientras siga pendiente.
    /// </summary>
    public static Paquete ArmarPendienteRecetas(Guid pacienteId, OrdenId ordenId, Etiqueta etiqueta, DateOnly fecha)
    {
        if (pacienteId == Guid.Empty)
            throw ErroresProduccion.IdInvalido("pacienteId");

        return new(PaqueteId.Crear(), pacienteId, ordenId, etiqueta, fecha, EstadoPaquete.PendienteRecetas);
    }

    /// <summary>
    /// Cocina agrega una porción. En un paquete PendienteRecetas (D2) es la forma de cargar a mano
    /// las recetas que el corte no pudo resolver: la primera porción lo pasa a EnPreparacion.
    /// </summary>
    public Porcion AgregarPorcion(Guid recetaId, decimal cantidad)
    {
        if (Estado != EstadoPaquete.EnPreparacion && Estado != EstadoPaquete.PendienteRecetas)
            throw ErroresProduccion.PaqueteNoEnPreparacion(Estado.ToString());
        var porcion = Porcion.Crear(recetaId, cantidad);
        _porciones.Add(porcion);
        Estado = EstadoPaquete.EnPreparacion;
        return porcion;
    }

    public void MarcarListo()
    {
        if (Estado == EstadoPaquete.PendienteRecetas)
            throw ErroresProduccion.RecetasPendientes();
        if (_porciones.Any(p => !p.EstaEnvasada))
            throw ErroresProduccion.PorcionesSinEnvasar();

        Estado = EstadoPaquete.Listo;
    }

    public void EntregarALogistica()
    {
        // D3 (S11): la comida se produce, pero logística no recibe un paquete sin dirección ni
        // un paquete sin nombre o CI en la etiqueta.
        if (Etiqueta.DireccionPendiente)
            throw ErroresProduccion.DireccionPendiente();
        if (Etiqueta.DatosPacientePendientes)
            throw ErroresProduccion.DatosPacientePendientes();
        if (Estado != EstadoPaquete.Listo)
            throw ErroresProduccion.PaqueteNoListo(Estado.ToString());

        Estado = EstadoPaquete.EntregadoLogistica;
    }

    /// <summary>D3: direccion_entrega.cambiada resuelve la dirección pendiente del día.</summary>
    public void ResolverDireccion(string direccionEntrega) => Etiqueta = Etiqueta.ConDireccion(direccionEntrega);

    /// <summary>D3: completa el nombre y el CI cuando la réplica de servicio.contratado los trae.</summary>
    public void CompletarDatosPaciente(string nombrePaciente, string numeroId) =>
        Etiqueta = Etiqueta.ConDatosPaciente(nombrePaciente, numeroId);
}
