using System.Net;
using System.Text.Json;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Salud;

// S8 (REGLAS-MINIMAS H2): /health comprueba la base y el broker; un /health estático engaña a Consul.
// Cada test usa su propia fábrica (y su propio contenedor) porque uno de ellos detiene la base.
public class HealthIntegrationTests
{
    [Fact]
    public async Task Health_BaseDisponibleYBrokerDeshabilitado_Retorna200SinToken()
    {
        // Arrange
        await using var factory = new OrdenesApiFactory();
        await factory.InitializeAsync();
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("DISPONIBLE", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("DISPONIBLE", Componente(json, "baseDeDatos"));
        Assert.Equal("DISPONIBLE", Componente(json, "broker"));
    }

    [Fact]
    public async Task Health_BaseInalcanzable_Retorna503()
    {
        // Arrange
        await using var factory = new OrdenesApiFactory();
        await factory.InitializeAsync();
        var client = factory.CreateClient();
        await factory.DetenerBaseAsync();

        // Act
        var response = await client.GetAsync("/health");

        // Assert
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("NO_DISPONIBLE", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("NO_DISPONIBLE", Componente(json, "baseDeDatos"));
        // H2: el cuerpo no expone la excepción ni la descripción de la falla.
        Assert.Equal(new[] { "estado", "componentes" }, json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.All(json.RootElement.GetProperty("componentes").EnumerateArray(),
            c => Assert.Equal(new[] { "nombre", "estado" }, c.EnumerateObject().Select(p => p.Name)));
    }

    // H2 (S27): {estado, componentes[{nombre, estado}]} con DISPONIBLE / NO_DISPONIBLE, igual en todos los servicios.
    private static string? Componente(JsonDocument json, string nombre) =>
        json.RootElement.GetProperty("componentes").EnumerateArray()
            .Single(c => c.GetProperty("nombre").GetString() == nombre)
            .GetProperty("estado").GetString();
}
