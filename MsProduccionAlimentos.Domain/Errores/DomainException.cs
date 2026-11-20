namespace MsProduccionAlimentos.Domain.Errores;

/// <summary>Clase de error de negocio; la capa web la traduce a 400 o 409 (D2).</summary>
public enum TipoError
{
    Validacion,
    Conflicto,
    NoEncontrado,
}

/// <summary>
/// Error de negocio con un código del catálogo del servicio (README, "Errores").
/// La lanzan los agregados antes de mutar el estado y los handlers cuando un recurso no existe.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string codigo, string mensaje, TipoError tipo) : base(mensaje)
    {
        Codigo = codigo;
        Tipo = tipo;
    }

    public string Codigo { get; }

    public TipoError Tipo { get; }
}
