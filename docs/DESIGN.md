# ms-produccion-alimentos — Diseño

BC5 Producción de alimentos · .NET 8, EF Core 8, MediatR 12.5.0, SQL Server, RabbitMQ.Client 6.8.1, Consul · puerto host 5234 (contenedor 8080).
Si este documento y el código se contradicen, manda el código (G3).

## Índice

1. [Propósito](#1-propósito)
2. [Ubicación en el sistema](#2-ubicación-en-el-sistema)
3. [Lenguaje ubicuo](#3-lenguaje-ubicuo)
4. [Historias de usuario / casos de uso](#4-historias-de-usuario--casos-de-uso)
5. [Modelo de dominio](#5-modelo-de-dominio)
6. [Invariantes](#6-invariantes)
7. [Máquinas de estado](#7-máquinas-de-estado)
8. [Eventos de dominio y políticas](#8-eventos-de-dominio-y-políticas)
9. [Integración con otros contextos](#9-integración-con-otros-contextos)
10. [Diseño CQRS](#10-diseño-cqrs)
11. [API REST](#11-api-rest)
12. [Flujos principales](#12-flujos-principales)
13. [Catálogo de errores](#13-catálogo-de-errores)
14. [Persistencia](#14-persistencia)
15. [Plan de pruebas](#15-plan-de-pruebas)
16. [Trazabilidad](#16-trazabilidad)
17. [Guía de ejecución](#17-guía-de-ejecución)
18. [Decisiones de diseño](#18-decisiones-de-diseño)
19. [Desviaciones conocidas](#19-desviaciones-conocidas)
20. [Fuera de alcance](#20-fuera-de-alcance)
21. [Integración del Módulo 5](#21-integración-del-módulo-5)

Reglas comunes (códigos G, A, D, M, S, H, K) y reglas de trabajo: [`CLAUDE.md`](../CLAUDE.md) de este repositorio. Los contratos de los eventos siguen el catálogo de eventos del sistema (§5).

---

## 1. Propósito

Convierte lo que el calendario de entrega confirma en comida producida y etiquetada, y la entrega a logística. Es dueño de:

- la **Orden de producción** (con sus ítems por receta);
- el **Paquete** de cada paciente y día (con sus porciones y su etiqueta);
- la decisión de cuándo un paquete puede salir hacia Logística (`paquetes.listos`).

No decide qué come el paciente (eso es el Plan, BC2), cuándo se entrega (Calendario de entrega, BC4) ni quién tiene contrato (BC3): lo recibe por eventos y lo guarda en réplicas locales.

## 2. Ubicación en el sistema

| Aspecto | Valor | Fuente |
|---|---|---|
| Contexto | BC5 Producción de alimentos | `CLAUDE.md` |
| Upstream (eventos que consume con efecto) | ms-catering (BC4), ms-plan-nutricional (BC2), ms-contratos (BC3) | §9 |
| Downstream | ms-logistica-entrega (BC6) recibe `paquetes.listos`; `orden.cancelada` no tiene consumidor (informativo, M8) | catálogo §5 |
| Relación de contexto | Conformista con los payloads de catering, plan y contratos; réplicas por event-carried state transfer (sin HTTP en tiempo de ejecución, A4) | §9 |
| Prefijo del gateway | `/produccion/**` (el gateway quita el prefijo) | configuración de rutas de ms-api-gateway |
| Nombre en Consul | `produccion` (`ServiceDiscovery:ServiceId`) | `Api/ServiceDiscovery/ServiceRegistration.cs`, `appsettings.json` |
| Puerto | host 5234, contenedor 8080 | `docker-compose.yml` |
| Base de datos | SQL Server propio (`NurTricenterProduccion` en Docker) | `docker-compose.yml` |
| Cola de consumo | `ms-produccion.eventos` (DLQ `ms-produccion.eventos.dlq`) | `Infrastructure/Messaging/RabbitMqOptions.cs` |

Capas (A1): `Domain` ← `Application` ← `Infrastructure` / `Api`.

```
MsProduccionAlimentos.Domain          agregados, entidades, objetos de valor, errores de negocio
MsProduccionAlimentos.Application     comandos + handlers, queries (solo el record), DTOs, puertos,
                                      manejadores de eventos de integración, read models de réplica
MsProduccionAlimentos.Infrastructure  EF Core, repositorios, handlers de queries, outbox, inbox,
                                      consumidor y publicador RabbitMQ, health checks
MsProduccionAlimentos.Api             controladores, JWT, middleware de errores, Consul, /health
```

## 3. Lenguaje ubicuo

| Término | Significado en este servicio |
|---|---|
| **Orden de producción** | Documento de cocina de una fecha, con un ítem por receta y la cantidad total a preparar. Nace manual (HTTP) o del corte D-1. |
| **Ítem de orden** | Una receta con `cantidadRequerida` y `cantidadPreparada` (enteras). |
| **Paquete** | Lo que recibe un paciente en una fecha: porciones + etiqueta. Pertenece a una orden. |
| **Porción** | Una receta con `cantidad` decimal dentro de un paquete; se envasa una vez. |
| **Etiqueta** | Nombre del paciente, dirección de entrega y número de identificación. Cada dato puede estar pendiente (`null`). |
| **Corte D-1** | El evento `entregas_del_dia.confirmadas` que catering publica el día anterior; dispara la orden del día. |
| **Origen** | `MANUAL` (HTTP) o `CORTE` (evento). |
| **Réplica** | Copia local, armada solo con eventos, de paciente/contrato, dirección del día y plan nutricional. |
| **PendienteRecetas** | Estado de un paquete del corte sin recetas resueltas. |
| **Entregar a logística** | Marcar el paquete listo, entregarlo y publicar `paquetes.listos`. |

## 4. Historias de usuario / casos de uso

| # | Como… | Quiero… | Endpoint / disparador |
|---|---|---|---|
| U1 | cocina | que el día antes se genere la orden y un paquete por entrega confirmada | evento `entregas_del_dia.confirmadas` |
| U2 | cocina | crear una orden a mano con sus ítems | `POST /api/ordenes` |
| U3 | cocina | crear de una vez la orden y los paquetes desde una lista de pedidos | `POST /api/ordenes/desde-pedidos` |
| U4 | cocina | registrar cuánto se preparó de un ítem | `POST /api/ordenes/{id}/items/{itemId}/preparar` |
| U5 | cocina | cancelar una orden con motivo y avisar al sistema | `POST /api/ordenes/{id}/cancelar` |
| U6 | cocina | armar un paquete a mano | `POST /api/paquetes` |
| U7 | cocina | cargar a mano las recetas de un paquete `PendienteRecetas` | `POST /api/paquetes/{id}/porciones` |
| U8 | cocina | envasar una porción | `POST /api/paquetes/{id}/porciones/{porcionId}/envasar` |
| U9 | cocina | entregar el paquete a logística | `POST /api/paquetes/{id}/entregar` |
| U10 | repartidor | consultar un paquete | `GET /api/paquetes/{id}` |
| U11 | admin | ver los últimos eventos recibidos | `GET /api/integracion/eventos-recibidos` |
| U12 | sistema | conservar contrato, nombre, CI, dirección y plan de cada paciente | eventos `servicio.contratado`, `calendario.creado`, `direccion_entrega.cambiada`, `plan_nutricional.actualizado`, `contrato.anulado` |

## 5. Modelo de dominio

Dos agregados. Ningún setter público; las colecciones son privadas y se exponen como `IReadOnlyList` (D1).

```mermaid
classDiagram
    class OrdenProduccion {
        OrdenId Id
        DateOnly Fecha
        EstadoOrden Estado
        Guid? EncargadoCocinaId
        OrigenOrden Origen
        string LoteProduccion
        Generar() CrearDesdeCorte()
        AgregarItem() MarcarItemPreparado() Completar() Cancelar()
    }
    class ItemOrden { ItemOrdenId Id; Guid RecetaId; int CantidadRequerida; int CantidadPreparada }
    class Paquete {
        PaqueteId Id
        Guid PacienteId
        OrdenId OrdenId
        DateOnly Fecha
        Etiqueta Etiqueta
        EstadoPaquete Estado
        Armar() ArmarPendienteRecetas() AgregarPorcion() MarcarListo() EntregarALogistica()
        ResolverDireccion() CompletarDatosPaciente()
    }
    class Porcion { PorcionId Id; Guid RecetaId; decimal Cantidad; bool EstaEnvasada }
    class Etiqueta { string? NombrePaciente; string? DireccionEntrega; string? NumeroId }
    OrdenProduccion "1" *-- "*" ItemOrden
    Paquete "1" *-- "*" Porcion
    Paquete *-- Etiqueta
    Paquete ..> OrdenProduccion : OrdenId (solo el id)
```

| Elemento | Tipo | Archivo |
|---|---|---|
| `OrdenProduccion` | Raíz de agregado | `Domain/Aggregates/OrdenProduccion.cs` |
| `ItemOrden` | Entidad hija | `Domain/Entities/ItemOrden.cs` |
| `Paquete` | Raíz de agregado | `Domain/Aggregates/Paquete.cs` |
| `Porcion` | Entidad hija | `Domain/Entities/Porcion.cs` |
| `Etiqueta` | Objeto de valor (record inmutable) | `Domain/ValueObjects/Etiqueta.cs` |
| `OrdenId`, `ItemOrdenId`, `PaqueteId`, `PorcionId` | Ids tipados | `Domain/ValueObjects/` |
| `EstadoOrden`, `EstadoPaquete`, `OrigenOrden` | Enumeraciones | `Domain/Enums/` |

- `Paquete` referencia a la orden solo por `OrdenId` (un agregado por transacción, D3); el modelo EF no declara una FK entre `Paquetes` y `OrdenesProd`.
- `Etiqueta.DireccionPendiente` y `DatosPacientePendientes` se **derivan** de los `null`; no se guardan.
- `Etiqueta.Crear` exige los tres datos; `CrearConPendientes` (usada por el corte) acepta cualquiera como `null` y normaliza vacíos a `null`: nunca se inventa un texto que parezca real (D6).

**Réplicas (read models, no son agregados)** en `Application/ReadModels/`:

| Réplica | Campos | Alimentada por |
|---|---|---|
| `PacienteCatering` | contrato, nombre, CI, dirección por defecto (calle, referencia, zona, lat, lon) | `servicio.contratado`, `calendario.creado`, `entregas_del_dia.confirmadas`; `contrato.anulado` borra contrato, nombre y CI |
| `DireccionEntregaDia` | dirección de un paciente en una fecha | `direccion_entrega.cambiada`, `entregas_del_dia.confirmadas` |
| `PlanReplica` → `DiaPlanReplica` → `RecetaDiaPlanReplica` | plan, días (número y fecha opcional) y recetas con cantidad | `plan_nutricional.actualizado` (foto completa) |

## 6. Invariantes

Las invariantes se comprueban dentro del agregado antes de mutar el estado y lanzan `DomainException` con el código de [`ErroresProduccion`](../MsProduccionAlimentos.Domain/Errores/ErroresProduccion.cs) (§13).

| Código | Regla | Origen | Dónde se hace cumplir |
|---|---|---|---|
| `ID_INVALIDO` | Ningún id externo vacío entra a un agregado (`encargadoCocinaId`, `pacienteId`, `recetaId`) | D6 | `OrdenProduccion.Generar`, `Paquete.Armar` / `ArmarPendienteRecetas`, `ItemOrden.Crear`, `Porcion.Crear` |
| `LOTE_PRODUCCION_REQUERIDO` | La orden manual lleva lote | caso | `OrdenProduccion.Generar` |
| `CANTIDAD_INVALIDA` | Cantidad de ítem, porción o preparado mayor a cero | caso | `ItemOrden.Crear`, `ItemOrden.MarcarPreparado`, `Porcion.Crear` |
| `ORDEN_NO_PENDIENTE` | Solo se agregan ítems a una orden `Pendiente` | caso | `OrdenProduccion.AgregarItem` |
| `CANTIDAD_EXCEDE_REQUERIDA` | Lo preparado no supera lo requerido | caso | `ItemOrden.MarcarPreparado` |
| `ORDEN_CON_ITEMS_INCOMPLETOS` | Completar exige todos los ítems completos | caso | `OrdenProduccion.Completar` |
| `ORDEN_YA_COMPLETADA` | Una orden completada no se cancela | caso | `OrdenProduccion.Cancelar` |
| `MOTIVO_CANCELACION_REQUERIDO` | Cancelar exige motivo | caso | `OrdenProduccion.Cancelar` |
| `PAQUETE_NO_EN_PREPARACION` | Solo se agregan porciones a un paquete `EnPreparacion` o `PendienteRecetas` | caso | `Paquete.AgregarPorcion` |
| `PORCION_YA_ENVASADA` | Una porción se envasa una vez | caso | `Porcion.Envasar` |
| `RECETAS_PENDIENTES` | Un paquete `PendienteRecetas` no se marca listo | corte D-1 | `Paquete.MarcarListo` |
| `PORCIONES_SIN_ENVASAR` | Listo exige todas las porciones envasadas | caso | `Paquete.MarcarListo` |
| `DIRECCION_PENDIENTE` | No se entrega un paquete sin dirección | corte D-1 | `Paquete.EntregarALogistica` |
| `DATOS_PACIENTE_PENDIENTES` | No se entrega un paquete sin nombre o CI | corte D-1 | `Paquete.EntregarALogistica` |
| `PAQUETE_NO_LISTO` | Solo se entrega un paquete `Listo` | caso | `Paquete.EntregarALogistica` |
| `NOMBRE_PACIENTE_REQUERIDO`, `DIRECCION_ENTREGA_REQUERIDA`, `NUMERO_ID_REQUERIDO` | Etiqueta completa por HTTP; los completados posteriores no aceptan vacíos | caso | `Etiqueta.Crear`, `ConDireccion`, `ConDatosPaciente` |
| `CONTRATO_PENDIENTE` | Sin contrato en la réplica no se publica `paquetes.listos` (nunca `Guid.Empty`) | D6 | `EntregarALogisticaCommandHandler` (lee la réplica, que no es del agregado) |
| Un corte por fecha | Índice único filtrado `UX_OrdenesProd_Fecha_Corte` | corte D-1 | `NurTricenterDbContext`, `EntregasDelDiaConfirmadasManejador`, `ProcesadorEventosIntegracion` |

Las reglas de negocio de este BC (D4) no se duplican en otros servicios; las del paciente, el plan o el calendario viven en sus dueños.

## 7. Máquinas de estado

**Orden de producción** (`EstadoOrden`, se persiste como texto):

```mermaid
stateDiagram-v2
    [*] --> Pendiente: Generar / CrearDesdeCorte
    Pendiente --> Completada: Completar() (todos los ítems completos)
    Pendiente --> Cancelada: Cancelar(motivo)
    Cancelada --> Cancelada: Cancelar(motivo) otra vez (sin guarda)
```

- `EnPreparacion` existe en el enum pero ningún código lo asigna.
- `Completar()` existe en el dominio y tiene test, pero **ningún comando ni endpoint lo invoca** (ver §19).
- `Cancelar` solo se rechaza si la orden está `Completada` (§19, punto 4).
- Una orden de corte en la que todas las entregas quedaron `PendienteRecetas` nace sin ítems; cargar porciones a mano en esos paquetes no le agrega ítems.

**Paquete** (`EstadoPaquete`):

```mermaid
stateDiagram-v2
    [*] --> EnPreparacion: Armar (HTTP, desde-pedidos, corte con recetas)
    [*] --> PendienteRecetas: ArmarPendienteRecetas (corte sin recetas)
    PendienteRecetas --> EnPreparacion: AgregarPorcion (la primera)
    EnPreparacion --> EnPreparacion: AgregarPorcion
    EnPreparacion --> Listo: MarcarListo (todas envasadas)
    Listo --> EntregadoLogistica: EntregarALogistica
```

`POST /api/paquetes/{id}/entregar` ejecuta `MarcarListo` y `EntregarALogistica` en la misma llamada: `Listo` no se observa por HTTP como estado estable. `AgregarPorcion` solo se acepta en `EnPreparacion` o `PendienteRecetas`.

- Orden de las comprobaciones de `entregar` (`EntregarALogisticaCommandHandler`): completa nombre, CI y dirección desde la réplica; `MarcarListo` (`RECETAS_PENDIENTES`, `PORCIONES_SIN_ENVASAR`); `EntregarALogistica` (`DIRECCION_PENDIENTE`, `DATOS_PACIENTE_PENDIENTES`, `PAQUETE_NO_LISTO`); por último el contrato de la réplica (`CONTRATO_PENDIENTE`).
- Un paquete `EnPreparacion` sin porciones (`POST /api/paquetes` sin cargar porciones) pasa `MarcarListo`: no hay porciones sin envasar.
- Un paquete no tiene estado cancelado: ni la cancelación de su orden ni un evento de otro BC lo cambian (§19, punto 5).

## 8. Eventos de dominio y políticas

| Evento de dominio | Lo emite | Política |
|---|---|---|
| `OrdenCancelada(OrdenId, Motivo, FechaCancelacion)` | `OrdenProduccion.Cancelar` | `CancelarOrdenCommandHandler` lo traduce a `OrdenCanceladaIntegrationEvent` y lo encola en el outbox (`orden.cancelada`), en la misma transacción que la orden |

- Es el único evento de dominio. `UnitOfWork.GuardarCambios` solo llama a `SaveChangesAsync`: no publica eventos de dominio por MediatR; el handler los recorre y limpia (`LimpiarEventos`).
- `paquetes.listos` no nace de un evento de dominio: lo construye `EntregarALogisticaCommandHandler` y lo encola en el outbox.

## 9. Integración con otros contextos

Catálogo completo y campos: catálogo de eventos del sistema (§5). Aquí solo lo que hace este servicio.

**Publica** (camelCase, `JsonEventos.Opciones`, enums como texto; el instante lo toma el `TimeProvider` en UTC; `OrdenCancelada.FechaCancelacion` también: `CancelarOrdenCommandHandler` lo pasa a `OrdenProduccion.Cancelar`, D7):

| Routing key | Quién lo arma | Notas |
|---|---|---|
| `paquetes.listos` | `EntregarALogisticaCommandHandler` | Un paquete por evento. `contratoCateringId` sale de la réplica `PacienteCatering`; sin contrato, 409 `CONTRATO_PENDIENTE` y no se publica. Dirección: la del día (réplica) → la del calendario (réplica) → la de la etiqueta. Zona vacía ⇒ `"Sin zona"`; ciudad fija `Santa Cruz de la Sierra`; sin coordenadas ⇒ por defecto `(-17.7833, -63.1821)`. Coordenadas, zona y ciudad por defecto son la excepción vigente de D6 y K2 (§19, puntos 1 y 2). Código QR `NUR-{paqueteId:N}`. |
| `orden.cancelada` | `CancelarOrdenCommandHandler` | `ordenId`, `motivo`, `fechaCancelacion`. Informativo (M8). |

**Consume** (un manejador por routing key, `IManejadorEventoIntegracion`; los payloads se leen con `PayloadJson`, tolerante a snake_case y camelCase, M7):

| Routing key | Manejador | Efecto |
|---|---|---|
| `entregas_del_dia.confirmadas` | `EntregasDelDiaConfirmadasManejador` | Corte D-1: ver abajo. |
| `plan_nutricional.actualizado` | `PlanNutricionalActualizadoManejador` | Reemplaza la foto completa de la réplica del plan (`ReplicaPlanesStore.ReemplazarPlanAsync`: borra días y recetas anteriores, inserta los nuevos). No reescribe órdenes ya generadas. Una cantidad de receta ≤ 0 o ilegible viola el contrato. |
| `servicio.contratado` | `ServicioContratadoManejador` | Si `tipoServicio` es `CATERING`, guarda contrato, nombre y CI en `PacienteCatering` (un nombre o CI ausente no borra el que ya está); otro tipo (`ASESORAMIENTO`) se ignora. |
| `calendario.creado` | `CalendarioCreadoManejador` | Guarda la dirección por defecto; con `direccion_pendiente: true` la deja vacía (el texto «Por definir» no se toma como dirección); un `contrato_id` `null` no borra el que ya está. |
| `direccion_entrega.cambiada` | `DireccionEntregaCambiadaManejador` | Guarda la dirección del día y resuelve `DireccionPendiente` de los paquetes de ese paciente y fecha. |
| `contrato.anulado` | `ContratoAnuladoManejador` (saga de contratación, catálogo de eventos §5.1) | Si la réplica existe y tiene ese contrato, borra contrato, nombre y CI (conserva la dirección); si no, no hace nada (idempotente). No toca paquetes ya producidos: su `entregar` responde 409 `CONTRATO_PENDIENTE`. |
| `paciente.registrado`, `dia_sin_entrega.marcado`, `calendario.cancelado`, `calendario.completado` | `BitacoraEventoManejador` (registrado en `Infrastructure/DependencyInjection.cs`) | Solo log; el payload queda en el inbox (M8: informativos para este servicio). `calendario.cancelado` no tiene efecto a propósito (§18). |

`contrato.cancelado` no se enlaza a la cola: no hay manejador (§18).

**Corte D-1 (`entregas_del_dia.confirmadas`)**, en un único `SaveChanges` junto con el inbox (M5):

| Decisión | Comportamiento |
|---|---|
| Un corte por fecha | Si ya existe una orden `CORTE` de esa fecha, el evento se ignora y se confirma. Si dos llegan a la vez, la violación del índice `UX_OrdenesProd_Fecha_Corte` se detecta por su nombre y solo se registra el inbox. |
| Contrato | `contrato_id` de cada entrega se guarda en la réplica (un `null` no borra el existente). |
| Recetas | El día del plan se busca por `fecha_entrega` y, si el plan no trae fechas, por `numero_dia`. Con día y recetas: paquete `EnPreparacion` con una porción por receta (cantidad del plan) y un ítem de la orden por receta con el total de porciones. Sin `plan_nutricional_id`, sin réplica del día o sin recetas: paquete `PendienteRecetas` sin porciones. |
| Datos pendientes | Dirección `null` si `direccion_pendiente` o no viene calle; nombre y CI salen de la réplica y quedan `null` si no hay `servicio.contratado`. El paquete se produce igual; `entregar` responde 409 hasta resolverlo. |
| Dirección del día | La dirección con coordenadas de cada entrega se guarda en `DireccionEntregaDia` (una vez por paciente en el evento). |
| Contrato violado | Corte sin `entregas`, fecha ilegible, ids vacíos o campos obligatorios ausentes ⇒ `FormatException` ⇒ DLQ. |
| Orden | `OrdenProduccion.CrearDesdeCorte(fecha)`: lote `CORTE-yyyyMMdd`, `EncargadoCocinaId = null`. |

**Lectura de decimales.** Un número JSON se lee tal cual; un texto (por ejemplo `"1.50"`, como lo publica ms-plan-nutricional) se lee con cultura invariante, con signo, espacios y punto decimal, **sin separador de miles** (`NumberStyles.Number & ~AllowThousands`). `"1,50"` o `"1,500.00"` no son un número: `FormatException` ⇒ DLQ. Vale para `cantidad` del plan, `latitud` y `longitud`. Fechas: `yyyy-MM-dd` con `TryParseExact`; nunca `Parse`.

**HTTP síncrono.** Ninguno: sin HTTP síncrono entre servicios (A4).

## 10. Diseño CQRS

MediatR 12.5.0 registrado desde los ensamblados de Application e Infrastructure (`Api/Program.cs`).

**Comandos** (`Application/Commands/<Caso>/`, handler junto a su comando):

| Comando | Handler | Devuelve | Agregado(s) |
|---|---|---|---|
| `GenerarOrdenCommand` | `GenerarOrdenCommandHandler` | `Guid` | `OrdenProduccion` |
| `GenerarOrdenDesdePedidosCommand` | `GenerarOrdenDesdePedidosCommandHandler` | `OrdenId` + `PaqueteIds` | `OrdenProduccion` y N `Paquete` en una transacción (excepción justificada a D3, como el corte) |
| `MarcarItemPreparadoCommand` | `MarcarItemPreparadoCommandHandler` | `Unit` | `OrdenProduccion` |
| `CancelarOrdenCommand` | `CancelarOrdenCommandHandler` | `Unit` | `OrdenProduccion` + outbox |
| `ArmarPaqueteCommand` | `ArmarPaqueteCommandHandler` | `Guid` | `Paquete` |
| `AgregarPorcionCommand` | `AgregarPorcionCommandHandler` | `Guid` | `Paquete` |
| `EnvasarPorcionCommand` | `EnvasarPorcionCommandHandler` | `Unit` | `Paquete` |
| `EntregarALogisticaCommand` | `EntregarALogisticaCommandHandler` | `Unit` | `Paquete` + outbox |

`GenerarOrdenDesdePedidos` suma las cantidades de cada receta en los ítems de una sola orden (lote `LOTE-yyyyMMdd-XXXXXXXX`) y arma un paquete por pedido con una porción por receta.

**Consultas** (el record vive en `Application/Queries/`, el handler en `Infrastructure/Queries/`: A2; `AsNoTracking`):

| Query | Handler | DTO |
|---|---|---|
| `ListarOrdenesQuery` | `ListarOrdenesQueryHandler` | `List<OrdenDto>` |
| `ObtenerOrdenPorIdQuery` | `ObtenerOrdenPorIdQueryHandler` | `OrdenDto?` |
| `ObtenerPaquetePorIdQuery` | `ObtenerPaquetePorIdQueryHandler` | `PaqueteDto?` |

- `OrdenDto` expone `items[{ id, recetaId, cantidadRequerida, cantidadPreparada }]`, `totalItems`, `itemsCompletos`, `fecha`, `estado`, `loteProduccion` y las fechas de auditoría.
- `PaqueteDto` expone `porciones[{ id, recetaId, cantidad, estaEnvasada }]`, `totalPorciones`, `nombrePaciente`, `direccionPendiente`, `datosPacientePendientes`, `estado` y las fechas de auditoría. No devuelve la dirección ni el número de identificación.
- Las proyecciones (`Infrastructure/Queries/Proyecciones.cs`) traducen a SQL y convierten a DTO en memoria; las fechas de auditoría salen en UTC-4 vía `ZonaNegocio.EnZona`.
- Un id inexistente: el controlador lanza `ErroresProduccion.*NoEncontrada` (400, D2).

## 11. API REST

Autenticación: JWT con `FallbackPolicy` autenticada (S2, S8); solo `/health` es anónimo. El rol viaja en el claim `rol`. Un token con **varios** `rol` pierde todos (`OnTokenValidated`) y todo endpoint con roles responde 403. Los roles son `admin`, `cocina`, `repartidor` (`Api/Seguridad/Roles.cs`); el rol `paciente` no accede a ningún endpoint de este servicio (S4 no aplica: ningún recurso se consulta por pertenencia al paciente).

Todo éxito es **200 con cuerpo JSON en camelCase** (A5): nunca 201 ni 204. Cada escritura devuelve el recurso como lo devuelve su GET. Las rutas **no** llevan restricción `:guid`: un id mal formado llega al model binding y responde 400 `ID_INVALIDO` con el nombre del parámetro.

| Método | Ruta | Roles | Cuerpo de éxito | Errores propios |
|---|---|---|---|---|
| GET | `/api/ordenes` | admin, cocina | `OrdenDto[]` | — |
| POST | `/api/ordenes` | admin, cocina | `OrdenDto` | 400 `ID_INVALIDO`, `LOTE_PRODUCCION_REQUERIDO`, `CANTIDAD_INVALIDA`, `ELEMENTO_REQUERIDO` |
| GET | `/api/ordenes/{id}` | admin, cocina | `OrdenDto` | 400 `ORDEN_NO_ENCONTRADA` |
| POST | `/api/ordenes/desde-pedidos` | admin, cocina | `{ orden: OrdenDto, paquetes: PaqueteDto[] }` | 400 `PEDIDOS_REQUERIDOS`, `ELEMENTO_REQUERIDO`, `NOMBRE_PACIENTE_REQUERIDO`, `DIRECCION_ENTREGA_REQUERIDA`, `NUMERO_ID_REQUERIDO`, `CANTIDAD_INVALIDA` |
| POST | `/api/ordenes/{id}/items/{itemId}/preparar` | admin, cocina | `OrdenDto` | 400 `ORDEN_NO_ENCONTRADA`, `ITEM_ORDEN_NO_ENCONTRADO`, `CANTIDAD_INVALIDA`; 409 `CANTIDAD_EXCEDE_REQUERIDA` |
| POST | `/api/ordenes/{id}/cancelar` | admin, cocina | `OrdenDto` | 400 `ORDEN_NO_ENCONTRADA`, `MOTIVO_CANCELACION_REQUERIDO`; 409 `ORDEN_YA_COMPLETADA` |
| POST | `/api/paquetes` | admin, cocina | `PaqueteDto` | 400 `ID_INVALIDO`, `NOMBRE_PACIENTE_REQUERIDO`, `DIRECCION_ENTREGA_REQUERIDA`, `NUMERO_ID_REQUERIDO` |
| GET | `/api/paquetes/{id}` | admin, cocina, repartidor | `PaqueteDto` | 400 `PAQUETE_NO_ENCONTRADO` |
| POST | `/api/paquetes/{id}/porciones` | admin, cocina | `PaqueteDto` | 400 `PAQUETE_NO_ENCONTRADO`, `ID_INVALIDO`, `CANTIDAD_INVALIDA`; 409 `PAQUETE_NO_EN_PREPARACION` |
| POST | `/api/paquetes/{id}/porciones/{porcionId}/envasar` | admin, cocina | `PaqueteDto` | 400 `PAQUETE_NO_ENCONTRADO`, `PORCION_NO_ENCONTRADA`; 409 `PORCION_YA_ENVASADA` |
| POST | `/api/paquetes/{id}/entregar` | admin, cocina | `PaqueteDto` | 400 `PAQUETE_NO_ENCONTRADO`; 409 `PORCIONES_SIN_ENVASAR`, `RECETAS_PENDIENTES`, `DIRECCION_PENDIENTE`, `DATOS_PACIENTE_PENDIENTES`, `PAQUETE_NO_LISTO`, `CONTRATO_PENDIENTE` |
| GET | `/api/integracion/eventos-recibidos?cantidad=` | admin | `{ messageId, routingKey, recibidoEn, payload }[]` (por defecto 20, de 1 a 200) | 400 `CANTIDAD_DE_EVENTOS_INVALIDA` |
| GET | `/health` | público | ver abajo | 503 si falla un componente |

**`/health` (H2).** Responde `{ "estado": "DISPONIBLE", "componentes": [{ "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" }] }` (`NO_DISPONIBLE` en lo que falla, 503), sin descripciones ni excepciones. La base: conexión real + `SELECT 1` con timeout de 3 s, sin la estrategia de reintentos del DbContext. El broker: conexión abierta; con `RabbitMq:Habilitado=false` se informa como «no configurado» y no hace fallar el health.

Otros: `UseStatusCodePages` da cuerpo `{codigo, mensaje}` a 401/403/404/405/413/415. Swagger y SwaggerUI siempre habilitados. `MsProduccionAlimentos.Api.http` trae peticiones de ejemplo.

## 12. Flujos principales

### 12.1 Corte D-1 (consumo de `entregas_del_dia.confirmadas`)

```mermaid
sequenceDiagram
    participant Cat as ms-catering
    participant MQ as RabbitMQ
    participant Cons as ConsumidorEventosIntegracion
    participant Proc as ProcesadorEventosIntegracion
    participant H as EntregasDelDiaConfirmadasManejador
    participant DB as SQL Server
    Cat->>MQ: entregas_del_dia.confirmadas (outbox de catering)
    MQ->>Cons: mensaje (messageId)
    Cons->>Proc: ProcesarAsync
    Proc->>DB: ¿EventosProcesados contiene messageId?
    alt ya procesado
        Proc-->>Cons: Confirmar (ack)
    else nuevo
        Proc->>H: ManejarAsync(payload)
        H->>DB: ¿ya existe orden CORTE de la fecha?
        H->>DB: réplicas de paciente y de plan (lectura)
        H-->>Proc: orden + paquetes + réplica en el change tracker
        Proc->>DB: SaveChanges (efecto + fila de inbox, una transacción)
        Proc-->>Cons: Confirmar (ack)
    end
```

### 12.2 Entregar un paquete a logística

```mermaid
sequenceDiagram
    participant C as Cocina
    participant API as PaquetesController
    participant H as EntregarALogisticaCommandHandler
    participant R as Réplica (PacienteCatering, DireccionEntregaDia)
    participant DB as SQL Server
    participant Rel as ProcesadorOutbox (cada 3 s)
    participant MQ as RabbitMQ
    C->>API: POST /api/paquetes/{id}/entregar
    API->>H: EntregarALogisticaCommand
    H->>R: completa nombre/CI y dirección pendientes si la réplica ya los tiene
    H->>H: paquete.MarcarListo() y EntregarALogistica()
    H->>R: contrato (si no hay: 409 CONTRATO_PENDIENTE)
    H->>DB: SaveChanges (estado del paquete + fila de OutboxMessages)
    API-->>C: 200 PaqueteDto
    Rel->>DB: hasta 20 pendientes con UPDLOCK, READPAST (una transacción)
    Rel->>MQ: paquetes.listos (publisher confirms, messageId = Id de la fila)
    Rel->>DB: marca ProcesadoEn (o Intentos/UltimoError; FallidoEn al décimo) y commit
```

### 12.3 Cancelar una orden

`POST /api/ordenes/{id}/cancelar` → `OrdenProduccion.Cancelar(motivo)` agrega `OrdenCancelada` → el handler lo traduce y lo encola (`orden.cancelada`) → `SaveChanges` guarda orden y outbox juntos → el relay lo publica. Cancelar la orden **no** cancela sus paquetes.

## 13. Catálogo de errores

Todo error responde `{ "codigo": "...", "mensaje": "..." }`. Los genéricos son los del catálogo común D2.1 (`CLAUDE.md`) y viven en `Api/Middleware/ErroresGenericos.cs`; nunca llevan el texto de una excepción. `ExceptionHandlingMiddleware` es el único lugar donde una excepción se vuelve HTTP: `DomainException` Validación ⇒ 400, Conflicto ⇒ 409, NoEncontrado ⇒ **400** (D2); `ArgumentException`/`FormatException` ⇒ 400 `VALOR_INVALIDO`; `DbUpdateConcurrencyException` ⇒ 409; índice único o FK ⇒ 409 `CONFLICTO_DE_DATOS`; truncamiento o desbordamiento ⇒ 400 `DATO_FUERA_DE_RANGO`; base o broker inalcanzable ⇒ 503; el resto ⇒ 500 `ERROR_INTERNO`.

**Propios** (`Domain/Errores/ErroresProduccion.cs`):

| Código | HTTP | Caso |
|---|---|---|
| `LOTE_PRODUCCION_REQUERIDO` | 400 | Lote vacío |
| `MOTIVO_CANCELACION_REQUERIDO` | 400 | Cancelar sin motivo |
| `CANTIDAD_INVALIDA` | 400 | Cantidad ≤ 0 en ítem, porción o preparado |
| `NOMBRE_PACIENTE_REQUERIDO` | 400 | Etiqueta sin nombre |
| `DIRECCION_ENTREGA_REQUERIDA` | 400 | Etiqueta sin dirección |
| `NUMERO_ID_REQUERIDO` | 400 | Etiqueta sin número de identificación |
| `PEDIDOS_REQUERIDOS` | 400 | `desde-pedidos` sin pedidos |
| `ELEMENTO_REQUERIDO` | 400 | Elemento `null` en `items`, `pedidos` o `recetas` |
| `CANTIDAD_DE_EVENTOS_INVALIDA` | 400 | `cantidad` fuera de 1..200 (controlador de integración) |
| `ORDEN_NO_ENCONTRADA`, `ITEM_ORDEN_NO_ENCONTRADO`, `PAQUETE_NO_ENCONTRADO`, `PORCION_NO_ENCONTRADA` | 400 | Id bien formado que no existe |
| `ORDEN_NO_PENDIENTE` | 409 | Agregar ítems a una orden que no está `Pendiente` |
| `ORDEN_CON_ITEMS_INCOMPLETOS` | 409 | Completar con ítems pendientes |
| `ORDEN_YA_COMPLETADA` | 409 | Cancelar una orden completada |
| `CANTIDAD_EXCEDE_REQUERIDA` | 409 | Preparar más de lo requerido |
| `PAQUETE_NO_EN_PREPARACION` | 409 | Agregar porciones fuera de `EnPreparacion`/`PendienteRecetas` |
| `PORCIONES_SIN_ENVASAR` | 409 | Listo con porciones sin envasar |
| `RECETAS_PENDIENTES` | 409 | Listo con el paquete `PendienteRecetas` |
| `PAQUETE_NO_LISTO` | 409 | Entregar un paquete que no está `Listo` |
| `DIRECCION_PENDIENTE` | 409 | Entregar sin dirección |
| `DATOS_PACIENTE_PENDIENTES` | 409 | Entregar sin nombre o CI |
| `CONTRATO_PENDIENTE` | 409 | Entregar sin contrato en la réplica |
| `PORCION_YA_ENVASADA` | 409 | Envasar dos veces |

**Genéricos que este servicio emite:** `ID_INVALIDO` (id mal formado o vacío, también desde el dominio), `SOLICITUD_INVALIDA`, `VALOR_INVALIDO`, `DATO_FUERA_DE_RANGO`, `NO_AUTENTICADO` (401), `ACCESO_DENEGADO` (403), `RECURSO_NO_ENCONTRADO` (404, solo path inexistente), `METODO_NO_PERMITIDO` (405), `SOLICITUD_DEMASIADO_GRANDE` (413), `TIPO_DE_CONTENIDO_NO_SOPORTADO` (415), `CONFLICTO_DE_DATOS`, `CONFLICTO_DE_CONCURRENCIA` (409), `SERVICIO_NO_DISPONIBLE` (503), `ERROR_INTERNO` (500). No se usa 422.

## 14. Persistencia

SQL Server vía EF Core 8 (`NurTricenterDbContext`, reintentos de conexión: 10 intentos, máx. 5 s). Las migraciones se aplican al arrancar (`Database.Migrate()` en `Program.cs`).

| Tabla | Clave | Contenido |
|---|---|---|
| `OrdenesProd` | `Id` | Fecha, `Estado` (texto, 30), `LoteProduccion` (100), `EncargadoCocinaId` (nulo en el corte), `Origen` (`MANUAL`/`CORTE`, 10, por defecto `MANUAL`). Índice único filtrado `UX_OrdenesProd_Fecha_Corte` sobre `Fecha` donde `Origen = 'CORTE'` |
| `OrdenItems` | `Id`, FK `OrdenProduccionId` | Receta, cantidades requerida y preparada |
| `Paquetes` | `Id` | `PacienteId`, `OrdenId` (sin FK), `Fecha`, `Estado` (texto, 30), `Etiqueta_NombrePaciente` (200), `Etiqueta_DireccionEntrega` (300), `Etiqueta_NumeroId` (50), los tres nulos si están pendientes |
| `Porciones` | `Id`, FK `PaqueteId` | Receta, `Cantidad` decimal(10,2), `EstaEnvasada` |
| `OutboxMessages` | `Id` | `Tipo`, `RoutingKey`, `Payload`, `OcurridoEn`, `ProcesadoEn`, `Intentos` (`DEFAULT 0`), `UltimoError` (500), `FallidoEn` (índice en `(ProcesadoEn, FallidoEn, OcurridoEn)`), `CorrelationId` (64, nulo solo en filas anteriores a la columna; H3) |
| `EventosProcesados` (inbox) | `MessageId` (100) | `RoutingKey`, `Payload`, `RecibidoEn` |
| `PacientesCatering` | `PacienteId` | Réplica: contrato, nombre, CI, dirección por defecto |
| `DireccionesEntregaDia` | (`PacienteId`, `Fecha`) | Réplica: dirección del día |
| `PlanesReplica` | `PlanId` | Réplica del plan (índice por `PacienteId`) |
| `DiasPlanReplica` | `Id`, FK `PlanId` (cascada) | Número de día, fecha opcional (índice `PlanId`+`Fecha`) |
| `RecetasDiaPlanReplica` | `Id`, FK `DiaId` (cascada) | Tipo de comida, receta, nombre, `Cantidad` decimal(10,2), unidad |

**Fechas de auditoría (D7, D8).** `OrdenProduccion`, `ItemOrden`, `Paquete` y `Porcion` tienen `FechaCreacion` y `FechaModificacion` como propiedades sombra `datetimeoffset` (`Persistence/Auditoria.cs`). Las fija `NurTricenterDbContext.SaveChanges*` con el `TimeProvider` inyectado, convertido a `America/La_Paz`; nunca el handler. Un cambio en un ítem, una porción o la etiqueta marca también la modificación de su raíz. Los DTO las devuelven en UTC-4 (`-04:00`). Las réplicas, el outbox y el inbox no llevan estas fechas (guardan `OcurridoEn`/`RecibidoEn` en UTC).

**Migraciones** (`Infrastructure/Migrations/`):

| Migración | Qué hace |
|---|---|
| `20260707020514_InitialCreate` | `OrdenesProd`, `Paquetes`, `OrdenItems`, `Porciones` |
| `20261023223000_AddOutboxMessages` | `OutboxMessages` |
| `20261029030209_IntegracionModulo5` | Inbox y réplica de catering (`EventosProcesados`, `PacientesCatering`, `DireccionesEntregaDia`) |
| `20261112115744_FechasAuditoria` | `FechaCreacion`/`FechaModificacion` en las cuatro tablas, rellenando las filas existentes con `SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')` |
| `20261112120503_CorteD1YReplicaPlanes` | `OrdenesProd.Origen`, `EncargadoCocinaId` y los tres campos de la etiqueta admiten `null`, índice `UX_OrdenesProd_Fecha_Corte`, tablas de la réplica del plan |
| `20261212193425_OutboxTopeDeIntentos` | Columnas `Intentos`, `UltimoError` y `FallidoEn` de `OutboxMessages`; el índice pasa a `(ProcesadoEn, FallidoEn, OcurridoEn)` |
| `20261212225511_AgregarCorrelationIdAlOutbox` | Columna nullable `CorrelationId` (`nvarchar(64)`) de `OutboxMessages` (H3); las filas existentes quedan en `NULL` |

**Concurrencia.** No hay token de concurrencia optimista (`rowversion`) en los agregados. Una `DbUpdateConcurrencyException` se traduce a 409 `CONFLICTO_DE_CONCURRENCIA`, pero el modelo no la produce por sí mismo salvo que el proveedor la lance.

## 15. Plan de pruebas

| Capa | Proyecto | Qué cubre |
|---|---|---|
| Unitarias | `MsProduccionAlimentos.Tests` | Dominio (agregados, `Etiqueta`, ids vacíos, corte), handlers de Application con dobles, arquitectura de capas (`CapasTests`) |
| Integración | `MsProduccionAlimentos.IntegrationTests` | API real con `WebApplicationFactory` y SQL Server 2022 en Testcontainers: respuestas 200, errores, roles, health, auditoría, corte D-1 con inbox (`CorteIntegrationTests`), outbox de `orden.cancelada` (`OutboxIntegrationTests`) y su relay (`OutboxRelayIntegrationTests`: tope de intentos, broker caído, dos relays concurrentes y `correlation_id` publicado), correlation id H3 (`Correlacion/`: cabecera HTTP, fila del outbox, herencia en el consumo y `ContextoDeCorrelacion`), mantenedor del registro en Consul con un agente falso (`ServiceDiscovery/MantenedorDeRegistroTests`) y arranque sin `Jwt:Secret` (`Seguridad/SecretoJwtTests`) |
| Contrato | `MsProduccionAlimentos.ContractTests` | `EventosConsumidosContractTests`: tests xUnit (sin Pact) que pasan a cada manejador el payload con la forma que publica el productor, al menos uno por evento consumido con efecto. `EventosPublicadosContractTests`: serializa `paquetes.listos` y `orden.cancelada` con `JsonEventos.Opciones`, como el outbox, y compara los campos con el catálogo de eventos §5 y el payload que documenta logística |

Cómo correrlas (desde la raíz del repositorio):

```
dotnet test MsProduccionAlimentos.Tests              # unitarias
dotnet test MsProduccionAlimentos.IntegrationTests   # necesita Docker (Testcontainers)
dotnet test MsProduccionAlimentos.ContractTests      # contrato de los eventos consumidos y publicados
```

- Stack: xUnit, Moq, Testcontainers.MsSql 4.15.0, `Microsoft.AspNetCore.Mvc.Testing`. Sin FluentAssertions. `MsProduccionAlimentos.ContractTests.csproj` referencia PactNet 5.0.0, pero ningún test lo usa (§19, punto 11).
- La integración usa una base real (nunca en memoria ni SQLite). El `TimeProvider` se reemplaza por un reloj fijo (`RelojFijo`) y `RabbitMq:Habilitado=false`; el consumo se prueba llamando a `ProcesadorEventosIntegracion` directamente, sin broker.
- Pact: no hay. Sin HTTP síncrono entre servicios (A4).
- Regla de cobertura: K4 (un test por invariante, un test de contrato por evento consumido o publicado, outbox e inbox con integración). Los tres proyectos referencian `coverlet.collector` sin umbral de cobertura configurado.

## 16. Trazabilidad

| Regla | Código | Test |
|---|---|---|
| Corte D-1 genera orden y paquetes | `EntregasDelDiaConfirmadasManejador.cs` | `Corte_ConPlanReplicado_GeneraOrdenCorteConItemsYPorcionesDelPlan` (integración), `EntregasDelDiaConfirmadas_PayloadDeCatering_GeneraOrdenDeCorte` (contrato), `CorteHandlersTests.cs` |
| Corte sin recetas ⇒ `PendienteRecetas` | `Paquete.ArmarPendienteRecetas`, `MarcarListo` | `ArmarPendienteRecetas_CreaPaqueteSinPorcionesEnEstadoPendienteRecetas`, `MarcarListo_PaquetePendienteRecetas_LanzaRecetasPendientes`, `AgregarPorcion_PaquetePendienteRecetasDelCorte_Retorna200YQuedaEnPreparacion` |
| Dirección o datos pendientes | `Etiqueta.cs`, `Paquete.EntregarALogistica`, `DireccionEntregaCambiadaManejador.cs` | `CorteDomainTests.cs`, `DireccionCambiada_PaqueteConDireccionPendiente_LaResuelve` |
| Un corte por fecha | `NurTricenterDbContext` (índice), `ProcesadorEventosIntegracion.EsCorteDuplicado` | `Corte_MismoMensajeReentregado_NoDuplicaLaOrden`, `Corte_OtroMensajeDeLaMismaFecha_NoDuplicaLaOrdenYSeConfirma`, `IndiceUnico_DosOrdenesDeCorteMismaFecha_LoRechazaConSuNombre` |
| D6 — contrato real en `paquetes.listos` | `EntregarALogisticaCommandHandler.cs` | `Handle_SinContratoEnLaReplica_LanzaContratoPendienteYNoPublica`, `Handle_PaqueteListoConContratoEnLaReplica_PublicaPaquetesListosConEseContrato` |
| Saga de contratación — `contrato.anulado` | `ContratoAnuladoManejador.cs` | `ContratoAnulado_ConReplicaDelContrato_BorraContratoYDatosDelContrato`, `ContratoAnulado_DeOtroContrato_NoCambiaLaReplica`, `ContratoAnulado_PayloadDeContratos_BorraLaReplicaDelContrato` |
| Réplica del plan, foto completa | `PlanNutricionalActualizadoManejador.cs`, `ReplicaPlanesStore.cs` | `PlanActualizado_DosVeces_ReemplazaLaFotoCompleta` |
| M7 — decimal sin separador de miles | `PayloadJson.Decimal` | `PlanNutricionalActualizado_CantidadConSeparadorDeMiles_IncumpleElContrato` |
| M3 — contrato violado a la DLQ | `ProcesadorEventosIntegracion.cs` | `Corte_SinEntregas_VaALaDlqSinEfecto`, `Corte_FechaIlegible_VaALaDlqSinEfecto` |
| M4 — outbox | `EfOutboxWriter.cs`, `CancelarOrdenCommandHandler.cs`, `EntregarALogisticaCommandHandler.cs` | `CancelarOrdenCommandHandlerTests.cs`, `EntregarALogisticaCommandHandlerTests.cs` (encolan en el outbox); `OutboxIntegrationTests.cs` (integración contra SQL Server: `CancelarOrden_GuardaLaOrdenCanceladaYUnaFilaPendienteDeOrdenCanceladaEnElOutbox`, `CancelarOrden_SinMotivo_Retorna400YNoEscribeEnElOutbox`); `OutboxRelayIntegrationTests.cs` (el ciclo de `ProcesadorOutbox` con un publicador falso). No hay test que publique a un broker real: el relay en segundo plano queda apagado en los tests |
| H3 — correlation id | `ContextoDeCorrelacion.cs`, `CorrelacionMiddleware.cs`, `EfOutboxWriter.cs`, `ProcesadorOutbox.cs`, `RabbitMqEventPublisher.cs`, `ProcesadorEventosIntegracion.cs` | `CorrelacionHttpIntegrationTests.cs` (eco, generado, inválido reemplazado, 401 con cabecera), `CorrelacionOutboxIntegrationTests.cs` (fila con el id del contexto o uno nuevo, `orden.cancelada` con el id de la petición, evento emitido al consumir hereda `correlation_id` o `message_id`), `OutboxRelayIntegrationTests.cs` (`FilaConCorrelationId_SePublicaConEseCorrelationId`, `FilaSinCorrelationId_SePublicaConElIdDeLaFila`), `ContextoDeCorrelacionTests.cs` |
| M5 — inbox atómico | `ProcesadorEventosIntegracion.cs` | `Corte_MismoMensajeReentregado_NoDuplicaLaOrden` |
| A2 — capas | `Infrastructure/Queries/` | `CapasTests.cs` |
| A5 — 200 con recurso | Controladores | `RespuestasIntegrationTests.cs` |
| D2, D2.1 — errores y sin 500 | `ExceptionHandlingMiddleware.cs`, `ErroresGenericos.cs` | `ErroresHttpIntegrationTests.cs`, `MiddlewareDeErroresTests.cs` |
| S3/S8 — roles y varios `rol` ⇒ 403 | `Roles.cs`, `Program.cs` | `RolesIntegrationTests.cs` (`ListarOrdenes_TokenConVariosRoles_Retorna403`, `ObtenerPaquete_RolRepartidor_Retorna200`) |
| H2 — `/health` | `Salud/*`, `RespuestaSalud.cs` | `HealthIntegrationTests.cs` |
| D7, D8 — auditoría en `-04:00` | `Auditoria.cs`, `ZonaNegocio.cs` | `FechasAuditoriaIntegrationTests.cs` |
| H1 (R-1) — registro en Consul que se rehace | `MantenedorDeRegistro.cs`, `ServiceRegistration.cs` | `MantenedorDeRegistroTests.cs` (`Si_Consul_pierde_el_registro_la_instancia_se_vuelve_a_registrar`, `Si_el_registro_sigue_vigente_no_se_vuelve_a_registrar`, `Consul_caido_mas_de_30_intentos_no_detiene_el_registro`) |
| S6 (R-8) — sin secreto no arranca | `Program.cs` | `SecretoJwtTests.cs` (`Sin_Jwt_Secret_el_servicio_no_arranca`) |
| S6 (R-8) — sin credenciales de RabbitMQ no arranca | `Program.cs` | `CredencialesRabbitMqTests.cs` (`Sin_credenciales_de_RabbitMq_el_servicio_no_arranca`) |

## 17. Guía de ejecución

**Variables (se leen con `__` como separador):**

| Variable | Para qué | Valor por defecto (compose) |
|---|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server | Obligatoria, sin valor por defecto (S6): `Server=produccion_db,1433;Database=NurTricenterProduccion;User Id=sa;Password=…` |
| `RabbitMq__HostName`, `__Port`, `__UserName`, `__Password` | Broker | `rabbitmq`, 5672, `RABBITMQ_USER`/`RABBITMQ_PASSWORD` del `.env` (obligatorias en el compose) |
| `RabbitMq__Exchange`, `RabbitMq__Cola` | Topología | `nurtricenter.events`, `ms-produccion.eventos` |
| `RabbitMq__Habilitado` | `false` apaga relay y consumidor (tests) | `true` |
| `Jwt__Secret`, `Jwt__Issuer`, `Jwt__Audience` | Validación del JWT del gateway | `JWT_SECRET`, `JWT_ISSUER=nurtricenter-gateway`, `JWT_AUDIENCE=nurtricenter-api` |
| `ServiceDiscovery__ServiceDiscoveryAddress`, `__Host`, `__Port`, `__ServiceId` | Consul | `http://consul:8500`, vacío (IP del contenedor), 8080, `produccion` |
| `ServiceDiscovery__ReRegistroSegundos` | Cada cuánto el mantenedor comprueba el registro (R-1) | 10 (valor del código; no está en `appsettings.json` ni en el compose) |

Falta `Jwt:Secret` ⇒ el servicio no arranca. Sin `ServiceDiscovery:Port` o `ServiceId`, el servicio arranca sin registrarse en Consul (lo avisa en el log). Con `RabbitMq:Habilitado=true`, falta `RabbitMq:UserName` o `Password` ⇒ el servicio tampoco arranca (S6, R-8; `CredencialesRabbitMqTests`). `appsettings.Development.json` trae `guest`/`guest` para `dotnet run`.

**Con Docker.** Primero la infraestructura común que levanta el repositorio ms-api-gateway (Consul, RabbitMQ, gateway y la red `nurtricenter_net`); después, desde la raíz de este repositorio:

```
docker compose up -d --build
```

`docker-compose.yml` levanta `produccion_db` (SQL Server 2022, puerto host 1434, volumen `produccion_sqlserver_data`) y `produccion_api` (puerto 5234). El sistema completo sale del `docker-compose.sistema.yml` del gateway.

**Local.** `dotnet run --project MsProduccionAlimentos.Api` (perfil `http://localhost:5234`, entorno `Development`). `appsettings.json` apunta a RabbitMQ y Consul en `localhost`; `appsettings.Development.json` trae el `Jwt:Secret` y `guest`/`guest` de desarrollo. Ningún `appsettings*.json` trae la cadena de conexión (S6): `ConnectionStrings__DefaultConnection` es obligatoria (base del compose en el host, puerto 1434, con `PRODUCCION_DB_PASSWORD` del `.env`; ver `README.md`) y sin ella el servicio no arranca (`CadenaDeConexionTests`). Las migraciones se aplican solas al arrancar; para generarlas: `dotnet ef migrations add <Nombre> -p MsProduccionAlimentos.Infrastructure -s MsProduccionAlimentos.Api`.

**Tokens.** El servicio no emite tokens: `POST /auth/login` del gateway. La prueba end-to-end del sistema (`pruebas/flujo-e2e.ps1`) y la colección Postman `NUR-TRICENTER-Defensa` viven en el repositorio de sistema `nurtricenter-sistema-mod-6`.

## 18. Decisiones de diseño

| Decisión | Motivo |
|---|---|
| Consultas en `Infrastructure/Queries/`, solo el record en Application | Application no usa el ORM (A2); `CapasTests` lo vigila |
| Un único `SaveChanges` para orden, paquetes, réplica e inbox en el corte | El inbox exige que el efecto sea atómico (M5); excepción justificada a «un agregado por transacción», igual que `desde-pedidos` |
| Nunca inventar un dato faltante: `Etiqueta` con `null`, `EncargadoCocinaId` nulo, 409 `CONTRATO_PENDIENTE` | D6; logística rechaza `Guid.Empty` |
| La comida se produce aunque falte la dirección o el nombre; solo se frena la **entrega** | El paciente no pierde producción por un dato tardío |
| Cocina carga a mano las recetas de un paquete `PendienteRecetas` y la orden no cambia | Decisión del usuario |
| La réplica del plan se reemplaza completa en cada evento y no reescribe órdenes ya generadas | Event-carried state transfer; evita reconciliar diferencias |
| `EntregarALogistica` completa nombre, CI y dirección desde la réplica antes de validar | Un `servicio.contratado` o `direccion_entrega.cambiada` tardío no obliga a repetir el corte |
| `entregar` marca el paquete listo en la misma llamada | Un solo paso de cocina; `Listo` no queda como estado estable por HTTP |
| Orden manual y orden de corte conviven en la misma fecha; el índice único solo cubre `CORTE` | Filtro `[Origen] = 'CORTE'` |
| Un token con varios `rol` no tiene ninguno | Igual que el gateway (S8) |
| Relay con lote de 20 y corte del lote ante el primer fallo | Conserva el orden de publicación |
| Sin reacción a `contrato.cancelado` ni a `calendario.cancelado` (este último solo bitácora) | R-5: catering cancela desde hoy + 2 días, así que el corte D-1 de esas fechas todavía no ocurrió y no hay orden ni paquete que anular (catálogo de eventos §5) |

## 19. Desviaciones conocidas

Solo las vigentes.

| # | Desviación | Estado |
|---|---|---|
| 1 | **Coordenadas por defecto** `(-17.7833, -63.1821)` en `paquetes.listos` cuando la réplica no trae latitud y longitud (excepción documentada de D6). | Aceptada (decisión del usuario) hasta que catering geolocalice |
| 2 | **Zona y ciudad por defecto** en `paquetes.listos`: `"Sin zona"` cuando la entrega no trae zona y la ciudad fija `"Santa Cruz de la Sierra"`, como constantes de `EntregarALogisticaCommandHandler` (excepción documentada de D6 y K2). | Aceptada (decisión del usuario), con la misma vigencia que la fila 1 |
| 3 | **`OrdenProduccion.Completar()` no tiene comando ni endpoint**, y `EstadoOrden.EnPreparacion` no se asigna nunca: una orden solo pasa de `Pendiente` a `Cancelada` por HTTP. | Abierta; el dominio y su test existen. Falta decidir quién completa la orden (no es una contradicción entre documentos: es una brecha del flujo) |
| 4 | **`Cancelar` no tiene guarda de estado `Cancelada`**: cancelar dos veces publica dos `orden.cancelada`. `MarcarItemPreparado` tampoco valida el estado de la orden. | Observado en el código; sin test que lo fije |
| 5 | **Cancelar una orden no cancela sus paquetes**: siguen pudiéndose envasar y entregar a logística. | Abierta |
| 6 | **D7:** `ZonaNegocio.Hoy(TimeProvider)` existe pero ninguna lógica lo usa (el servicio no calcula «hoy»). La fecha de `OrdenCancelada` sale del reloj inyectable. | Abierta, impacto bajo |
| 7 | **Sin control de concurrencia optimista** en los agregados (§14). | Abierta |
| 8 | **`Paquete.OrdenId` sin FK** y `POST /api/paquetes` no comprueba que la orden exista. | Abierta |
| 9 | **`GET /api/ordenes` devuelve todas las órdenes** sin paginación. | Abierta |
| 10 | **K3 — dependencia muerta:** `MsProduccionAlimentos.ContractTests.csproj` referencia `PactNet` 5.0.0 y ningún test lo usa. | Abierta |

## 20. Fuera de alcance

- Emitir tokens (lo hace el gateway) y autorización por pertenencia del paciente (S4): ningún endpoint es de paciente.
- Producción de recetas o planes: viven en BC2; aquí solo hay réplica.
- Calendario, direcciones maestras y geolocalización: BC4.
- Contratos y facturación: BC3.
- Rutas, repartidores y evidencias de entrega: BC6.
- Inventario de ingredientes, costos y trazabilidad de lotes: el caso de estudio y este servicio no los modelan.
- Reacción a `contrato.cancelado` y `calendario.cancelado` (§18, R-5).

## 21. Integración del Módulo 5

| Tema | Cómo lo cumple el servicio | Regla |
|---|---|---|
| Topología RabbitMQ | Exchange topic durable `nurtricenter.events`; cola durable `ms-produccion.eventos`, enlazada a las routing keys de los manejadores registrados (10); `prefetch` 10 | M1 |
| DLX y DLQ | Exchange directo `nurtricenter.events.dlx`; cola `ms-produccion.eventos.dlq` enlazada con la routing key `ms-produccion.eventos`; la cola principal declara `x-dead-letter-exchange` y `x-dead-letter-routing-key` | M2 |
| Reintento y DLQ | Un fallo no clasificado se reintenta **una vez** (`BasicNack` con reencolado, tras 1 s); si ya era una reentrega, va a la DLQ. `JsonException`, `FormatException`, `ArgumentException`, `DomainException` y un mensaje sin manejador van directo a la DLQ (`BasicReject` sin reencolar) | M3 |
| Outbox | `EfOutboxWriter` agrega la fila al mismo `DbContext` que el agregado; se guarda en el mismo `SaveChanges`. `OutboxPublisherBackgroundService` ejecuta cada 3 s un ciclo de `ProcesadorOutbox`: dentro de la estrategia de ejecución de EF (hay `EnableRetryOnFailure`) abre una transacción, toma hasta 20 pendientes (`ProcesadoEn` y `FallidoEn` nulos) por `OcurridoEn` con `UPDLOCK, READPAST, ROWLOCK` (con varias réplicas cada fila la publica una sola), publica con publisher confirms (`WaitForConfirmsOrDie`, 5 s) y marca `ProcesadoEn`. Con el broker caído (`AsegurarConexion`) no cuenta intentos; si una fila falla con el broker disponible suma un intento y corta el lote; al décimo marca `FallidoEn` y sigue con la siguiente. `message_id` es el `Id` de la fila y `correlation_id` es `CorrelationId` de la fila (si es nulo, el `Id`) | M4, H3 |
| Inbox | `EventosProcesados` por `MessageId` (propiedad AMQP o, si falta, SHA-256 de routing key + cuerpo); el efecto y la fila del inbox se guardan en un solo `SaveChanges`; además los manejadores son idempotentes | M5, M6 |
| Estilo de serialización | Publica camelCase; consume snake_case y camelCase | M7 |
| Eventos sin consumidor | `orden.cancelada` es informativo; los cuatro eventos de bitácora son solo log aquí | M8 |
| Reconexión | El consumidor reintenta cada 5 s si el broker cae; el publicador descarta el canal roto y reconecta en el siguiente intento | — |
| JWT | El servicio revalida el token del gateway (`Jwt:Secret`, `Issuer`, `Audience`, 30 s de tolerancia, `RoleClaimType = rol`); `FallbackPolicy` autenticada; roles por endpoint | S2, S3, S6, S8 |
| Consul | `ServiceRegistration` se registra al arrancar con nombre `produccion`, health check HTTP a `/health` cada 5 s (espera de 3 s; R-12) y baja tras 1 min crítico; cada `ServiceDiscovery:ReRegistroSegundos` (10) comprueba el registro y lo rehace si Consul lo perdió (R-1, `MantenedorDeRegistro`); se da de baja al apagar | H1 |
| `/health` | Base de datos y broker; 503 si alguno falla | H2 |
| Correlation id | `CorrelacionMiddleware` (primero del pipeline) acepta `X-Correlation-Id` si cumple `^[A-Za-z0-9._-]{1,64}$` o genera un GUID `N`; nunca rechaza y lo devuelve en toda respuesta, también en las de error. `ContextoDeCorrelacion` (`AsyncLocal`) lo lleva hasta `EfOutboxWriter`, que lo guarda en `OutboxMessages.CorrelationId` (sin contexto, uno nuevo); el relay lo publica como propiedad AMQP `correlation_id`. Al consumir, `ProcesadorEventosIntegracion` usa el `correlation_id` del mensaje (si falta o no es válido, su `message_id`) como contexto de manejador, inbox y outbox. No hay jobs programados. Logs: scope `CorrelationId` en la petición y en el mensaje, con `Logging:Console:FormatterName = simple` y `Logging:Console:FormatterOptions:IncludeScopes = true` | H3 |
| Reloj y zona | `TimeProvider` inyectable; `ZonaNegocio` convierte a `America/La_Paz` (con respaldo de UTC-4 fijo si no hay base IANA); las fechas de auditoría salen con `-04:00`. No hay lógica que lea «hoy» (§19, punto 6) | D7, D8 |
| Errores y respuestas | `{codigo, mensaje}`, 200 con recurso, 400 para no encontrado, camelCase | D2, D2.1, A5 |
| Datos faltantes | Nunca `Guid.Empty` ni un texto inventado: dato pendiente o 409. Excepción vigente: coordenadas, zona `"Sin zona"` y ciudad `"Santa Cruz de la Sierra"` por defecto en `paquetes.listos`, hasta que catering geolocalice (§19, puntos 1 y 2) | D6, K2 |
