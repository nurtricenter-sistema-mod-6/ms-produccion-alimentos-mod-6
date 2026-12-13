using System.Text.RegularExpressions;

namespace MsProduccionAlimentos.Infrastructure.Correlacion;

/// <summary>
/// H3: el correlation id del flujo en curso (petición HTTP o mensaje consumido). Vive en un
/// AsyncLocal, así acompaña a todo el código async que corre debajo (handler, outbox) sin pasarlo
/// por parámetro. Lo establecen CorrelacionMiddleware y ProcesadorEventosIntegracion.
/// </summary>
public static partial class ContextoDeCorrelacion
{
    public const string Cabecera = "X-Correlation-Id";

    private static readonly AsyncLocal<string?> _actual = new();

    public static string? Actual => _actual.Value;

    /// <summary>Establece el id hasta el Dispose, que restaura el valor anterior.</summary>
    public static IDisposable Establecer(string id)
    {
        var anterior = _actual.Value;
        _actual.Value = id;
        return new Restaurador(anterior);
    }

    public static bool EsValido(string? valor) => valor is not null && Formato().IsMatch(valor);

    public static string Nuevo() => Guid.NewGuid().ToString("N");

    public static string ValidoONuevo(string? valor) => EsValido(valor) ? valor! : Nuevo();

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex Formato();

    private sealed class Restaurador(string? anterior) : IDisposable
    {
        public void Dispose() => _actual.Value = anterior;
    }
}
