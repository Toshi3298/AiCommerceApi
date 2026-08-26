using System.Text;
using AiCommerceApi.Common.Behaviors;
using AiCommerceApi.Common.Middleware;
using AiCommerceApi.Data;
using AiCommerceApi.Data.Seed;
using AiCommerceApi.Features.BiaAgent.Actions;
using AiCommerceApi.Features.BiaAgent.Actions.CancelPendingAction;
using AiCommerceApi.Features.BiaAgent.Actions.ConfirmPendingAction;
using AiCommerceApi.Features.BiaAgent.Actions.GetPreviousProductDetails;
using AiCommerceApi.Features.BiaAgent.Actions.GetProductDetails;
using AiCommerceApi.Features.BiaAgent.Actions.PrepareAddToCart;
using AiCommerceApi.Features.BiaAgent.Actions.SearchProducts;
using AiCommerceApi.Features.BiaAgent.Actions.SearchThenGetDetails;
using AiCommerceApi.Features.BiaAgent.Memory;
using AiCommerceApi.Features.BiaAgent.Orchestration;
using AiCommerceApi.Features.BiaAgent.Planning;
using AiCommerceApi.Features.BiaAgent.Resolution;
using AiCommerceApi.Features.BiaAgent.Tools;
using AiCommerceApi.Models;
using AiCommerceApi.Services;
using AiCommerceApi.Services.Ai;
using AiCommerceApi.Services.Ai.Filters;
using AiCommerceApi.Services.Ai.Tools;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder =
    WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ApplicationDbContext>(
    options =>
        options.UseSqlServer(
            builder.Configuration
                .GetConnectionString(
                    "DefaultConnection")));

builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition(
        "Bearer",
        new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "JWT token değerini girin."
        });

    options.AddSecurityRequirement(
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference =
                        new OpenApiReference
                        {
                            Type =
                                ReferenceType
                                    .SecurityScheme,

                            Id = "Bearer"
                        }
                },
                Array.Empty<string>()
            }
        });
});

builder.Services.AddMediatR(configuration =>
    configuration.RegisterServicesFromAssembly(
        typeof(Program).Assembly));

builder.Services.AddValidatorsFromAssemblyContaining<
    Program>();

builder.Services.AddTransient(
    typeof(IPipelineBehavior<,>),
    typeof(ValidationBehavior<,>));

builder.Services.AddScoped<
    IPasswordHasher<AppUser>,
    PasswordHasher<AppUser>>();

builder.Services.AddScoped<
    IJwtTokenService,
    JwtTokenService>();

string jwtKey =
    builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT Key bulunamadı.");

string jwtIssuer =
    builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException(
        "JWT Issuer bulunamadı.");

string jwtAudience =
    builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException(
        "JWT Audience bulunamadı.");

builder.Services
    .AddAuthentication(
        JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,

                ValidateIssuerSigningKey =
                    true,

                ValidIssuer =
                    jwtIssuer,

                ValidAudience =
                    jwtAudience,

                IssuerSigningKey =
                    new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(
                            jwtKey)),

                ClockSkew =
                    TimeSpan.Zero
            };
    });

builder.Services.AddAuthorization();

string[] allowedOrigins =
    builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>()
    ?? [];

if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "En az bir CORS origin tanımlanmalıdır.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "Frontend",
        policy =>
        {
            policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        });
});

// Eski AI SQL arama servisleri

builder.Services.AddHttpClient<
    IAiSqlGenerator,
    OllamaAiSqlGenerator>();

builder.Services.AddScoped<
    ISqlSecurityService,
    SqlSecurityService>();

builder.Services.AddScoped<
    ISqlQueryExecutor,
    SqlQueryExecutor>();

// Filtre tabanlı ürün arama servisleri

builder.Services.AddHttpClient<
    IAiProductFilterInterpreter,
    OllamaAiProductFilterInterpreter>();

builder.Services.AddScoped<
    IAiProductSearchTool,
    EfProductSearchTool>();

builder.Services.AddScoped<
    IAiProductDetailsTool,
    EfProductDetailsTool>();

// Bia agent servisleri

builder.Services.AddHttpClient<
    IBiaActionPlanner,
    OllamaBiaActionPlanner>();

builder.Services.AddScoped<
    IBiaAgentOrchestrator,
    BiaAgentOrchestrator>();

builder.Services.AddMemoryCache();

builder.Services.AddSingleton<
    IBiaConversationMemory,
    InMemoryBiaConversationMemory>();

builder.Services.AddScoped<
    IBiaPlanProductResolver,
    BiaPlanProductResolver>();

builder.Services.AddScoped<
    IBiaCartTool,
    MediatRBiaCartTool>();

// Bia action handler kayıtları

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    SearchProductsActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    GetProductDetailsActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    SearchThenGetDetailsActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    GetPreviousProductDetailsActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    PrepareAddToCartActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    CancelPendingActionHandler>();

builder.Services.AddScoped<
    IBiaAgentActionHandler,
    ConfirmPendingActionHandler>();

var app =
    builder.Build();

using (var scope =
       app.Services.CreateScope())
{
    var context =
        scope.ServiceProvider
            .GetRequiredService<
                ApplicationDbContext>();

    await context.Database.MigrateAsync();

    await DatabaseSeeder.SeedAsync(
        context);
}

app.UseMiddleware<
    ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("Frontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");
app.Run();