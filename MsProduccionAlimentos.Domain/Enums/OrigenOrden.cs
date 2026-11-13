namespace MsProduccionAlimentos.Domain.Enums;

/// <summary>
/// Cómo nació la orden: Manual (endpoints HTTP de cocina) o Corte (evento
/// entregas_del_dia.confirmadas de ms-catering, S11). Se persiste como MANUAL / CORTE.
/// </summary>
public enum OrigenOrden
{
    Manual,
    Corte,
}
