namespace MsProduccionAlimentos.Domain.Errores;

/// <summary>Catálogo de errores de ms-produccion-alimentos (README, "Códigos de error").</summary>
public static class ErroresProduccion
{
    private static DomainException Validacion(string codigo, string mensaje) => new(codigo, mensaje, TipoError.Validacion);
    private static DomainException Conflicto(string codigo, string mensaje) => new(codigo, mensaje, TipoError.Conflicto);
    private static DomainException NoEncontrado(string codigo, string mensaje) => new(codigo, mensaje, TipoError.NoEncontrado);

    // --- Validación (400) ---
    public static DomainException IdentificadorInvalido(string nombre) =>
        Validacion("IDENTIFICADOR_INVALIDO", $"El identificador '{nombre}' no puede ser un Guid vacío.");
    public static DomainException EncargadoCocinaRequerido() =>
        Validacion("ENCARGADO_COCINA_REQUERIDO", "El encargado de cocina es obligatorio.");
    public static DomainException LoteProduccionRequerido() =>
        Validacion("LOTE_PRODUCCION_REQUERIDO", "El lote de producción no puede estar vacío.");
    public static DomainException MotivoCancelacionRequerido() =>
        Validacion("MOTIVO_CANCELACION_REQUERIDO", "Se debe indicar un motivo para cancelar la orden.");
    public static DomainException RecetaRequerida() =>
        Validacion("RECETA_REQUERIDA", "La receta es obligatoria.");
    public static DomainException CantidadInvalida() =>
        Validacion("CANTIDAD_INVALIDA", "La cantidad debe ser mayor a cero.");
    public static DomainException PacienteRequerido() =>
        Validacion("PACIENTE_REQUERIDO", "El paciente es obligatorio.");
    public static DomainException NombrePacienteRequerido() =>
        Validacion("NOMBRE_PACIENTE_REQUERIDO", "El nombre del paciente no puede estar vacío.");
    public static DomainException DireccionEntregaRequerida() =>
        Validacion("DIRECCION_ENTREGA_REQUERIDA", "La dirección de entrega no puede estar vacía.");
    public static DomainException NumeroIdRequerido() =>
        Validacion("NUMERO_ID_REQUERIDO", "El número de identificación no puede estar vacío.");
    public static DomainException PedidosRequeridos() =>
        Validacion("PEDIDOS_REQUERIDOS", "Debe incluir al menos un pedido para generar la orden.");
    public static DomainException ElementoNulo(string lista) =>
        Validacion("SOLICITUD_INVALIDA", $"La lista '{lista}' contiene un elemento vacío.");

    // --- Conflicto de estado (409) ---
    public static DomainException OrdenNoPendiente(string estado) =>
        Conflicto("ORDEN_NO_PENDIENTE", $"No se pueden agregar items a una orden en estado '{estado}'.");
    public static DomainException OrdenConItemsIncompletos() =>
        Conflicto("ORDEN_CON_ITEMS_INCOMPLETOS", "No se puede completar la orden: hay items que aún no están listos.");
    public static DomainException OrdenYaCompletada() =>
        Conflicto("ORDEN_YA_COMPLETADA", "No se puede cancelar una orden ya completada.");
    public static DomainException CantidadExcedeRequerida(int requerida) =>
        Conflicto("CANTIDAD_EXCEDE_REQUERIDA", $"La cantidad preparada excedería la cantidad requerida ({requerida}).");
    public static DomainException PaqueteNoEnPreparacion(string estado) =>
        Conflicto("PAQUETE_NO_EN_PREPARACION", $"No se pueden agregar porciones a un paquete en estado '{estado}'.");
    public static DomainException PorcionesSinEnvasar() =>
        Conflicto("PORCIONES_SIN_ENVASAR", "No se puede marcar el paquete como listo: hay porciones sin envasar.");
    public static DomainException RecetasPendientes() =>
        Conflicto("RECETAS_PENDIENTES", "El paquete no tiene recetas resueltas: el plan nutricional del día no llegó.");
    public static DomainException PaqueteNoListo(string estado) =>
        Conflicto("PAQUETE_NO_LISTO", $"No se puede entregar a logística un paquete en estado '{estado}'.");
    public static DomainException DireccionPendiente() =>
        Conflicto("DIRECCION_PENDIENTE", "La dirección de entrega del paquete está pendiente: no se puede entregar a logística.");
    public static DomainException DatosPacientePendientes() =>
        Conflicto("DATOS_PACIENTE_PENDIENTES", "El nombre o el número de identificación del paciente están pendientes: no se puede entregar a logística.");
    public static DomainException ContratoPendiente() =>
        Conflicto("CONTRATO_PENDIENTE", "El paciente no tiene un contrato de catering vigente en la réplica: no se puede entregar a logística.");
    public static DomainException PorcionYaEnvasada() =>
        Conflicto("PORCION_YA_ENVASADA", "La porción ya fue envasada.");

    // --- No encontrado (404) ---
    public static DomainException OrdenNoEncontrada(Guid id) =>
        NoEncontrado("ORDEN_NO_ENCONTRADA", $"No se encontró la orden con Id '{id}'.");
    public static DomainException ItemOrdenNoEncontrado(Guid id) =>
        NoEncontrado("ITEM_ORDEN_NO_ENCONTRADO", $"No se encontró el item con Id '{id}' en la orden.");
    public static DomainException PaqueteNoEncontrado(Guid id) =>
        NoEncontrado("PAQUETE_NO_ENCONTRADO", $"No se encontró el paquete con Id '{id}'.");
    public static DomainException PorcionNoEncontrada(Guid id) =>
        NoEncontrado("PORCION_NO_ENCONTRADA", $"No se encontró la porción con Id '{id}' en el paquete.");
}
