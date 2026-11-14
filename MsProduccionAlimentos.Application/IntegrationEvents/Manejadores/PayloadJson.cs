using System.Globalization;
using System.Text.Json;

namespace MsProduccionAlimentos.Application.IntegrationEvents.Manejadores;

/// <summary>
/// Lectura tolerante de payloads de otros equipos (REGLAS-MINIMAS M7): los servicios .NET
/// publican camelCase y los de Python snake_case, así que cada campo se busca por cualquiera de
/// sus nombres. Un campo obligatorio ausente o con un valor ilegible lanza FormatException: el
/// mensaje viola el contrato y va directo a la DLQ (M3). Nunca Parse, siempre TryParse.
/// </summary>
internal static class PayloadJson
{
    public static JsonElement Leer(string json)
    {
        using var documento = JsonDocument.Parse(json);
        if (documento.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormatException("El evento no es un objeto JSON.");
        return documento.RootElement.Clone();
    }

    public static JsonElement? Opcional(JsonElement e, params string[] nombres)
    {
        foreach (var nombre in nombres)
        {
            if (e.TryGetProperty(nombre, out var valor) && valor.ValueKind != JsonValueKind.Null)
                return valor;
        }

        return null;
    }

    public static JsonElement Requerido(JsonElement e, params string[] nombres) =>
        Opcional(e, nombres) ?? throw new FormatException($"Falta el campo '{nombres[0]}' en el evento.");

    public static Guid Guid(JsonElement e, params string[] nombres) =>
        GuidOpcional(e, nombres) ?? throw new FormatException($"Falta el campo '{nombres[0]}' en el evento.");

    public static Guid? GuidOpcional(JsonElement e, params string[] nombres)
    {
        var valor = Opcional(e, nombres);
        if (valor is null)
            return null;
        if (valor.Value.ValueKind == JsonValueKind.String && valor.Value.TryGetGuid(out var guid) && guid != System.Guid.Empty)
            return guid;
        throw new FormatException($"El campo '{nombres[0]}' no es un identificador válido.");
    }

    public static string Texto(JsonElement e, params string[] nombres) =>
        TextoOpcional(e, nombres) ?? throw new FormatException($"Falta el campo '{nombres[0]}' en el evento.");

    public static string? TextoOpcional(JsonElement e, params string[] nombres)
    {
        var valor = Opcional(e, nombres);
        if (valor is null)
            return null;
        if (valor.Value.ValueKind != JsonValueKind.String)
            throw new FormatException($"El campo '{nombres[0]}' no es un texto.");
        return valor.Value.GetString();
    }

    public static DateOnly Fecha(JsonElement e, params string[] nombres)
    {
        var texto = Texto(e, nombres);
        if (texto.Length >= 10
            && DateOnly.TryParseExact(texto[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
            return fecha;
        throw new FormatException($"El campo '{nombres[0]}' no es una fecha válida.");
    }

    public static DateOnly? FechaOpcional(JsonElement e, params string[] nombres) =>
        Opcional(e, nombres) is null ? null : Fecha(e, nombres);

    public static int Entero(JsonElement e, params string[] nombres)
    {
        var valor = Requerido(e, nombres);
        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var numero))
            return numero;
        throw new FormatException($"El campo '{nombres[0]}' no es un entero.");
    }

    public static bool Booleano(JsonElement e, bool porDefecto, params string[] nombres) =>
        Opcional(e, nombres) switch
        {
            null => porDefecto,
            { ValueKind: JsonValueKind.True } => true,
            { ValueKind: JsonValueKind.False } => false,
            _ => throw new FormatException($"El campo '{nombres[0]}' no es un booleano."),
        };

    // T30: signo, espacios y punto decimal, sin separador de miles ("1,50" no es 150).
    private const NumberStyles EstiloDecimal = NumberStyles.Number & ~NumberStyles.AllowThousands;

    /// <summary>Número JSON o texto con cultura invariante ("1.50", como lo publica ms-plan-nutricional).</summary>
    public static decimal? Decimal(JsonElement e, params string[] nombres)
    {
        var valor = Opcional(e, nombres);
        if (valor is null)
            return null;
        if (valor.Value.ValueKind == JsonValueKind.Number && valor.Value.TryGetDecimal(out var numero))
            return numero;
        if (valor.Value.ValueKind == JsonValueKind.String
            && decimal.TryParse(valor.Value.GetString(), EstiloDecimal, CultureInfo.InvariantCulture, out var texto))
            return texto;
        throw new FormatException($"El campo '{nombres[0]}' no es un número.");
    }

    public static IReadOnlyList<JsonElement> Lista(JsonElement e, params string[] nombres)
    {
        var valor = Requerido(e, nombres);
        if (valor.ValueKind != JsonValueKind.Array)
            throw new FormatException($"El campo '{nombres[0]}' no es una lista.");
        return valor.EnumerateArray().ToList();
    }
}
