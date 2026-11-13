namespace MsProduccionAlimentos.Domain.Errores;

/// <summary>Clase de error de negocio; la capa web la traduce a 400, 409 o 404 (REGLAS-MINIMAS D2, S19).</summary>
public enum TipoError
{
    Validacion,
    Conflicto,
    NoEncontrado,
}

/// <summary>
/// Error de negocio con un código del catálogo del servicio (README, "Códigos de error").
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
