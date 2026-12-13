using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MsProduccionAlimentos.Api.Middleware;
using MsProduccionAlimentos.Api.Salud;
using MsProduccionAlimentos.Api.ServiceDiscovery;
using MsProduccionAlimentos.Application.Commands.GenerarOrden;
using MsProduccionAlimentos.Infrastructure;
using MsProduccionAlimentos.Infrastructure.Persistence;
using MsProduccionAlimentos.Infrastructure.Salud;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

var builder = WebApplication.CreateBuilder(args);

// Comandos en Application; consultas en Infrastructure (A2).
builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblies(
    typeof(GenerarOrdenCommand).Assembly,
    typeof(MsProduccionAlimentos.Infrastructure.DependencyInjection).Assembly));

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// D2: un cuerpo, query o valor de ruta que no se puede leer responde 400 {codigo, mensaje}.
// SuppressMapClientErrors evita el ProblemDetails automático en 404/415, para que
// UseStatusCodePages responda con el mismo cuerpo {codigo, mensaje}.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.SuppressMapClientErrors = true;
    // D2.1: un Guid mal formado en la ruta o la query es ID_INVALIDO con el nombre del parámetro.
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

// S6: la cadena de conexión lleva la contraseña de la base y no se versiona (ConnectionStrings__DefaultConnection, del .env).
if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
    throw new InvalidOperationException("Falta configurar ConnectionStrings:DefaultConnection (variable de entorno ConnectionStrings__DefaultConnection).");

// S6: las credenciales del broker salen del .env (RabbitMq__UserName / RabbitMq__Password), sin valor
// por defecto. Con RabbitMq:Habilitado=false (tests, sin broker) no se exigen.
if (builder.Configuration.GetValue("RabbitMq:Habilitado", true))
{
    foreach (var clave in new[] { "RabbitMq:UserName", "RabbitMq:Password" })
        if (string.IsNullOrWhiteSpace(builder.Configuration[clave]))
            throw new InvalidOperationException($"Falta configurar {clave} (variable de entorno {clave.Replace(":", "__")}).");
}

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
        // D2.1: 401 y 403 también responden {codigo, mensaje}.
        options.Events = new JwtBearerEvents
        {
            // S8: un token con más de un rol no tiene ninguno,
            // así todo endpoint con roles responde 403, igual que el gateway.
            OnTokenValidated = context =>
            {
                if (context.Principal?.Identity is System.Security.Claims.ClaimsIdentity identidad)
                {
                    var roles = identidad.FindAll("rol").ToList();
                    if (roles.Count > 1)
                        roles.ForEach(identidad.RemoveClaim);
                }
                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await RespuestasDeError.EscribirAsync(context.Response, ErroresGenericos.NoAutenticado);
            },
            OnForbidden = context => RespuestasDeError.EscribirAsync(context.Response, ErroresGenericos.AccesoDenegado),
        };
    });

// S3: cada endpoint declara sus roles (Seguridad/Roles.cs). La política
// por defecto exige un usuario autenticado, así un endpoint nuevo nunca queda abierto; /health
// es la única excepción (AllowAnonymous).
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build());

// --- Service Discovery: Consul -----------------------------------------
// Esta instancia se anuncia sola en Consul al arrancar (nombre, dirección, puerto) y se
// da de baja al apagarse. Consul además le hace health check a GET /health cada 10s.
// H2: /health comprueba SQL Server y RabbitMQ (Infrastructure/Salud).
builder.Services.AddHealthChecks()
    .AddCheck<BaseDeDatosHealthCheck>(RespuestaSalud.BaseDeDatos, timeout: TimeSpan.FromSeconds(5))
    .AddCheck<RabbitMqHealthCheck>(RespuestaSalud.Broker, timeout: TimeSpan.FromSeconds(5));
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

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NurTricenterDbContext>();
    db.Database.Migrate();
}

// H3: primero de todo, así hasta las respuestas de error llevan X-Correlation-Id.
app.UseMiddleware<CorrelacionMiddleware>();

// Traduce cualquier fallo de abajo a {codigo, mensaje} (D2).
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Los errores del framework sin cuerpo (ruta inexistente, método no permitido,
// tipo de contenido no soportado) también responden {codigo, mensaje} del catálogo (D2.1).
app.UseStatusCodePages(async context =>
{
    var response = context.HttpContext.Response;
    await RespuestasDeError.EscribirAsync(response, ErroresGenericos.PorStatus(response.StatusCode));
});

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// H2: lo consulta Consul para saber si esta instancia puede atender.
// Comprueba la base y el broker; responde 503 si alguno falla, con el cuerpo común de H2
// (sin descripciones ni excepciones). Público a propósito: Consul le pega directo, sin token.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = RespuestaSalud.EscribirAsync,
}).AllowAnonymous();

app.MapControllers();

app.Run();

public partial class Program { }
