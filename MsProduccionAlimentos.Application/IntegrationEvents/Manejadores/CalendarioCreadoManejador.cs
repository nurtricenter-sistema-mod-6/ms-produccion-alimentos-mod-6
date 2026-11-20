using Microsoft.Extensions.Logging;
using MsProduccionAlimentos.Application.Interfaces;
using MsProduccionAlimentos.Application.ReadModels;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// calendario.creado (ms-catering): guarda la dirección de entrega por defecto del paciente.
/// </summary>
public sealed class CalendarioCreadoManejador : IManejadorEventoIntegracion
{
    private readonly IReplicaCateringStore _replica;
    private readonly ILogger<CalendarioCreadoManejador> _logger;

    public CalendarioCreadoManejador(IReplicaCateringStore replica, ILogger<CalendarioCreadoManejador> logger)
    {
        _replica = replica;
        _logger = logger;
    }

    public string RoutingKey => "calendario.creado";

    public async Task ManejarAsync(string payloadJson, CancellationToken cancellationToken)
    {
        var evento = PayloadJson.Leer(payloadJson);
        var pacienteId = PayloadJson.Guid(evento, "paciente_id", "pacienteId");
        var direccion = PayloadJson.Requerido(evento, "direccion_entrega", "direccionEntrega");

        var paciente = await _replica.ObtenerPacienteAsync(pacienteId, cancellationToken);
        if (paciente is null)
        {
            paciente = new PacienteCatering { PacienteId = pacienteId };
            _replica.AgregarPaciente(paciente);
        }

        // contrato_id llega en los calendarios de la saga de contratación; un calendario creado por REST
        // lo trae en null y no borra el contrato que ya dejó servicio.contratado.
        if (PayloadJson.GuidOpcional(evento, "contrato_id", "contratoId") is { } contratoId)
            paciente.ContratoCateringId = contratoId;

        // Con direccion_pendiente el texto ("Por definir") no es una dirección real, así que
        // la réplica queda sin dirección (D6). Si el campo no viene, la dirección es la publicada.
        if (PayloadJson.Booleano(evento, false, "direccion_pendiente", "direccionPendiente"))
        {
            paciente.Direccion = null;
            paciente.Referencia = null;
            paciente.Zona = null;
            paciente.Latitud = null;
            paciente.Longitud = null;
        }
        else
        {
            paciente.Direccion = PayloadJson.Texto(direccion, "direccion");
            paciente.Referencia = PayloadJson.TextoOpcional(direccion, "referencia");
            paciente.Zona = PayloadJson.TextoOpcional(direccion, "zona");
            paciente.Latitud = PayloadJson.Decimal(direccion, "latitud");
            paciente.Longitud = PayloadJson.Decimal(direccion, "longitud");
        }

        _logger.LogInformation("[Integración RabbitMQ] Calendario de entregas creado para el paciente {PacienteId} ({Direccion}).",
            pacienteId, paciente.Direccion);
    }
}
