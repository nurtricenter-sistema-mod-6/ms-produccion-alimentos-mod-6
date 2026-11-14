using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MsProduccionAlimentos.Infrastructure.Messaging;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Ordenes;

// A5 (REGLAS-MINIMAS, S27): toda escritura responde 200 con el recurso tal como lo devuelve su GET.
// OrdenDto expone sus ítems y PaqueteDto sus porciones, para que el cliente obtenga itemId y porcionId.
[Collection(ColeccionApi.Nombre)]
public class RespuestasIntegrationTests : IAsyncLifetime
{
    private static readonly DateOnly Fecha = new(2026, 11, 20);
    private static readonly Guid PacienteId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private readonly OrdenesApiFactory _factory;
    private readonly HttpClient _client;

    public RespuestasIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task GenerarOrden_Retorna200ConLaOrdenComoSuGet()
    {
        // Arrange
        var recetaId = Guid.NewGuid();
        var request = new { encargadoCocinaId = Guid.NewGuid(), loteProduccion = "LOTE-1", fecha = "2026-11-20", items = new[] { new { recetaId, cantidadRequerida = 3 } } };

        // Act
        var response = await _client.PostAsJsonAsync("/api/ordenes", request);

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/ordenes/{cuerpo.GetProperty("id").GetGuid()}");
        var item = Assert.Single(cuerpo.GetProperty("items").EnumerateArray());
        Assert.NotEqual(Guid.Empty, item.GetProperty("id").GetGuid());
        Assert.Equal(recetaId, item.GetProperty("recetaId").GetGuid());
        Assert.Equal(3, item.GetProperty("cantidadRequerida").GetInt32());
        Assert.Equal(0, item.GetProperty("cantidadPreparada").GetInt32());
    }

    [Fact]
    public async Task GenerarOrdenDesdePedidos_Retorna200ConLaOrdenYSusPaquetesComoSusGet()
    {
        // Act
        var response = await _client.PostAsJsonAsync("/api/ordenes/desde-pedidos", DesdePedidos());

        // Assert
        var cuerpo = await LeerOkAsync(response);
        var orden = cuerpo.GetProperty("orden");
        await AfirmarIgualAlGetAsync(orden, $"/api/ordenes/{orden.GetProperty("id").GetGuid()}");
        var paquete = Assert.Single(cuerpo.GetProperty("paquetes").EnumerateArray());
        await AfirmarIgualAlGetAsync(paquete, $"/api/paquetes/{paquete.GetProperty("id").GetGuid()}");
        var porcion = Assert.Single(paquete.GetProperty("porciones").EnumerateArray());
        Assert.Equal(2m, porcion.GetProperty("cantidad").GetDecimal());
        Assert.False(porcion.GetProperty("estaEnvasada").GetBoolean());
    }

    [Fact]
    public async Task MarcarItemPreparado_Retorna200ConLaOrdenActualizada()
    {
        // Arrange
        var orden = await CrearDesdePedidosAsync();
        var ordenId = orden.GetProperty("orden").GetProperty("id").GetGuid();
        var itemId = orden.GetProperty("orden").GetProperty("items")[0].GetProperty("id").GetGuid();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/items/{itemId}/preparar", new { cantidad = 1 });

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/ordenes/{ordenId}");
        Assert.Equal(1, cuerpo.GetProperty("items")[0].GetProperty("cantidadPreparada").GetInt32());
    }

    [Fact]
    public async Task CancelarOrden_Retorna200ConLaOrdenCancelada()
    {
        // Arrange
        var ordenId = (await CrearDesdePedidosAsync()).GetProperty("orden").GetProperty("id").GetGuid();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/ordenes/{ordenId}/cancelar", new { motivo = "Sin insumos" });

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/ordenes/{ordenId}");
        Assert.Equal("Cancelada", cuerpo.GetProperty("estado").GetString());
    }

    [Fact]
    public async Task ArmarPaquete_Retorna200ConElPaqueteComoSuGet()
    {
        // Arrange
        var ordenId = (await CrearDesdePedidosAsync()).GetProperty("orden").GetProperty("id").GetGuid();
        var request = new { pacienteId = Guid.NewGuid(), ordenId, fecha = "2026-11-20", nombrePaciente = "Luis Torres", direccionEntrega = "Ruta 8 km 5", numeroId = "11111111" };

        // Act
        var response = await _client.PostAsJsonAsync("/api/paquetes", request);

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/paquetes/{cuerpo.GetProperty("id").GetGuid()}");
        Assert.Empty(cuerpo.GetProperty("porciones").EnumerateArray());
    }

