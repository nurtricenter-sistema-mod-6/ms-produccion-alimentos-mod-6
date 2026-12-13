# MsProduccionAlimentos.Api

Microservicio de Producción de Alimentos (BC5) del sistema **Nur-tricenter**. Convierte las entregas que
confirma el calendario de entrega en órdenes de producción y paquetes etiquetados, y los entrega a logística.

- Dueño de la orden de producción, los paquetes, las porciones y la etiqueta.
- Consume por RabbitMQ el corte D-1 de catering y mantiene réplicas locales de contrato, dirección y plan.
- Publica `paquetes.listos` (para logística) y `orden.cancelada` (informativo) con Transactional Outbox.

Diseño completo: [`docs/DESIGN.md`](docs/DESIGN.md). Reglas comunes y forma de trabajo: [`CLAUDE.md`](CLAUDE.md).

## Tecnología

.NET 8, ASP.NET Core, MediatR 12.5.0 (CQRS), Entity Framework Core 8 sobre SQL Server, JWT (roles),
RabbitMQ y Consul.

## Cómo levantarlo

Guía autosuficiente: sirve igual en el monorepo y con este servicio como repositorio propio (Módulo 6).

**Requisitos.** Docker con Compose v2; para desarrollar, .NET 8 SDK. La infraestructura común (Consul,
RabbitMQ, el API Gateway y la red externa `nurtricenter_net`) la levanta el repositorio `ms-api-gateway`
(`docker compose up -d --build` allí, o el sistema completo con `scripts/levantar.ps1`).

**1. Secretos (`.env`, S6).** Nada se versiona ni tiene valor por defecto: sin `.env` el compose no arranca.
En el monorepo, `pwsh -File ms-api-gateway/scripts/generar-env.ps1` lo escribe. A mano:

```bash
cp .env.example .env
```

| Variable | Origen |
|---|---|
| `JWT_SECRET`, `JWT_ISSUER`, `JWT_AUDIENCE` | Copiar del `.env` de `ms-api-gateway`: deben ser idénticas en todo el sistema |
| `RABBITMQ_USER`, `RABBITMQ_PASSWORD` | Copiar del `.env` de `ms-api-gateway` (el usuario lo crea RabbitMQ al iniciar su volumen) |
| `PRODUCCION_DB_PASSWORD` | Propia: letras y dígitos, por ejemplo `openssl rand -base64 24 \| tr -dc A-Za-z0-9` |

La base fija su contraseña al crear el volumen: si se cambia `PRODUCCION_DB_PASSWORD`, hay que recrear el volumen
(`docker compose down -v`, borra los datos).

**2. Docker.**

```bash
docker compose up -d --build   # produccion_db (SQL Server 2022, host 1434) y la API en el host 5234
```

El servicio se registra en Consul como `produccion` y se usa por el gateway: `http://localhost:5000/produccion/...`
con un token de `POST /auth/login` (claves demo `CLAVE_<ROL>` del `.env` del gateway). El puerto 5234 queda solo
para depurar; también exige token (S2).

**3. En el equipo (desarrollo).**

```bash
docker compose up -d produccion_db
export ConnectionStrings__DefaultConnection="Server=localhost,1434;Database=NurTricenterProduccion;User Id=sa;Password=<PRODUCCION_DB_PASSWORD>;TrustServerCertificate=True"   # PowerShell: $env:ConnectionStrings__DefaultConnection = "..."
dotnet run --project MsProduccionAlimentos.Api   # Development: appsettings.Development.json trae un Jwt:Secret de desarrollo
```

El secreto de `appsettings.Development.json` coincide con el del gateway en Development; los tokens del gateway en
Docker se firman con el `JWT_SECRET` del `.env` (para probarlos en el host: `export Jwt__Secret=<JWT_SECRET>`).

**4. Tests.** No necesitan `.env`: inyectan su propio secreto de prueba.

```bash
dotnet test MsProduccionAlimentos.Tests              # unitarias, sin Docker
dotnet test MsProduccionAlimentos.ContractTests      # contrato de eventos, sin Docker
dotnet test MsProduccionAlimentos.IntegrationTests   # SQL Server real con Testcontainers: necesita Docker
```

**5. CI/CD.** El pipeline corre los tests sin secretos y, para desplegar, inyecta como secretos del repositorio
`JWT_SECRET`, `RABBITMQ_USER`, `RABBITMQ_PASSWORD` y `PRODUCCION_DB_PASSWORD` (los mismos nombres del `.env`); `JWT_ISSUER` y
`JWT_AUDIENCE` pueden ser variables comunes.
La configuración se lee de `ConnectionStrings:DefaultConnection`, `RabbitMq:*`, `ServiceDiscovery:*` y `Jwt:*`
(`appsettings.json`; en Docker, variables con doble guion bajo).

## Usuarios de prueba

