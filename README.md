# MsProduccionAlimentos.Api

Microservicio de Producción de Alimentos — parte del proyecto **NurTricenter** (Diplomado de Arquitectura de Microservicios).

Responsable de: órdenes de producción, paquetes, porciones, y consumo del evento `PacienteRegistrado` publicado por el microservicio de Pacientes. También publica el evento `OrdenCancelada` (vía RabbitMQ, con patrón Transactional Outbox) para que lo consuma el microservicio de Pacientes.

## Tecnología

.NET 8, ASP.NET Core (Minimal Hosting), MediatR (CQRS), Entity Framework Core, JWT (autenticación/autorización por roles), RabbitMQ (mensajería), Consul (Service Discovery).

## Cómo correrlo con Docker

```
docker build -t ms-produccion-alimentos .
docker run -p 5234:8080 ms-produccion-alimentos
```

Requiere variables de entorno para conectarse a SQL Server, RabbitMQ y Consul — ver `appsettings.json` para los nombres de configuración esperados (`ConnectionStrings:DefaultConnection`, `RabbitMq:*`, `ServiceDiscovery:*`, `Jwt:*`).

## Usuarios de prueba

El servicio no emite tokens. El login es `POST /auth/login` del API Gateway (`ms-api-gateway`, puerto 5000),
con los usuarios demo `admin`, `nutricionista`, `paciente`, `cocina` y `repartidor` (ver el README del gateway).

## Roles por endpoint (S7, REGLAS-MINIMAS S3)

El rol viaja en el claim `rol` del JWT que emite el API Gateway; el servicio vuelve a validar el token.
La política por defecto exige un usuario autenticado, así que un endpoint nuevo nunca queda abierto.

| Endpoint | Roles |
|---|---|
| Todos los de `/api/ordenes` (listar, obtener, generar, `desde-pedidos`, preparar item, cancelar) | admin, cocina |
| `POST /api/paquetes`, `POST /api/paquetes/{id}/porciones`, `.../envasar`, `.../entregar` | admin, cocina |
| `GET /api/paquetes/{id}` | admin, cocina, repartidor |
| `GET /api/integracion/eventos-recibidos` | admin |
| `GET /health` | público (lo consulta Consul) |

Un token con más de un `rol` no tiene ninguno (S8): todo endpoint con roles responde 403, igual que el gateway.

## Respuestas (A5, S27)

Todo éxito es **200 con cuerpo JSON** en camelCase; no hay 201 ni 204. Cada escritura devuelve el recurso
exactamente como lo devuelve su GET:

| Escritura | Cuerpo |
|---|---|
| `POST /api/ordenes`, `POST /api/ordenes/{id}/items/{itemId}/preparar`, `POST /api/ordenes/{id}/cancelar` | `OrdenDto` (`GET /api/ordenes/{id}`) |
| `POST /api/ordenes/desde-pedidos` | `{ "orden": OrdenDto, "paquetes": [PaqueteDto] }` |
| `POST /api/paquetes`, `POST /api/paquetes/{id}/porciones`, `.../porciones/{porcionId}/envasar`, `.../entregar` | `PaqueteDto` (`GET /api/paquetes/{id}`) |

`OrdenDto` trae `items[{ id, recetaId, cantidadRequerida, cantidadPreparada }]` y `PaqueteDto` trae
`porciones[{ id, recetaId, cantidad, estaEnvasada }]`, además de los conteos `totalItems`, `itemsCompletos` y
`totalPorciones`: así el cliente obtiene el `itemId` y el `porcionId` que piden las rutas de preparar y envasar.

## Errores (S19, S27, REGLAS-MINIMAS D2 y D2.1)

Todo error responde `{ "codigo": "...", "mensaje": "..." }` y ninguna entrada realista produce un 500. Los
casos genéricos usan el catálogo común de `REGLAS-MINIMAS.md` §2.2 (`Api/Middleware/ErroresGenericos.cs`),
con el mismo código y mensaje que en los demás servicios. Cada error de negocio tiene un código único.

