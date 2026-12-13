# ms-produccion-alimentos — Guía de trabajo

BC5 **Producción de alimentos** del sistema Nur-tricenter (seis microservicios y un API Gateway integrados
por RabbitMQ). Esta guía es autosuficiente: reúne las reglas comunes del sistema que aplican a este servicio
y sus reglas propias.

## 1. Fuentes de verdad

| Archivo | Qué es |
|---|---|
| `CLAUDE.md` (este) | Reglas comunes del sistema (G, A, D, M, S, H, K) y forma de trabajo |
| `docs/DESIGN.md` | Cómo está hecho el servicio hoy: dominio, invariantes, eventos, API, errores, persistencia, desviaciones (21 secciones) |
| `README.md` | Resumen operativo: roles, respuestas, errores, eventos consumidos, tests |
| `INCOHERENCIAS.md` (raíz del repo `nurtricenter-sistema-mod-6`) | Registro global de contradicciones. No existe hasta que se registra la primera (§6) |

- El código es la verdad cuando un documento lo contradice (G3): se corrige uno de los dos, nunca quedan distintos.
- Un contrato de evento cambia primero en el catálogo de eventos del sistema, después en el productor y por último en los consumidores (G2).

## 2. El servicio

| Aspecto | Valor |
|---|---|
| Stack | .NET 8, ASP.NET Core, EF Core 8 (SQL Server), MediatR **12.5.0**, RabbitMQ.Client 6.8.1, Consul, JWT |
| Puerto | host 5234, contenedor 8080 |
| Nombre en Consul | `produccion` (prefijo del gateway `/produccion/**`) |
| Cola | `ms-produccion.eventos`, DLQ `ms-produccion.eventos.dlq` |
| Consume con efecto | `entregas_del_dia.confirmadas` (corte D-1, catering), `plan_nutricional.actualizado`, `servicio.contratado`, `calendario.creado`, `direccion_entrega.cambiada`, `contrato.anulado` |
| Consume solo bitácora | `paciente.registrado`, `dia_sin_entrega.marcado`, `calendario.cancelado`, `calendario.completado` |
| No consume | `contrato.cancelado`: catering cancela desde hoy + 2 días, antes del corte D-1 de esas fechas (R-5, `DESIGN.md` §18) |
| Publica | `paquetes.listos` (para logística) y `orden.cancelada` (informativo), camelCase, por Outbox |
| Agregados | `OrdenProduccion` (ítems) y `Paquete` (porciones y etiqueta) |

**Capas** (A1): `Domain` ← `Application` ← `Infrastructure` / `Api`.

- Application no usa EF Core (A2): el record de cada query vive en `Application/Queries/` y su handler en `Infrastructure/Queries/`. `CapasTests` lo vigila.
- Los agregados lanzan `DomainException` con un código de `Domain/Errores/ErroresProduccion.cs`; `Api/Middleware/ExceptionHandlingMiddleware.cs` es el único lugar donde una excepción se vuelve HTTP.
- Las réplicas de otros BC (`PacienteCatering`, `DireccionEntregaDia`, `PlanReplica`) son read models en `Application/ReadModels/`, alimentados solo por eventos.
- El corte D-1 guarda orden, paquetes, réplica e inbox en un solo `SaveChanges` (excepción justificada a D3, igual que `POST /api/ordenes/desde-pedidos`).

## 3. Comandos

```
dotnet build
dotnet test                                          # suite completa (la integración necesita Docker)
dotnet test MsProduccionAlimentos.Tests              # unitarios: dominio, handlers, arquitectura
dotnet test MsProduccionAlimentos.ContractTests      # contrato de eventos consumidos y publicados
dotnet test MsProduccionAlimentos.IntegrationTests   # SQL Server 2022 con Testcontainers (Docker)
dotnet run --project MsProduccionAlimentos.Api       # http://localhost:5234
dotnet ef migrations add <Nombre> -p MsProduccionAlimentos.Infrastructure -s MsProduccionAlimentos.Api
docker compose up -d --build                         # base y servicio en la red nurtricenter_net
```

Las migraciones se aplican solas al arrancar. La infraestructura común (Consul, RabbitMQ, gateway y la red
`nurtricenter_net`) la levanta el repositorio del gateway.

## 4. Notas del servicio

