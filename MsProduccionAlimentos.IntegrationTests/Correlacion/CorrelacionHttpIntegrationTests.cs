using System.Net;
using System.Net.Http.Headers;
using MsProduccionAlimentos.IntegrationTests.Infrastructure;
using Xunit;

namespace MsProduccionAlimentos.IntegrationTests.Correlacion;

// H3: toda respuesta HTTP trae X-Correlation-Id con el valor efectivo (el recibido si es válido,
// uno nuevo si falta o no cumple el formato), también las de error.
[Collection(ColeccionApi.Nombre)]
[Trait("Capa", "Integracion")]
public class CorrelacionHttpIntegrationTests
{
    private const string Cabecera = "X-Correlation-Id";

    private readonly OrdenesApiFactory _factory;

    public CorrelacionHttpIntegrationTests(OrdenesApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Peticion_ConIdValido_LoDevuelveEnLaRespuesta()
    {
        // Arrange
        var request = PeticionAutenticada();
        request.Headers.Add(Cabecera, "prueba-correlacion.01");

        // Act
        var response = await _factory.CreateClient().SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("prueba-correlacion.01", Assert.Single(response.Headers.GetValues(Cabecera)));
    }

    [Fact]
    public async Task Peticion_SinId_DevuelveUnoGenerado()
    {
        // Act
        var response = await _factory.CreateClient().SendAsync(PeticionAutenticada());

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(Cabecera)));
    }

    [Theory]
    [InlineData("con espacios")]
    [InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
    public async Task Peticion_ConIdInvalido_LoReemplazaPorUnoGenerado(string invalido)
    {
        // Arrange
        var request = PeticionAutenticada();
        request.Headers.TryAddWithoutValidation(Cabecera, invalido);

        // Act
        var response = await _factory.CreateClient().SendAsync(request);

        // Assert
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(Cabecera)));
    }

    [Fact]
    public async Task Peticion_SinToken_Responde401ConElId()
    {
        // Arrange
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/ordenes");
        request.Headers.Add(Cabecera, "error-401");

        // Act
        var response = await _factory.CreateClient().SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("error-401", Assert.Single(response.Headers.GetValues(Cabecera)));
    }

    private static HttpRequestMessage PeticionAutenticada()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/ordenes");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", TokenDePrueba.Generar("cocina"));
        return request;
    }
}
