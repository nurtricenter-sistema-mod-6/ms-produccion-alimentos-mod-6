using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MsProduccionAlimentos.Api.Middleware;
using MsProduccionAlimentos.Api.ServiceDiscovery;
using MsProduccionAlimentos.Application.Commands.GenerarOrden;
using MsProduccionAlimentos.Infrastructure;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.Infrastructure.Salud;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Comandos en Application; consultas en Infrastructure (A2, S9).
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblies(
    typeof(GenerarOrdenCommand).Assembly,
    typeof(MsProduccionAlimentos.Infrastructure.DependencyInjection).Assembly));

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// S19: un cuerpo, query o valor de ruta que no se puede leer responde 400 {codigo, mensaje}.
// SuppressMapClientErrors evita el ProblemDetails automático en 404/415, para que
// UseStatusCodePages responda con el mismo cuerpo {codigo, mensaje}.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.SuppressMapClientErrors = true;
    // T30, S27 (D2.1): un Guid mal formado en la ruta o la query es ID_INVALIDO con el nombre del parámetro.
    options.InvalidModelStateResponseFactory = context =>
    {
        var claves = context.ModelState.Where(e => e.Value?.Errors.Count > 0).Select(e => e.Key).ToList();
        var idMalFormado = claves.FirstOrDefault(clave => context.ActionDescriptor.Parameters
            .Any(p => p.Name == clave && (p.ParameterType == typeof(Guid) || p.ParameterType == typeof(Guid?))));
        if (idMalFormado is not null)
            return RespuestasDeError.ComoResultado(ErroresGenericos.IdInvalido(idMalFormado));

        // El lector JSON informa el campo como "$.campo"; se prefiere a la clave del parámetro.
        var campo = claves.FirstOrDefault(c => c.StartsWith("$.", StringComparison.Ordinal))?[2..]
            ?? claves.FirstOrDefault(c => c != "$" && !c.StartsWith('$'));
        return RespuestasDeError.ComoResultado(string.IsNullOrEmpty(campo)
            ? ErroresGenericos.SolicitudInvalida
            : ErroresGenericos.CampoInvalido(campo));
    };
});

// --- Seguridad: JWT ---------------------------------------------------
// El token lo emite el API Gateway (POST /auth/login). Este servicio lo vuelve a validar con
// el mismo secreto/issuer/audience, para que nadie pueda saltarse el Gateway llamando directo
// a este puerto. El rol viaja en el claim "rol" (admin, nutricionista, paciente, cocina, repartidor).
var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtSecret = jwtSection["Secret"]
    ?? throw new InvalidOperationException("Falta configurar Jwt:Secret (variable de entorno Jwt__Secret).");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            RoleClaimType = "rol",
            NameClaimType = "name",
            ClockSkew = TimeSpan.FromSeconds(30),
        };
        // S19: 401 y 403 también responden {codigo, mensaje}.
        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await RespuestasDeError.EscribirAsync(context.Response, StatusCodes.Status401Unauthorized,
                    "NO_AUTENTICADO", "Se requiere un token válido emitido por el API Gateway.");
            },
            OnForbidden = context => RespuestasDeError.EscribirAsync(context.Response, StatusCodes.Status403Forbidden,
                "ACCESO_DENEGADO", "El rol del usuario no permite esta operación."),
        };
    });

// S7 (REGLAS-MINIMAS S3): cada endpoint declara sus roles (Seguridad/Roles.cs). La política
// por defecto exige un usuario autenticado, así un endpoint nuevo nunca queda abierto; /health
// es la única excepción (AllowAnonymous).
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

// --- Service Discovery: Consul -----------------------------------------
// Esta instancia se anuncia sola en Consul al arrancar (nombre, dirección, puerto) y se
// da de baja al apagarse. Consul además le hace health check a GET /health cada 10s.
// S8: /health comprueba SQL Server y RabbitMQ (Infrastructure/Salud).
builder.Services.AddHealthChecks()
    .AddCheck<BaseDeDatosHealthCheck>("base_de_datos", timeout: TimeSpan.FromSeconds(5))
    .AddCheck<RabbitMqHealthCheck>("rabbitmq", timeout: TimeSpan.FromSeconds(5));
builder.Services.RegisterServiceToServiceDiscovery(builder.Configuration);

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Autenticación JWT. Pega: Bearer {token obtenido en POST /auth/login del API Gateway}",
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
            },
            Array.Empty<string>()
        },
    });
});

var app = builder.Build();

// Aplicar migraciones automáticamente al arrancar
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
    db.Database.Migrate();
}

// Primero del pipeline: traduce cualquier fallo de abajo a {codigo, mensaje} (S19).
app.UseMiddleware<ExceptionHandlingMiddleware>();

// S19: los errores del framework sin cuerpo (ruta inexistente, método no permitido) también
// responden {codigo, mensaje}.
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    var (codigo, mensaje) = response.StatusCode switch
    {
        StatusCodes.Status404NotFound => ("RECURSO_NO_ENCONTRADO", "El recurso solicitado no existe."),
        StatusCodes.Status405MethodNotAllowed => ("METODO_NO_PERMITIDO", "El método HTTP no está permitido en este recurso."),
        StatusCodes.Status415UnsupportedMediaType => ("SOLICITUD_INVALIDA", "El tipo de contenido de la solicitud no es válido."),
        _ => ("SOLICITUD_INVALIDA", "La solicitud no es válida."),
    };
    await RespuestasDeError.EscribirAsync(response, response.StatusCode, codigo, mensaje);
});

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// S8 (REGLAS-MINIMAS H2): lo consulta Consul para saber si esta instancia puede atender.
// Comprueba la base y el broker; responde 503 si alguno falla. Público a propósito: Consul
// le pega directo, sin token.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = async (context, informe) =>
    {
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            estado = informe.Status.ToString(),
            comprobaciones = informe.Entries.ToDictionary(e => e.Key, e => e.Value.Status.ToString()),
            detalle = informe.Entries.ToDictionary(e => e.Key, e => e.Value.Description),
        });
    },
}).AllowAnonymous();

app.MapControllers();

app.Run();

public partial class Program { }