El servicio no emite tokens. El login es `POST /auth/login` del API Gateway (puerto 5000), con los usuarios
demo `admin`, `nutricionista`, `paciente`, `cocina` y `repartidor` (claves `CLAVE_<ROL>` del `.env` del gateway).

## Roles por endpoint (S3)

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

## Respuestas (A5)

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

## Errores (D2, D2.1)

Todo error responde `{ "codigo": "...", "mensaje": "..." }` y ninguna entrada realista produce un 500. Los
casos genéricos usan el catálogo común D2.1 (`Api/Middleware/ErroresGenericos.cs`), con el mismo código y
mensaje que en los demás servicios. Cada error de negocio tiene un código único.

| HTTP | Códigos |
|---|---|
| 400 | `SOLICITUD_INVALIDA` (JSON o campo ilegible), `ID_INVALIDO` (id mal formado en la ruta o vacío, con el nombre del campo), `VALOR_INVALIDO` (valor que no se pudo interpretar, sin el texto de la excepción), `DATO_FUERA_DE_RANGO` (texto o número que no entra en la columna), `ELEMENTO_REQUERIDO` (elemento `null` en `items`, `pedidos` o `recetas`), `LOTE_PRODUCCION_REQUERIDO`, `MOTIVO_CANCELACION_REQUERIDO`, `CANTIDAD_INVALIDA` (cantidad de un ítem o porción menor o igual a cero), `NOMBRE_PACIENTE_REQUERIDO`, `DIRECCION_ENTREGA_REQUERIDA`, `NUMERO_ID_REQUERIDO`, `PEDIDOS_REQUERIDOS`, `CANTIDAD_DE_EVENTOS_INVALIDA` (`cantidad` fuera de 1..200 en `eventos-recibidos`) |
| 400 | `ORDEN_NO_ENCONTRADA`, `ITEM_ORDEN_NO_ENCONTRADO`, `PAQUETE_NO_ENCONTRADO`, `PORCION_NO_ENCONTRADA` (id bien formado que no existe) |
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

## Salud (H2)

`GET /health` comprueba SQL Server (conexión real y `SELECT 1`, 3 s) y RabbitMQ (conexión abierta) y
responde 200 si ambos están bien o **503** si alguno falla, con el cuerpo común de H2:
`{ "estado": "DISPONIBLE", "componentes": [{ "nombre": "baseDeDatos", "estado": "DISPONIBLE" }, { "nombre": "broker", "estado": "DISPONIBLE" }] }`
(`NO_DISPONIBLE` en lo que falla), sin descripciones ni excepciones. Con
`RabbitMq:Habilitado=false` (tests o ejecución sin broker) RabbitMQ se informa como «no configurado» y no
hace fallar `/health`.

## Correlation id (H3)

Toda respuesta trae `X-Correlation-Id`: el de la petición si cumple `^[A-Za-z0-9._-]{1,64}$`, si no uno
generado (GUID sin guiones), también en los errores. Se guarda en `OutboxMessages.CorrelationId` y sale como
propiedad AMQP `correlation_id`; al consumir, el `correlation_id` del mensaje (o su `message_id`) pasa a los
eventos que se emiten. Los logs llevan el scope `CorrelationId`.

## Fechas de auditoría (D7, D8)

`OrdenProduccion`, `ItemOrden`, `Paquete` y `Porcion` guardan `FechaCreacion` y `FechaModificacion`
(`datetimeoffset`, propiedades sombra) que fija `NurTricenterDbContext.SaveChanges*` con el `TimeProvider`
inyectado, en `America/La_Paz` (UTC-4). Un cambio en un item, una porción o la etiqueta actualiza también la
fecha de modificación de su raíz. `GET /api/ordenes`, `GET /api/ordenes/{id}` y `GET /api/paquetes/{id}`
devuelven `fechaCreacion` y `fechaModificacion` con `-04:00`. La migración `FechasAuditoria` rellenó las
filas existentes con la hora de la base en UTC-4.

## Eventos consumidos (cola `ms-produccion.eventos`)

Inbox idempotente: el efecto del manejador y la fila de `EventosProcesados` se guardan en el mismo
`SaveChanges` (M5). Un payload que viola el contrato va directo a `ms-produccion.eventos.dlq`; un fallo
transitorio se reintenta una vez y después va a la DLQ (M3). Se aceptan snake_case y camelCase (M7).
Un decimal en texto (`cantidad` del plan, `latitud`, `longitud`) se lee en cultura invariante, solo con punto
decimal: un separador de miles (`"1,50"`, `"1,500.00"`) es una violación de contrato y va a la DLQ.

