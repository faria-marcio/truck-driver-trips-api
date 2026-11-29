using Amazon.DynamoDBv2;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using TruckDriverTrips.Api.Infrastructure;
using TruckDriverTrips.Api.Options;
using TruckDriverTrips.Api.Services;
using TruckDriverTrips.Api.Storage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.Configure<GeoapifyOptions>(
    builder.Configuration.GetSection(GeoapifyOptions.SectionName));

var isTesting = builder.Environment.IsEnvironment("Testing");
var tableName = builder.Configuration["DYNAMODB_TABLE_NAME"];

if (!isTesting)
{
    if (string.IsNullOrWhiteSpace(tableName))
    {
        throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
    }

    builder.Services.AddSingleton<ITripStore, DynamoDbTripStore>();
    builder.Services.AddSingleton<ITruckStore, DynamoDbTruckStore>();
    builder.Services.AddSingleton<IUserStore, DynamoDbUserStore>();
    builder.Services.AddSingleton<IAmazonDynamoDB>(
        DynamoDbClientFactory.Create(builder.Configuration));
    builder.Services.AddHealthChecks()
        .AddCheck<DynamoDbHealthCheck>("dynamodb");
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, LocalAuthService>();

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration is required.");
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = signingKey,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 1024;
});

var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>()
    ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod();
        }
    });
});

builder.Services.AddHttpClient<ICitySearchService, GeoapifyCitySearchService>(client =>
{
    client.BaseAddress = new Uri("https://api.geoapify.com/");
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("TruckDriverTrips/1.0");
});
builder.Services.AddScoped<ITripService, TripService>();
builder.Services.AddScoped<ITruckService, TruckService>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

if (!isTesting)
{
    await DynamoDbTableInitializer.EnsureTableAsync(
        app.Configuration,
        app.Services.GetRequiredService<IAmazonDynamoDB>(),
        app.Lifetime.ApplicationStopping);
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapDefaultEndpoints();
app.Run();

public partial class Program;