| HTTP | Códigos |
|---|---|
| 400 | `SOLICITUD_INVALIDA` (JSON o campo ilegible), `ID_INVALIDO` (id mal formado en la ruta o vacío, con el nombre del campo: T30), `VALOR_INVALIDO` (valor que no se pudo interpretar, sin el texto de la excepción), `DATO_FUERA_DE_RANGO` (texto o número que no entra en la columna), `ELEMENTO_REQUERIDO` (elemento `null` en `items`, `pedidos` o `recetas`), `LOTE_PRODUCCION_REQUERIDO`, `MOTIVO_CANCELACION_REQUERIDO`, `CANTIDAD_INVALIDA` (cantidad de un ítem o porción menor o igual a cero), `NOMBRE_PACIENTE_REQUERIDO`, `DIRECCION_ENTREGA_REQUERIDA`, `NUMERO_ID_REQUERIDO`, `PEDIDOS_REQUERIDOS`, `CANTIDAD_DE_EVENTOS_INVALIDA` (`cantidad` fuera de 1..200 en `eventos-recibidos`) |
| 400 | `ORDEN_NO_ENCONTRADA`, `ITEM_ORDEN_NO_ENCONTRADO`, `PAQUETE_NO_ENCONTRADO`, `PORCION_NO_ENCONTRADA` (id bien formado que no existe, S27) |
| 401 | `NO_AUTENTICADO` |
| 403 | `ACCESO_DENEGADO` (rol insuficiente o token con varios roles) |
| 404 | `RECURSO_NO_ENCONTRADO`: solo una ruta que no existe |
| 405 | `METODO_NO_PERMITIDO` |
| 409 | `ORDEN_NO_PENDIENTE`, `ORDEN_CON_ITEMS_INCOMPLETOS`, `ORDEN_YA_COMPLETADA`, `CANTIDAD_EXCEDE_REQUERIDA`, `PAQUETE_NO_EN_PREPARACION`, `PORCIONES_SIN_ENVASAR`, `RECETAS_PENDIENTES`, `PAQUETE_NO_LISTO`, `DIRECCION_PENDIENTE`, `DATOS_PACIENTE_PENDIENTES`, `CONTRATO_PENDIENTE`, `PORCION_YA_ENVASADA`, `CONFLICTO_DE_DATOS` (índice único o FK), `CONFLICTO_DE_CONCURRENCIA` |
| 413 | `SOLICITUD_DEMASIADO_GRANDE` |
| 415 | `TIPO_DE_CONTENIDO_NO_SOPORTADO` |
| 503 | `SERVICIO_NO_DISPONIBLE` (SQL Server sin conexión o RabbitMQ inalcanzable) |
| 500 | `ERROR_INTERNO`, con mensaje fijo, solo para un bug real |

Los códigos de negocio viven en `Domain/Errores/ErroresProduccion.cs`; la traducción a HTTP, en
`Api/Middleware/ExceptionHandlingMiddleware.cs`. Las rutas no tienen restricciones `:guid`: un id mal formado
llega al model binding y responde 400 `ID_INVALIDO`, no 404.

## Salud (S8, REGLAS-MINIMAS H2)

`GET /health` comprueba SQL Server (conexión real y `SELECT 1`, 3 s) y RabbitMQ (conexión abierta) y
responde 200 si ambos están bien o **503** si alguno falla, con el cuerpo común de H2:
`{ "estado": "DISPONIBLE", "componentes": [{ "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" }] }`
(`NO_DISPONIBLE` en lo que falla), sin descripciones ni excepciones. Con
`RabbitMq:Habilitado=false` (tests o ejecución sin broker) RabbitMQ se informa como «no configurado» y no
hace fallar `/health`.

## Fechas de auditoría (S21, S23)

`OrdenProduccion`, `ItemOrden`, `Paquete` y `Porcion` guardan `FechaCreacion` y `FechaModificacion`
(`datetimeoffset`, propiedades sombra) que fija `NurTricenterDbContext.SaveChanges*` con el `TimeProvider`
inyectado, en `America/La_Paz` (UTC-4). Un cambio en un item, una porción o la etiqueta actualiza también la
fecha de modificación de su raíz. `GET /api/ordenes`, `GET /api/ordenes/{id}` y `GET /api/paquetes/{id}`
devuelven `fechaCreacion` y `fechaModificacion` con `-04:00`. Las filas que ya existían se rellenaron en la
migración `FechasAuditoria` con la hora de la base en UTC-4.

## Eventos consumidos (cola `ms-produccion.eventos`)

Inbox idempotente: el efecto del manejador y la fila de `EventosProcesados` se guardan en el mismo
`SaveChanges` (M5). Un payload que viola el contrato va directo a `ms-produccion.eventos.dlq`; un fallo
transitorio se reintenta una vez y después va a la DLQ (M3). Se aceptan snake_case y camelCase (M7).
Un decimal en texto (`cantidad` del plan, `latitud`, `longitud`) se lee en cultura invariante, solo con punto
decimal: un separador de miles (`"1,50"`, `"1,500.00"`) es una violación de contrato y va a la DLQ (T30).

| Routing key | Productor | Efecto |
|---|---|---|
| `entregas_del_dia.confirmadas` | ms-catering (corte D-1) | Genera la orden de producción del día (`Origen = CORTE`) y un paquete por entrega (S11, decisiones abajo) |
| `plan_nutricional.actualizado` | ms-plan-nutricional | Réplica local plan → días → recetas; cada evento reemplaza la foto completa |
| `contrato.anulado` | ms-contratos (saga de catering, S22) | Borra de la réplica `PacientesCatering` el contrato y el nombre y CI que llegaron con él; sin réplica o con otro contrato no hace nada |
| `servicio.contratado` | ms-contratos | Réplica del contrato de catering, nombre y CI del paciente |
| `calendario.creado` | ms-catering | Réplica de la dirección por defecto |
| `direccion_entrega.cambiada` | ms-catering | Dirección del día y resolución de la dirección pendiente de los paquetes de ese día |
| `paciente.registrado`, `dia_sin_entrega.marcado`, `calendario.cancelado`, `calendario.completado` | varios | Solo bitácora (informativos) |