| Routing key | Productor | Efecto |
|---|---|---|
| `entregas_del_dia.confirmadas` | ms-catering (corte D-1) | Genera la orden de producción del día (`Origen = CORTE`) y un paquete por entrega (decisiones abajo) |
| `plan_nutricional.actualizado` | ms-plan-nutricional | Réplica local plan → días → recetas; cada evento reemplaza la foto completa |
| `contrato.anulado` | ms-contratos (saga de contratación, catálogo de eventos §5.1) | Borra de la réplica `PacientesCatering` el contrato y el nombre y CI que llegaron con él; sin réplica o con otro contrato no hace nada |
| `servicio.contratado` | ms-contratos | Réplica del contrato de catering, nombre y CI del paciente |
| `calendario.creado` | ms-catering | Réplica de la dirección por defecto |
| `direccion_entrega.cambiada` | ms-catering | Dirección del día y resolución de la dirección pendiente de los paquetes de ese día |
| `paciente.registrado`, `dia_sin_entrega.marcado`, `calendario.cancelado`, `calendario.completado` | varios | Solo bitácora (informativos) |

### Decisiones del corte D-1

- **Entrega sin recetas.** Sin `plan_nutricional_id`, o sin réplica del día (se busca por `fecha_entrega` y,
  si el plan no trae fechas, por `numero_dia`), la entrega da un paquete `PendienteRecetas` sin porciones:
  nunca se inventan recetas. Las demás aportan una porción por receta (con la cantidad del plan) y la orden
  lleva un item por receta con el total de porciones. Un `plan_nutricional.actualizado` posterior no reescribe
  órdenes ya generadas. Cocina carga las recetas a mano con `POST /api/paquetes/{id}/porciones`: la primera
  porción pasa el paquete a `EnPreparacion` y desde ahí sigue el flujo normal (envasar, listo, entregar). La
  orden no cambia.
- **Dirección o datos pendientes.** Con `direccion_pendiente: true`, o sin nombre/CI en la réplica (un
  calendario sin contrato no trae `servicio.contratado`), el paquete se produce y la etiqueta deja el dato en
  `null` y lo marca (`direccionPendiente`, `datosPacientePendientes` en `GET /api/paquetes/{id}`).
  `POST /api/paquetes/{id}/entregar` responde 409 `DIRECCION_PENDIENTE` o `DATOS_PACIENTE_PENDIENTES` hasta
  que llega `direccion_entrega.cambiada` de ese paciente y fecha, o la réplica ya tiene nombre y CI: logística
  nunca recibe un paquete sin nombre ni CI. Un `calendario.creado` con `direccion_pendiente: true` deja la
  réplica sin dirección: el texto «Por definir» nunca se toma como dirección real.
- **Contrato real en `paquetes.listos` (D6).** El `contratoCateringId` sale de la réplica, que lo llenan
  `servicio.contratado`, `calendario.creado` (`contrato_id` de la saga) y `entregas_del_dia.confirmadas`
  (`contrato_id` de cada entrega); un `contrato_id` en `null` no borra el que ya está, y `contrato.anulado`
  sí lo borra. Sin contrato, `POST /api/paquetes/{id}/entregar` responde 409 `CONTRATO_PENDIENTE` y no se
  publica nada: nunca se envía `Guid.Empty`, que logística rechaza por su invariante I14.
- **Excepción vigente de D6 y K2.** Sin coordenadas, `paquetes.listos` lleva `(-17.7833, -63.1821)`; sin
  zona, `"Sin zona"`; la ciudad es fija, `"Santa Cruz de la Sierra"`. Rige hasta que catering geolocalice
  (`docs/DESIGN.md` §19).
- **Una transacción.** Orden, paquetes, réplica e inbox se guardan juntos en el `SaveChanges` del consumidor.
  Es una excepción justificada a «un agregado por transacción» (D3), igual que
  `POST /api/ordenes/desde-pedidos`: el inbox exige que el efecto sea atómico (M5).
- **Un corte por fecha.** Índice único filtrado `UX_OrdenesProd_Fecha_Corte` sobre `Fecha` donde
  `Origen = 'CORTE'`. Un segundo corte de la misma fecha no hace nada, se registra en log y se confirma; si
  dos llegan a la vez, la violación de ese índice se distingue de cualquier otro error de base, que sigue la
  política normal de reintento y DLQ.
- Un corte con `entregas` vacío o `fecha_entrega` ilegible viola el contrato y va a la DLQ.

## Migraciones

Se aplican solas al arrancar. La lista completa está en `docs/DESIGN.md` §14.

## Tests

```
dotnet test MsProduccionAlimentos.Tests              # unitarios (dominio, handlers, arquitectura)
dotnet test MsProduccionAlimentos.IntegrationTests   # SQL Server real con Testcontainers: necesita Docker
dotnet test MsProduccionAlimentos.ContractTests      # un test por evento consumido y publicado
```

Los tests de integración levantan un contenedor `mcr.microsoft.com/mssql/server:2022-latest` y aplican las
migraciones (nunca SQLite ni base en memoria). El servicio no llama por HTTP a otros servicios (A4).
