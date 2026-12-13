namespace MsProduccionAlimentos.Infrastructure.Messaging;

/// <summary>
/// Lo que el relay del outbox necesita del broker. AsegurarConexion separa "el broker no está"
/// (no consume intentos de ninguna fila) de "este mensaje no se pudo publicar" (sí los consume).
/// </summary>
public interface IPublicadorOutbox
{
    void AsegurarConexion();

    /// <summary>Publica con message_id y correlation_id como propiedades AMQP (M4, H3).</summary>
    Task PublishRawAsync(string routingKey, string jsonPayload, string messageId, string correlationId, CancellationToken cancellationToken = default);
}
