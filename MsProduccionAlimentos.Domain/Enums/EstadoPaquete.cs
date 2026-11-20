namespace MsProduccionAlimentos.Domain.Enums;

public enum EstadoPaquete
{
    EnPreparacion,
    Listo,
    EntregadoLogistica,

    /// <summary>
    /// Paquete del corte D-1 cuyo plan nutricional del día no llegó (sin plan o sin
    /// réplica del día). Se produce sin porciones: nunca se inventan recetas.
    /// </summary>
    PendienteRecetas,
}