- MediatR queda pineado en **12.5.0**: desde la 13 exige licencia.
- Tests: xUnit + Moq. La integración corre contra SQL Server real con Testcontainers (nunca en memoria ni SQLite), con `RelojFijo` y `RabbitMq:Habilitado=false`; el consumo se prueba llamando a `ProcesadorEventosIntegracion`.
- No hay pact HTTP (nadie consume el HTTP de este servicio, A4): `EventosConsumidosContractTests` prueba cada evento consumido y `EventosPublicadosContractTests` los dos publicados. `PactNet` está referenciado y no se usa (desviación documentada, `DESIGN.md` §19).
- Roles por endpoint (S3) con `FallbackPolicy` autenticada (S8): `admin`, `cocina`, `repartidor`; el rol `paciente` no accede a nada.
- Excepción vigente de D6 y K2: coordenadas `(-17.7833, -63.1821)`, zona `"Sin zona"` y ciudad `"Santa Cruz de la Sierra"` por defecto en `paquetes.listos`, hasta que catering geolocalice (`DESIGN.md` §19 y §21). Fuera de eso, nunca se inventa un dato.

## 5. Reglas comunes del sistema

**DEBE** = obligatoria. **DEBERÍA** = recomendada; si no se cumple, se justifica.

**Gobierno.** G1: una sola fuente de verdad para lo transversal (estas reglas y el catálogo de eventos). G2: un contrato cambia en el orden catálogo → productor → consumidores. G3: el código manda sobre un documento que lo contradice.

**Arquitectura (A).**
- A1: dependencias hacia adentro; Domain no importa ORM, web, broker ni serialización.
- A2: Application libre de ORM.
- A3: eventos de dominio separados de los de integración; la traducción ocurre en el borde, nunca en el agregado.
- A4: sin HTTP síncrono entre servicios en tiempo de ejecución.
- A5: todo éxito es **200 con cuerpo JSON** en camelCase, nunca 201 ni 204; una creación o un comando devuelven el recurso como lo devuelve su GET. Toda respuesta es JSON, también errores y `/health`.

**DDD (D).**
- D1: invariantes dentro del agregado, antes de mutar, citando su código. Ningún setter público.
- D2: todo fallo de negocio esperable responde 400 o 409, nunca 500; en .NET se lanza `DomainException(Error)`. **Nunca `Parse`, siempre `TryParse`** con lo que llega de afuera (cuerpo, ruta, query, payload de evento, configuración); se admiten la configuración leída al arrancar que detiene el servicio y las conversiones de EF (`HasConversion`) de valores que escribió el propio servicio. Id mal formado o vacío ⇒ 400 `ID_INVALIDO`; id bien formado que no existe (ruta o cuerpo) ⇒ **400** `<ENTIDAD>_NO_ENCONTRADO`, salvo que sea la réplica de otro BC que todavía puede no haber llegado: responde el código de la invariante (aquí, 409 `CONTRATO_PENDIENTE`, `DATOS_PACIENTE_PENDIENTES`, `DIRECCION_PENDIENTE`); 404 solo para un path que no existe (sin restricciones `:guid` en las rutas); dentro del prefijo del gateway, un path o método no declarado cae en la ruta comodín solo-admin (403). Un código único por error de negocio, con mensaje en español con tilde. No se usa 422.
- D3: un agregado por transacción; lo que toca a otro viaja por evento.
- D4: cada regla del caso de estudio vive solo en su BC dueño. Este es dueño de la producción el día anterior con las entregas confirmadas y de la etiqueta del paquete.
- D5: todo cambio de estado que otro BC necesita conocer emite un evento.
- D6: nunca se completa un dato faltante con un valor inventado (`Guid.Empty`, coordenadas, «Por definir»): es un estado pendiente o un error. Excepción vigente en §4.
- D7: el «hoy» del negocio se calcula en `America/La_Paz` con `TimeProvider` inyectado, nunca `DateTime.Now`/`UtcNow`/`Today` en Domain o Application. `DateTime.UtcNow` solo en metadatos de infraestructura (outbox, inbox).
- D8: todo lo que se crea o se modifica guarda `FechaCreacion` y `FechaModificacion` como instante (`datetimeoffset`), fijadas por la persistencia (nunca el handler) y devueltas en UTC-4 con `-04:00`.

**D2.1 — catálogo genérico de errores.** Todo error responde `{ "codigo": "...", "mensaje": "..." }`, con estos códigos y mensajes idénticos en todos los servicios (`Api/Middleware/ErroresGenericos.cs`); el detalle técnico va al log, nunca a la respuesta.