### Decisiones del corte D-1 (plan P5, L31)

- **D2 — Entrega sin recetas.** Sin `plan_nutricional_id`, o sin réplica del día (se busca por
  `fecha_entrega` y, si el plan no trae fechas, por `numero_dia`), la entrega da un paquete
  `PendienteRecetas` sin porciones: nunca se inventan recetas. Las demás aportan una porción por receta
  (con la cantidad del plan) y la orden lleva un item por receta con el total de porciones. Un
  `plan_nutricional.actualizado` posterior no reescribe órdenes ya generadas. Cocina carga las recetas a
  mano con `POST /api/paquetes/{id}/porciones`: la primera porción pasa el paquete a `EnPreparacion` y desde
  ahí sigue el flujo normal (envasar, listo, entregar). La orden no cambia (decisión del usuario, L34).
- **D3 — Dirección o datos pendientes.** Con `direccion_pendiente: true`, o sin nombre/CI en la réplica (un
  calendario sin contrato no trae `servicio.contratado`), el paquete se produce y la etiqueta deja el dato
  en `null` y lo marca (`direccionPendiente`, `datosPacientePendientes` en `GET /api/paquetes/{id}`).
  `POST /api/paquetes/{id}/entregar` responde 409 `DIRECCION_PENDIENTE` o `DATOS_PACIENTE_PENDIENTES` hasta
  que llega `direccion_entrega.cambiada` de ese paciente y fecha, o la réplica ya tiene nombre y CI.
  `DATOS_PACIENTE_PENDIENTES` evita que logística reciba un paquete sin nombre ni CI (regla aprobada por el
  usuario, L34). Un `calendario.creado` con `direccion_pendiente: true` deja la réplica sin dirección: el
  texto «Por definir» nunca se toma como dirección real.
- **D6 — Contrato real en `paquetes.listos`.** El `contratoCateringId` sale de la réplica, que lo llena
  `servicio.contratado`, `calendario.creado` (`contrato_id` de la saga) y `entregas_del_dia.confirmadas`
  (`contrato_id` de cada entrega); un `contrato_id` en `null` no borra el que ya está, y `contrato.anulado`
  sí lo borra. Sin contrato, `POST /api/paquetes/{id}/entregar` responde 409 `CONTRATO_PENDIENTE` y no se
  publica nada: nunca se envía `Guid.Empty`, que logística rechaza por I14 (P7). Las coordenadas por defecto
  siguen como excepción documentada de D6 (LOG-INC-4) hasta que catering geolocalice (decisión del usuario, P7).
- **D4 — Una transacción.** Orden, paquetes, réplica e inbox se guardan juntos en el `SaveChanges` del
  consumidor. Es una excepción justificada a «un agregado por transacción» (D3 de REGLAS-MINIMAS), igual que
  `POST /api/ordenes/desde-pedidos`: el inbox exige que el efecto sea atómico (M5).
- **D5 — Un corte por fecha.** Índice único filtrado `UX_OrdenesProd_Fecha_Corte` sobre `Fecha` donde
  `Origen = 'CORTE'`. Un segundo corte de la misma fecha no hace nada, se registra en log y se confirma; si
  dos llegan a la vez, la violación de ese índice se distingue de cualquier otro error de base, que sigue la
  política normal de reintento y DLQ.
- Un corte con `entregas` vacío o `fecha_entrega` ilegible viola el contrato y va a la DLQ.

## Migraciones

| Migración | Qué hace |
|---|---|
| `FechasAuditoria` | Agrega `FechaCreacion`/`FechaModificacion` a `OrdenesProd`, `OrdenItems`, `Paquetes` y `Porciones`, rellenando las filas existentes con `SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')` |
| `CorteD1YReplicaPlanes` | Agrega `OrdenesProd.Origen` (`MANUAL` por defecto), permite `null` en `EncargadoCocinaId` y en los tres campos de la etiqueta, crea el índice `UX_OrdenesProd_Fecha_Corte` y las tablas `PlanesReplica`, `DiasPlanReplica`, `RecetasDiaPlanReplica`. No borra ni renombra nada |

## Tests

```
dotnet test MsProduccionAlimentos.Tests              # unitarios (dominio, handlers, arquitectura)
dotnet test MsProduccionAlimentos.IntegrationTests   # SQL Server real con Testcontainers: necesita Docker
dotnet test MsProduccionAlimentos.ContractTests      # un test por evento consumido (EventosConsumidosContractTests)
```

Los tests de integración levantan un contenedor `mcr.microsoft.com/mssql/server:2022-latest` y aplican las
migraciones (nunca SQLite ni base en memoria). El pact HTTP con ms-pacientes se retiró en P9: el servicio no
llama por HTTP a otros servicios (A4).