    [Fact]
    public async Task AgregarPorcion_Retorna200ConElPaqueteYLaPorcionNueva()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();
        var recetaId = Guid.NewGuid();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/paquetes/{paqueteId}/porciones", new { recetaId, cantidad = 1.5m });

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/paquetes/{paqueteId}");
        Assert.Contains(cuerpo.GetProperty("porciones").EnumerateArray(),
            p => p.GetProperty("recetaId").GetGuid() == recetaId && p.GetProperty("cantidad").GetDecimal() == 1.5m);
    }

    [Fact]
    public async Task EnvasarPorcion_Retorna200ConElPaqueteActualizado()
    {
        // Arrange
        var paquete = await ObtenerAsync($"/api/paquetes/{await CrearPaqueteAsync()}");
        var paqueteId = paquete.GetProperty("id").GetGuid();
        var porcionId = paquete.GetProperty("porciones")[0].GetProperty("id").GetGuid();

        // Act
        var response = await _client.PostAsync($"/api/paquetes/{paqueteId}/porciones/{porcionId}/envasar", null);

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/paquetes/{paqueteId}");
        Assert.True(cuerpo.GetProperty("porciones")[0].GetProperty("estaEnvasada").GetBoolean());
    }

    [Fact]
    public async Task EntregarALogistica_Retorna200ConElPaqueteEntregado()
    {
        // Arrange: réplica con contrato (servicio.contratado) y todas las porciones envasadas.
        await _factory.Services.GetRequiredService<ProcesadorEventosIntegracion>().ProcesarAsync("servicio.contratado",
            $$"""{ "contratoId": "{{Guid.NewGuid()}}", "pacienteId": "{{PacienteId}}", "tipoServicio": "CATERING", "pacienteNombre": "Carlos Pérez", "nroIdentificacion": "12345678" }""",
            "contratado-respuestas", false, CancellationToken.None);
        var paqueteId = await CrearPaqueteAsync();
        var porcionId = (await ObtenerAsync($"/api/paquetes/{paqueteId}")).GetProperty("porciones")[0].GetProperty("id").GetGuid();
        (await _client.PostAsync($"/api/paquetes/{paqueteId}/porciones/{porcionId}/envasar", null)).EnsureSuccessStatusCode();

        // Act
        var response = await _client.PostAsync($"/api/paquetes/{paqueteId}/entregar", null);

        // Assert
        var cuerpo = await LeerOkAsync(response);
        await AfirmarIgualAlGetAsync(cuerpo, $"/api/paquetes/{paqueteId}");
        Assert.Equal("EntregadoLogistica", cuerpo.GetProperty("estado").GetString());
    }

    private static object DesdePedidos() => new
    {
        encargadoCocinaId = Guid.NewGuid(),
        fecha = Fecha.ToString("yyyy-MM-dd"),
        pedidos = new[]
        {
            new
            {
                pacienteId = PacienteId,
                nombrePaciente = "Carlos Pérez",
                direccionEntrega = "Av. Principal 123",
                numeroId = "12345678",
                recetas = new[] { new { recetaId = Guid.NewGuid(), cantidad = 2 } },
            },
        },
    };

    private async Task<JsonElement> CrearDesdePedidosAsync() =>
        await LeerOkAsync(await _client.PostAsJsonAsync("/api/ordenes/desde-pedidos", DesdePedidos()));

    private async Task<Guid> CrearPaqueteAsync() =>
        (await CrearDesdePedidosAsync()).GetProperty("paquetes")[0].GetProperty("id").GetGuid();

    private async Task<JsonElement> ObtenerAsync(string ruta) => await LeerOkAsync(await _client.GetAsync(ruta));

    private async Task AfirmarIgualAlGetAsync(JsonElement cuerpo, string rutaGet) =>
        Assert.Equal((await ObtenerAsync(rutaGet)).GetRawText(), cuerpo.GetRawText());

    private static async Task<JsonElement> LeerOkAsync(HttpResponseMessage response)
    {
        var texto = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Se esperaba 200 y llegó {(int)response.StatusCode}: {texto}");
        Assert.False(string.IsNullOrWhiteSpace(texto), "La respuesta no tiene cuerpo JSON.");
        return JsonDocument.Parse(texto).RootElement.Clone();
    }
}
