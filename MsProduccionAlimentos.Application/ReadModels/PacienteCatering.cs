namespace MsProduccionAlimentos.Application.ReadModels;

/// <summary>
/// Réplica local (read model) de un paciente con catering, armada solo con eventos de
/// integración: servicio.contratado (contrato, nombre, CI), calendario.creado (dirección
/// por defecto y contrato de la saga) y entregas_del_dia.confirmadas (contrato de cada entrega);
/// contrato.anulado borra el contrato. Con ella Producción arma el evento paquetes.listos para Logística sin
/// consultar a otros servicios por HTTP.
/// </summary>
public class PacienteCatering
{
    public Guid PacienteId { get; set; }
    public Guid? ContratoCateringId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string NroIdentificacion { get; set; } = string.Empty;
    public string? Direccion { get; set; }
    public string? Referencia { get; set; }
    public string? Zona { get; set; }
    public decimal? Latitud { get; set; }
    public decimal? Longitud { get; set; }
}
