using System.Net.Http.Json;
using System.Text.Json;
using MsProduccionAlimentos.Application.Interfaces;

namespace MsProduccionAlimentos.Infrastructure.ExternalClients;

public class PacientesApiClient : IPacientesApiClient
{
    // S27: ms-pacientes responde 400 PACIENTE_NO_ENCONTRADO a un id bien formado que no existe.
    private const string PacienteNoEncontrado = "PACIENTE_NO_ENCONTRADO";

    private readonly HttpClient _httpClient;

    public PacientesApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<PacienteInfoDto?> ObtenerPaciente(Guid pacienteId, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync($"/api/pacientes/{pacienteId}", cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest
            && await LeerCodigoAsync(response, cancellationToken) == PacienteNoEncontrado)
            return null;

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PacienteInfoDto>(cancellationToken: cancellationToken);
    }

    private static async Task<string?> LeerCodigoAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var cuerpo = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
            return cuerpo.ValueKind == JsonValueKind.Object && cuerpo.TryGetProperty("codigo", out var codigo)
                ? codigo.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