| Caso | HTTP | `codigo` |
|---|---|---|
| Bug real | 500 | `ERROR_INTERNO` (mensaje fijo) |
| Base o broker inalcanzable | 503 | `SERVICIO_NO_DISPONIBLE` |
| Restricción única o FK | 409 | `CONFLICTO_DE_DATOS` |
| Concurrencia optimista | 409 | `CONFLICTO_DE_CONCURRENCIA` |
| Cuerpo o campo ilegible al deserializar | 400 | `SOLICITUD_INVALIDA` |
| Valor rechazado por un value object o el dominio | 400 | `VALOR_INVALIDO` |
| Id mal formado o vacío | 400 | `ID_INVALIDO` |
| Longitud o rango excedido en la base | 400 | `DATO_FUERA_DE_RANGO` |
| Cuerpo demasiado grande / Content-Type no soportado | 413 / 415 | `SOLICITUD_DEMASIADO_GRANDE` / `TIPO_DE_CONTENIDO_NO_SOPORTADO` |
| Path inexistente / método no permitido | 404 / 405 | `RECURSO_NO_ENCONTRADO` / `METODO_NO_PERMITIDO` |
| Sin token o token inválido | 401 | `NO_AUTENTICADO` |
| Rol insuficiente o recurso ajeno | 403 | `ACCESO_DENEGADO` |

Un error de negocio usa siempre su código propio (`ErroresProduccion`), nunca uno de esta tabla.

**Mensajería (M).**
- M1: un exchange topic durable `nurtricenter.events`; routing keys `<entidad>.<participio>` en snake_case; una cola `<servicio>.eventos`.
- M2: DLX `nurtricenter.events.dlx` y una cola `<cola>.dlq`; nada se descarta.
- M3: un fallo transitorio (incluida una carrera de concurrencia) se reintenta una vez y después va a la DLQ; un payload que viola el contrato o que rechaza una regla de negocio (`DomainException`) va directo a la DLQ.
- M4: el Outbox se escribe en la misma transacción que el agregado; un relay publica con publisher confirms; `message_id` es el Id de la fila. El relay toma las filas con bloqueo de fila que salta las bloqueadas (cada fila la publica una sola réplica) y aparta una fila (`FallidoEn`) tras 10 intentos fallidos con el broker disponible; una caída del broker no cuenta intentos.
- M5: el Inbox (`message_id`) se guarda en la misma transacción que el efecto. M6: además, los manejadores son idempotentes.
- M7: Ids UUID en texto, fechas de negocio `YYYY-MM-DD` (los instantes de auditoría, timestamp ISO 8601), decimales como texto (las coordenadas, como número). Cada evento conserva el estilo de su productor (.NET camelCase, Python snake_case) y los consumidores toleran los dos.
- M8: todo evento publicado tiene un consumidor con efecto o está marcado como informativo.

**Seguridad (S).**
- S1: el gateway es la única entrada pública; el puerto 5234 solo se publica en el compose de desarrollo y la demo se hace por `:5000`. S2: el servicio vuelve a validar el JWT, con autenticación activada por defecto.
- S3: cada endpoint declara sus roles (un `[Authorize]` sin roles solo en lecturas listadas como «cualquier usuario autenticado»; aquí no hay). S4: con rol `paciente`, se comprueba la pertenencia por el claim `paciente_id` (aquí no aplica: ningún endpoint es de paciente).
- S6: secreto, issuer y audience salen de `JWT_SECRET`, `JWT_ISSUER`, `JWT_AUDIENCE`, con el secreto sin valor por defecto: los secretos salen del `.env` (no versionado; `.env.example` con marcadores) junto con las credenciales de RabbitMQ y de la base, y el servicio o el compose no arrancan si falta uno (R-8). `JWT_ISSUER` y `JWT_AUDIENCE` **no son secretos**: tienen valor por defecto (`nurtricenter-gateway`, `nurtricenter-api`) en el compose y en la configuración, deben ser iguales en el gateway y en los seis servicios y el `.env` puede sobrescribirlos. Solo `appsettings.Development.json` y los tests (`TokenDePrueba.Secreto`) llevan un secreto. La cadena de conexión (lleva la contraseña de la base) no está en ningún `appsettings` y sin `ConnectionStrings:DefaultConnection` el servicio no arranca (`CadenaDeConexionTests`). Las credenciales de RabbitMQ tampoco tienen valor por defecto: con `RabbitMq:Habilitado=true`, sin `RabbitMq:UserName`/`Password` el servicio no arranca (`CredencialesRabbitMqTests`); `guest`/`guest` solo en `appsettings.Development.json`.
- S8: `FallbackPolicy` autenticada, solo `/health` es anónimo; un token con más de un `rol` no tiene ninguno (403 `ACCESO_DENEGADO`).

