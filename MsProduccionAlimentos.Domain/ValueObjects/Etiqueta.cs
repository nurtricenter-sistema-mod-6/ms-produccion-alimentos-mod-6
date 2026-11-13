using MsProduccionAlimentos.Domain.Errores;

namespace MsProduccionAlimentos.Domain.ValueObjects;

/// <summary>
/// Etiqueta del paquete. Por HTTP se crea completa (Crear). En el corte D-1 (S11, D3) un dato
/// que todavía no llegó (dirección pendiente, o nombre/CI sin servicio.contratado) queda en null y
/// la etiqueta lo marca como pendiente: nunca se inventa un texto que parezca un dato real (D6).
/// </summary>
public sealed record Etiqueta
{
    public string? NombrePaciente { get; }
    public string? DireccionEntrega { get; }
    public string? NumeroId { get; }

    public bool DireccionPendiente => DireccionEntrega is null;

    public bool DatosPacientePendientes => NombrePaciente is null || NumeroId is null;

    private Etiqueta() { }  // EF Core

    private Etiqueta(string? nombrePaciente, string? direccionEntrega, string? numeroId)
    {
        NombrePaciente = nombrePaciente;
        DireccionEntrega = direccionEntrega;
        NumeroId = numeroId;
    }

    public static Etiqueta Crear(string nombrePaciente, string direccionEntrega, string numeroId)
    {
        if (string.IsNullOrWhiteSpace(nombrePaciente))
            throw ErroresProduccion.NombrePacienteRequerido();
        if (string.IsNullOrWhiteSpace(direccionEntrega))
            throw ErroresProduccion.DireccionEntregaRequerida();
        if (string.IsNullOrWhiteSpace(numeroId))
            throw ErroresProduccion.NumeroIdRequerido();

        return new(nombrePaciente, direccionEntrega, numeroId);
    }

    public static Etiqueta CrearConPendientes(string? nombrePaciente, string? direccionEntrega, string? numeroId) =>
        new(Normalizar(nombrePaciente), Normalizar(direccionEntrega), Normalizar(numeroId));

    public Etiqueta ConDireccion(string direccionEntrega)
    {
        if (string.IsNullOrWhiteSpace(direccionEntrega))
            throw ErroresProduccion.DireccionEntregaRequerida();

        return new(NombrePaciente, direccionEntrega, NumeroId);
    }

    public Etiqueta ConDatosPaciente(string nombrePaciente, string numeroId)
    {
        if (string.IsNullOrWhiteSpace(nombrePaciente))
            throw ErroresProduccion.NombrePacienteRequerido();
        if (string.IsNullOrWhiteSpace(numeroId))
            throw ErroresProduccion.NumeroIdRequerido();

        return new(nombrePaciente, DireccionEntrega, numeroId);
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
