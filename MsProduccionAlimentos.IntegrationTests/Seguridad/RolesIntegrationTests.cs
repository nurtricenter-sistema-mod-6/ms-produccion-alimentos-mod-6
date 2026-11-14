using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MsProduccionAlimentos.IntegrationTests.Errores;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Seguridad;

// S7 (REGLAS-MINIMAS S3, D8 del plan P5): cada endpoint declara sus roles.
[Collection(ColeccionApi.Nombre)]
public class RolesIntegrationTests : IAsyncLifetime
{
    private readonly OrdenesApiFactory _factory;

    public RolesIntegrationTests(OrdenesApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync() => _factory.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient Cliente(string? rol)
    {
        var client = _factory.CreateClient();
        if (rol is not null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar(rol));
        return client;
    }

    [Fact]
    public async Task ListarOrdenes_SinToken_Retorna401ConCodigo()
    {
        // Act
        var response = await Cliente(null).GetAsync("/api/ordenes");

        // Assert
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Unauthorized, "NO_AUTENTICADO");
    }

    // S8 (REGLAS-MINIMAS, L50 #17): un token con más de un rol no tiene ninguno, aunque uno sea admin.
    [Fact]
    public async Task ListarOrdenes_TokenConVariosRoles_Retorna403()
    {
        // Arrange
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar(new[] { "paciente", "admin" }));

        // Act
        var response = await client.GetAsync("/api/ordenes");

        // Assert
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Forbidden, "ACCESO_DENEGADO");
    }

    [Fact]
    public async Task ListarOrdenes_RolPaciente_Retorna403ConCodigo()
    {
        // Act
        var response = await Cliente("paciente").GetAsync("/api/ordenes");

        // Assert: código y mensaje del catálogo común (S27, D2.1).
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Forbidden, "ACCESO_DENEGADO");
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("No tiene permiso para realizar esta operación.", json.RootElement.GetProperty("mensaje").GetString());
    }

    [Fact]
    public async Task ListarOrdenes_RolCocina_Retorna200()
    {
        // Act
        var response = await Cliente("cocina").GetAsync("/api/ordenes");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task GenerarOrden_RolRepartidor_Retorna403()
    {
        // Arrange
        var request = new { encargadoCocinaId = Guid.NewGuid(), loteProduccion = "LOTE-1", fecha = "2026-11-20", items = Array.Empty<object>() };

        // Act
        var response = await Cliente("repartidor").PostAsJsonAsync("/api/ordenes", request);

        // Assert
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Forbidden, "ACCESO_DENEGADO");
    }

    [Fact]
    public async Task ObtenerPaquete_RolRepartidor_Retorna200()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();

        // Act
        var response = await Cliente("repartidor").GetAsync($"/api/paquetes/{paqueteId}");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task EntregarPaquete_RolRepartidor_Retorna403()
    {
        // Arrange
        var paqueteId = await CrearPaqueteAsync();

        // Act
        var response = await Cliente("repartidor").PostAsync($"/api/paquetes/{paqueteId}/entregar", null);

        // Assert
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Forbidden, "ACCESO_DENEGADO");
    }

    [Fact]
    public async Task EventosRecibidos_RolCocina_Retorna403()
    {
        // Act
        var response = await Cliente("cocina").GetAsync("/api/integracion/eventos-recibidos");

        // Assert
        await ErroresHttpIntegrationTests.AfirmarErrorAsync(response, HttpStatusCode.Forbidden, "ACCESO_DENEGADO");
    }

    [Fact]
    public async Task EventosRecibidos_RolAdmin_Retorna200()
    {
        // Act
        var response = await Cliente("admin").GetAsync("/api/integracion/eventos-recibidos");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<Guid> CrearPaqueteAsync()
    {
        var request = new
        {
            encargadoCocinaId = Guid.NewGuid(),
            fecha = "2026-11-20",
            pedidos = new[]
            {
                new
                {
                    pacienteId = Guid.NewGuid(),
                    nombrePaciente = "Ana García",
                    direccionEntrega = "Calle Secundaria 456",
                    numeroId = "87654321",
                    recetas = new[] { new { recetaId = Guid.NewGuid(), cantidad = 1 } },
                },
            },
        };
        var response = await Cliente("cocina").PostAsJsonAsync("/api/ordenes/desde-pedidos", request);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("paquetes")[0].GetProperty("id").GetGuid();
    }
}
