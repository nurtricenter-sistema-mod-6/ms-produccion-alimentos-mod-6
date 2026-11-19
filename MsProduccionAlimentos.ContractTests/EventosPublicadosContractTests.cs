using System.Text.Json;
using MsProduccionAlimentos.Application.IntegrationEvents;
using MsProduccionAlimentos.Infrastructure.Messaging;
using Xunit;

namespace MsProduccionAlimentos.ContractTests;

// REGLAS-MINIMAS K4 (INC-26): un test de contrato por evento publicado. Cada evento se serializa
// como lo hace el outbox (JsonEventos) y se compara con el catálogo (ESTADO-IMPLEMENTACION §5) y
// con el payload que documenta el consumidor (ms-logistica docs/DESIGN.md §9.2.1), en camelCase (M7).
public class EventosPublicadosContractTests
{
    private static readonly Guid PaqueteId = Guid.Parse("53d3bd47-82ca-4fe3-b4ff-ee8f0a528e48");
    private static readonly Guid PacienteId = Guid.Parse("55f79517-b62a-4255-ad31-a5493104b1ed");
    private static readonly Guid ContratoId = Guid.Parse("2166c3eb-f819-47c9-81db-d25fc9ff03e6");

    private static JsonElement Serializar(object evento) =>
        JsonDocument.Parse(JsonSerializer.Serialize(evento, evento.GetType(), JsonEventos.Opciones)).RootElement;

    private static string[] Campos(JsonElement objeto) =>
        objeto.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static readonly string[] CamposDireccion = ["calle", "ciudad", "coordenadas", "referencia", "zona"];

    [Fact]
    public void PaquetesListos_SeSerializaConLosCamposQueEsperaLogistica()
    {
        // Arrange
        var direccion = new DireccionGeo("Av. Banzer #345", "Equipetrol", "Santa Cruz de la Sierra",
            "Edificio Torre Sur, piso 4", new Coordenadas(-17.7654m, -63.1821m));
        var fecha = new DateOnly(2026, 8, 25);
        var evento = new PaquetesListosParaEntregaIntegrationEvent(fecha,
        [
            new PaqueteListo(PaqueteId, PacienteId, "Ana Rojas", direccion, ContratoId,
                new EtiquetaPaquete(PaqueteId, "Ana Rojas", "8912345", direccion, fecha, null)),
        ]);

        // Act
        var json = Serializar(evento);

        // Assert
        Assert.Equal(new[] { "fecha", "paquetes" }, Campos(json));
        Assert.Equal("2026-08-25", json.GetProperty("fecha").GetString());

        var paquete = Assert.Single(json.GetProperty("paquetes").EnumerateArray().ToArray());
        Assert.Equal(
            new[] { "contratoCateringId", "direccionEntrega", "etiqueta", "pacienteId", "pacienteNombre", "paqueteId" },
            Campos(paquete));
        Assert.Equal(PaqueteId.ToString(), paquete.GetProperty("paqueteId").GetString());
        Assert.Equal(PacienteId.ToString(), paquete.GetProperty("pacienteId").GetString());
        Assert.Equal("Ana Rojas", paquete.GetProperty("pacienteNombre").GetString());
        Assert.Equal(ContratoId.ToString(), paquete.GetProperty("contratoCateringId").GetString());

        var direccionJson = paquete.GetProperty("direccionEntrega");
        Assert.Equal(CamposDireccion, Campos(direccionJson));
        // M7: las coordenadas viajan como número JSON (excepción documentada).
        var coordenadas = direccionJson.GetProperty("coordenadas");
        Assert.Equal(new[] { "latitud", "longitud" }, Campos(coordenadas));
        Assert.Equal(-17.7654m, coordenadas.GetProperty("latitud").GetDecimal());
        Assert.Equal(-63.1821m, coordenadas.GetProperty("longitud").GetDecimal());

        var etiqueta = paquete.GetProperty("etiqueta");
        Assert.Equal(
            new[] { "codigoQR", "direccionEntrega", "fecha", "nombrePaciente", "nroIdentificacion", "paqueteId" },
            Campos(etiqueta));
        Assert.Equal(CamposDireccion, Campos(etiqueta.GetProperty("direccionEntrega")));
        Assert.Equal("8912345", etiqueta.GetProperty("nroIdentificacion").GetString());
        Assert.Equal(JsonValueKind.Null, etiqueta.GetProperty("codigoQR").ValueKind);
    }

    [Fact]
    public void OrdenCancelada_SeSerializaConLosCamposDelCatalogo()
    {
        // Arrange
        var ordenId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        var evento = new OrdenCanceladaIntegrationEvent(ordenId, "Sin insumos",
            new DateTime(2026, 3, 12, 18, 30, 0, DateTimeKind.Utc));

        // Act
        var json = Serializar(evento);

        // Assert
        Assert.Equal(new[] { "fechaCancelacion", "motivo", "ordenId" }, Campos(json));
        Assert.Equal(ordenId.ToString(), json.GetProperty("ordenId").GetString());
        Assert.Equal("Sin insumos", json.GetProperty("motivo").GetString());
        Assert.Equal("2026-03-12T18:30:00Z", json.GetProperty("fechaCancelacion").GetString());
    }
}
