namespace MsProduccionAlimentos.Domain.Enums;

/// <summary>
/// Cómo nació la orden: Manual (endpoints HTTP de cocina) o Corte (evento
/// entregas_del_dia.confirmadas de ms-catering). Se persiste como MANUAL / CORTE.
/// </summary>
public enum OrigenOrden
{
    Manual,
    Corte,
}
