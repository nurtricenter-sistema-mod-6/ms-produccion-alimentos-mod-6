using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Errores;

// S19 (REGLAS-MINIMAS D2): ninguna entrada realista del cliente produce un 500 y todo error
// responde { "codigo", "mensaje" }.
[Collection(ColeccionApi.Nombre)]
public class ErroresHttpIntegrationTests : IAsyncLifetime
{
    private static readonly DateOnly Fecha = new(2026, 11, 20);
    private readonly OrdenesApiFactory _factory;
    private readonly HttpClient _client;

    public ErroresHttpIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ObtenerOrden_Inexistente_Retorna400ConCodigo()
    {
        // Act
        var response = await _client.GetAsync($"/api/ordenes/{Guid.NewGuid()}");

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ORDEN_NO_ENCONTRADA");
    }

    [Fact]
    public async Task ObtenerPaquete_Inexistente_Retorna400ConCodigo()
    {
        // Act
        var response = await _client.GetAsync($"/api/paquetes/{Guid.NewGuid()}");

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "PAQUETE_NO_ENCONTRADO");
    }

    [Fact]
    public async Task CancelarOrden_Inexistente_Retorna400ConCodigo()
    {
        // Act
        var response = await _client.PostAsJsonAsync($"/api/ordenes/{Guid.NewGuid()}/cancelar", new { motivo = "sin insumos" });

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ORDEN_NO_ENCONTRADA");
    }

    // T30, S27 (D2.1): un id mal formado en la ruta es 400 ID_INVALIDO con el nombre del parámetro;
    // el 404 queda solo para un path que no existe.
    [Theory]
    [InlineData("GET", "/api/ordenes/no-es-un-guid", "id")]
    [InlineData("POST", "/api/ordenes/no-es-un-guid/cancelar", "id")]
    [InlineData("POST", "/api/ordenes/00000000-0000-0000-0000-000000000001/items/no-es-un-guid/preparar", "itemId")]
    [InlineData("GET", "/api/paquetes/no-es-un-guid", "id")]
    [InlineData("POST", "/api/paquetes/no-es-un-guid/entregar", "id")]
    [InlineData("POST", "/api/paquetes/00000000-0000-0000-0000-000000000001/porciones/no-es-un-guid/envasar", "porcionId")]
    public async Task Ruta_ConIdMalFormado_Retorna400IdInvalido(string metodo, string ruta, string campo)
    {
        // Arrange
        using var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
        if (metodo == "POST")
            request.Content = JsonContent.Create(new { motivo = "sin insumos", cantidad = 1 });

        // Act
        var response = await _client.SendAsync(request);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ID_INVALIDO");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains($"'{campo}'", json.RootElement.GetProperty("mensaje").GetString());
    }

    [Fact]
    public async Task PathInexistente_Retorna404RecursoNoEncontrado()
    {
        // Act
        var response = await _client.GetAsync("/api/ordenes/no-es-un-guid/no-existe");

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.NotFound, "RECURSO_NO_ENCONTRADO");
    }

    [Fact]
    public async Task GenerarOrden_JsonMalformado_Retorna400ConCodigo()
    {
        // Arrange
        var contenido = new StringContent("{ \"loteProduccion\": ", Encoding.UTF8, "application/json");

        // Act
        var response = await _client.PostAsync("/api/ordenes", contenido);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "SOLICITUD_INVALIDA");
    }

    [Fact]
    public async Task GenerarOrden_EncargadoVacio_Retorna400ConCodigo()
    {
        // Arrange
        var request = new { encargadoCocinaId = Guid.Empty, loteProduccion = "LOTE-1", fecha = "2026-11-20", items = Array.Empty<object>() };

        // Act
        var response = await _client.PostAsJsonAsync("/api/ordenes", request);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ID_INVALIDO");
    }

    [Fact]
    public async Task GenerarOrden_LoteDemasiadoLargo_Retorna400ConCodigo()
    {
        // Arrange
        var request = new { encargadoCocinaId = Guid.NewGuid(), loteProduccion = new string('L', 150), fecha = "2026-11-20", items = Array.Empty<object>() };

        // Act
        var response = await _client.PostAsJsonAsync("/api/ordenes", request);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "DATO_FUERA_DE_RANGO");
    }

    [Fact]
    public async Task AgregarPorcion_CantidadCero_Retorna400ConCodigo()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/paquetes/{paqueteId}/porciones", new { recetaId = Guid.NewGuid(), cantidad = 0 });

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "CANTIDAD_INVALIDA");
    }

    [Fact]
    public async Task AgregarPorcion_CantidadFueraDeRango_Retorna400ConCodigo()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();

        // Act
        var response = await _client.PostAsJsonAsync($"/api/paquetes/{paqueteId}/porciones", new { recetaId = Guid.NewGuid(), cantidad = 99999999999m });

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "DATO_FUERA_DE_RANGO");
    }

    [Fact]
    public async Task EntregarALogistica_ConPorcionesSinEnvasar_Retorna409ConCodigo()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();

        // Act
        var response = await _client.PostAsync($"/api/paquetes/{paqueteId}/entregar", null);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.Conflict, "PORCIONES_SIN_ENVASAR");
    }

    private async Task<Guid> CrearPaqueteAsync()
    {
        var request = new
        {
            encargadoCocinaId = Guid.NewGuid(),
            fecha = Fecha.ToString("yyyy-MM-dd"),
            pedidos = new[]
            {
                new
                {
                    pacienteId = Guid.NewGuid(),
                    nombrePaciente = "Carlos Pérez",
                    direccionEntrega = "Av. Principal 123",
                    numeroId = "12345678",
                    recetas = new[] { new { recetaId = Guid.NewGuid(), cantidad = 2 } },
                },
            },
        };
        var response = await _client.PostAsJsonAsync("/api/ordenes/desde-pedidos", request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("paquetes")[0].GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task GenerarOrden_ConTipoDeContenidoNoSoportado_Retorna415ConCodigo()
    {
        // Arrange
        var contenido = new StringContent("orden", Encoding.UTF8, "text/plain");

        // Act
        var response = await _client.PostAsync("/api/ordenes", contenido);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.UnsupportedMediaType, "TIPO_DE_CONTENIDO_NO_SOPORTADO");
    }

    [Fact]
    public async Task GenerarOrden_ConItemNulo_Retorna400()
    {
        // Arrange
        var contenido = new StringContent(
            "{\"encargadoCocinaId\":\"" + Guid.NewGuid() + "\",\"loteProduccion\":\"LOTE-1\",\"fecha\":\"2026-11-20\",\"items\":[null]}",
            Encoding.UTF8, "application/json");

        // Act
        var response = await _client.PostAsync("/api/ordenes", contenido);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ELEMENTO_REQUERIDO");
    }

    [Fact]
    public async Task GenerarOrdenDesdePedidos_ConPedidoNulo_Retorna400()
    {
        // Arrange
        var contenido = new StringContent(
            "{\"encargadoCocinaId\":\"" + Guid.NewGuid() + "\",\"fecha\":\"2026-11-20\",\"pedidos\":[null]}",
            Encoding.UTF8, "application/json");

        // Act
        var response = await _client.PostAsync("/api/ordenes/desde-pedidos", contenido);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ELEMENTO_REQUERIDO");
    }

    [Fact]
    public async Task GenerarOrdenDesdePedidos_ConRecetaNula_Retorna400()
    {
        // Arrange
        var contenido = new StringContent(
            "{\"encargadoCocinaId\":\"" + Guid.NewGuid() + "\",\"fecha\":\"2026-11-20\",\"pedidos\":[{\"pacienteId\":\"" + Guid.NewGuid()
            + "\",\"nombrePaciente\":\"Carlos Pérez\",\"direccionEntrega\":\"Av. Principal 123\",\"numeroId\":\"12345678\",\"recetas\":[null]}]}",
            Encoding.UTF8, "application/json");

        // Act
        var response = await _client.PostAsync("/api/ordenes/desde-pedidos", contenido);

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "ELEMENTO_REQUERIDO");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(201)]
    public async Task EventosRecibidos_ConCantidadFueraDeRango_Retorna400CantidadDeEventosInvalida(int cantidad)
    {
        // Arrange
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("admin"));

        // Act
        var response = await admin.GetAsync($"/api/integracion/eventos-recibidos?cantidad={cantidad}");

        // Assert
        await AfirmarErrorAsync(response, HttpStatusCode.BadRequest, "CANTIDAD_DE_EVENTOS_INVALIDA");
    }

    [Fact]
    public async Task EventosRecibidos_ConCantidadValida_Retorna200()
    {
        // Arrange
        using var admin = _factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("admin"));

        // Act
        var response = await admin.GetAsync("/api/integracion/eventos-recibidos?cantidad=5");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    internal static async Task AfirmarErrorAsync(HttpResponseMessage response, HttpStatusCode esperado, string codigo)
    {
        var cuerpo = await response.Content.ReadAsStringAsync();
        Assert.True(esperado == response.StatusCode, $"Se esperaba {(int)esperado} y llegó {(int)response.StatusCode}: {cuerpo}");
        using var json = JsonDocument.Parse(cuerpo);
        Assert.Equal(codigo, json.RootElement.GetProperty("codigo").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("mensaje").GetString()));
    }
}
