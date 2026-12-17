using System.Text.Json;
using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using ShopRag.Api.Authentication;
using ShopRag.Api.Controllers;
using ShopRag.Api.Validation;
using ShopRag.Application.Store;
using ShopRag.Application.Accounts;
using ShopRag.Application.Search;
using ShopRag.Application.Assistant;
using ShopRag.Application.Reviews;
using ShopRag.Infrastructure.DependencyInjection;
using ShopRag.Api.Delivery;
using ShopRag.Api.Notifications;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:5173"];

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddDataProtection();
builder.Services.AddSingleton<OrderAccess>();
builder.Services.AddSingleton<AssistantChatOwner>();
builder.Services.AddScoped<CheckoutQuoteService>();
builder.Services.Configure<OrderEmailOptions>(builder.Configuration.GetSection("OrderEmail"));
builder.Services.AddHttpClient("SendPulseEmail", client => client.BaseAddress = new Uri("https://api.sendpulse.com/"));
builder.Services.AddHostedService<OrderEmailWorker>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<NovaPoshtaClient>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<NovaPoshtaLocationDirectory>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<NovaPoshtaLocationDirectory>());
builder.Services.AddSearchServices(builder.Configuration);
var enableProviderSwitch = builder.Environment.IsDevelopment();
builder.Services.AddAssistantServices(builder.Configuration, enableProviderSwitch);
builder.Services.AddScoped<IStoreService, StoreService>();
builder.Services.AddScoped<IValidator<ProductInput>, ProductInputValidator>();
builder.Services.AddScoped<IValidator<CartItemInput>, CartItemInputValidator>();
builder.Services.AddScoped<IValidator<CheckoutDetails>, CheckoutDetailsValidator>();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(_ => { });
builder.Services.AddOptions<RateLimiterOptions>().Configure<IConfiguration>((options, configuration) =>
{
    var localAssistant = string.Equals(configuration["Llm:Provider"] ?? "Ollama", "Ollama", StringComparison.OrdinalIgnoreCase);
    var assistantConcurrency = configuration.GetValue<int?>("Assistant:MaxConcurrentRequests") ?? (localAssistant || enableProviderSwitch ? 1 : 4);
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddConcurrencyLimiter(AssistantController.GenerationPolicy, limiter =>
    {
        limiter.PermitLimit = assistantConcurrency;
        limiter.QueueLimit = 0;
        limiter.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });
});
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
    policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.Cookie.Name = "ShopRag.Session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    })
    .AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>("ApiKey", options =>
    {
        options.ApiKey = builder.Configuration["AdminApiKey"] ?? string.Empty;
    });
builder.Services.AddAuthorization(options =>
    options.AddPolicy("AdminOnly", policy => policy.AddAuthenticationSchemes("ApiKey").RequireAuthenticatedUser().RequireRole("Admin")));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Description = "Admin API key supplied in the X-Api-Key header.",
        Name = "X-Api-Key",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey
    });
    options.OperationFilter<AdminApiKeyOperationFilter>();
});

var app = builder.Build();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    if (exception is not null)
        app.Logger.LogError(exception, "Request failed while handling {Path}.", context.Request.Path);
    var (status, title) = exception switch
    {
        StoreNotFoundException => (StatusCodes.Status404NotFound, "Resource not found"),
        ProductReviewNotEligibleException => (StatusCodes.Status409Conflict, "Verified purchase required"),
        StoreConflictException or AccountConflictException => (StatusCodes.Status409Conflict, "Request conflict"),
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure } => (StatusCodes.Status409Conflict, "Concurrent update. Reload and try again."),
        AccountCredentialsException => (StatusCodes.Status400BadRequest, "Account verification failed"),
        ValidationException => (StatusCodes.Status400BadRequest, "Request validation failed"),
        ArgumentException => (StatusCodes.Status400BadRequest, "Invalid request"),
        DbUpdateException => (StatusCodes.Status409Conflict, "Database constraint conflict"),
        _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred")
    };

    context.Response.StatusCode = status;
    context.Response.ContentType = "application/problem+json";
    var problem = new ProblemDetails
    {
        Status = status,
        Title = title,
        Detail = status == StatusCodes.Status500InternalServerError ? null : exception?.Message,
        Instance = context.Request.Path
    };
    await context.Response.WriteAsync(JsonSerializer.Serialize(problem), context.RequestAborted);
}));
app.UseStatusCodePages(async statusCodeContext =>
{
    var httpContext = statusCodeContext.HttpContext;
    var statusCode = httpContext.Response.StatusCode;
    httpContext.Response.ContentType = "application/problem+json";
    var problem = new ProblemDetails
    {
        Status = statusCode,
        Title = statusCode switch
        {
            StatusCodes.Status401Unauthorized => "Unauthorized",
            StatusCodes.Status403Forbidden => "Forbidden",
            StatusCodes.Status404NotFound => "Resource not found",
            _ => "Request failed"
        },
        Instance = httpContext.Request.Path
    };
    await httpContext.Response.WriteAsync(JsonSerializer.Serialize(problem), httpContext.RequestAborted);
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();
app.UseCors("Frontend");
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.Run();

public partial class Program { }