**Descubrimiento y salud (H).** H1: registro en Consul con el nombre que usa el gateway (cada instancia lo comprueba periódicamente y lo rehace si Consul lo perdió, R-1) y check HTTP a `/health`. H2: `/health` comprueba base y broker y responde 200 o 503 con `{"estado","componentes":[{"nombre","estado"}]}`, sin descripciones ni excepciones. H3 (DEBERÍA): `X-Correlation-Id` de punta a punta. Se acepta si cumple `^[A-Za-z0-9._-]{1,64}$`; si falta o no cumple, se genera un GUID (nunca se rechaza la petición) y se devuelve en toda respuesta, también en los errores. Cada fila de outbox guarda `CorrelationId` (el del contexto; sin contexto, uno nuevo) y el relay lo publica como propiedad AMQP `correlation_id` (una fila anterior sin valor sale con su `message_id`). El consumidor toma `correlation_id` del mensaje (si falta, su `message_id`) como contexto del manejador: los eventos que emite lo heredan. Un job programado que escribe en el outbox abre un id nuevo por ejecución (aquí no hay). Los logs de la petición y del mensaje lo incluyen (scope `CorrelationId`).

**Clean Code y tests (K).**
- K1: nombres del lenguaje ubicuo (Paciente, Plan, Calendario de entrega, Orden de producción, Paquete, Ruta).
- K2: ninguna constante de negocio fija en un handler (excepción vigente en §4).
- K3: un handler por acción y ninguna dependencia muerta sin documentar.
- K4: un test unitario por invariante, un test de contrato por evento publicado o consumido, Outbox e Inbox con al menos un test de integración. AAA, un comportamiento por test, fechas fijas, `Assert` de xUnit (nunca FluentAssertions); la integración, contra base real.

## 6. Cómo trabajamos

- **Plan antes de código.** Todo cambio que no sea trivial se propone como plan concreto (qué regla, qué archivos, qué tests) y se espera la aprobación del usuario.
- **Test primero.** Para cada regla: test en rojo observado (RED), implementación, test en verde (GREEN). Un test nunca se hace pasar tocando código a ciegas: si revela que el código contradice un documento, se aplica el protocolo de incoherencias.
- **La documentación se actualiza con el código**: `docs/DESIGN.md`, `README.md` y esta guía cuando el cambio los toca.
- **Al cerrar un bloque**: `dotnet build` y la suite completa. Se informa el resultado real, incluido lo que no se pudo probar (por ejemplo, la integración sin Docker).
- **Commits** solo cuando el usuario lo pide: Conventional Commits en español, en imperativo y sin punto final (`fix(produccion): rechazar porciones con cantidad cero`), sin atribución de IA.
- **Nunca** `git push`, `git reset --hard`, `git clean`, `dotnet ef migrations remove`, `dotnet ef database drop` ni borrados de datos o volúmenes.

### Protocolo de incoherencias — parada obligatoria

Si dos fuentes se contradicen (documento contra documento, o documento contra código):

1. Pará: no la resuelvas por tu cuenta ni elijas la opción que te parezca mejor.
2. No escribas código que dependa del punto en disputa; si podés avanzar con otra parte, seguí y dejalo aislado.
3. Registrala con `/incoherencia <descripción>`: crea el `INCOHERENCIAS.md` global del repositorio de sistema `nurtricenter-sistema-mod-6` (clonado al lado de este: `../nurtricenter-sistema-mod-6/INCOHERENCIAS.md`) si todavía no existe y agrega la entrada `INC-<n>` con estado `ABIERTA`.
4. Empezá la respuesta con `⚠ INC-<n>`, con las opciones y tu recomendación.
5. Solo el usuario decide. Cuando decida, se anota su decisión y la entrada pasa a `RESUELTA`.

**Detección (`.claude/`):**

| Mecanismo | Cuándo | Qué hace |
|---|---|---|
| `hooks/incoherencias-abiertas.ps1` | Al abrir sesión | Lista las entradas `ABIERTA` de `INCOHERENCIAS.md` (si existe) |
| `hooks/chequeos-reglas.ps1` | Después de cada `Edit`/`Write` | Grep sin IA de violaciones fáciles en el `.cs` editado: reloj real en Domain/Application (D7), `Parse` en lugar de `TryParse` (D2), 201/204/422 (A5). Avisa y no bloquea. Con `-Todos` revisa el repositorio entero |
| `/verificar-coherencia` | Cuando se pide | Corre el grep y el agente `auditor-coherencia` (solo lectura), que compara esta guía, `docs/DESIGN.md` y el código. Muestra las candidatas y solo registra las que el usuario confirma |
