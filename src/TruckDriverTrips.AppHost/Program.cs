using Aspire.Hosting.AWS;
using Aspire.Hosting.AWS.DynamoDB;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);

var jwtKey = builder.AddParameter("jwt-key", secret: true);
var nextAuthSecret = builder.AddParameter("nextauth-secret", secret: true);
var geoapifyApiKey = builder.Configuration["Parameters:geoapify-api-key"];
var dynamodb = builder.AddAWSDynamoDBLocal(
    "dynamodb",
    new DynamoDBLocalOptions
    {
        InMemory = false,
        SharedDb = true,
        DisableDynamoDBLocalTelemetry = true
    });

if (string.Equals(
        builder.Environment.EnvironmentName,
        "Development",
        StringComparison.OrdinalIgnoreCase))
{
    builder.AddContainer(
            "dynamodb-admin",
            "aaronshaf/dynamodb-admin",
            "5.3.4")
        .WithHttpEndpoint(targetPort: 8001, name: "http")
        .WithExternalHttpEndpoints()
        .WithEnvironment("HOST", "0.0.0.0")
        .WithEnvironment("PORT", "8001")
        .WithEnvironment(
            "DYNAMO_ENDPOINT",
            dynamodb.GetEndpoint("http", KnownNetworkIdentifiers.DefaultAspireContainerNetwork))
        .WithEnvironment("AWS_REGION", "us-east-1")
        .WithEnvironment("AWS_ACCESS_KEY_ID", "local")
        .WithEnvironment("AWS_SECRET_ACCESS_KEY", "local")
        .WithReference(dynamodb)
        .WaitFor(dynamodb)
        .WithHttpHealthCheck("/");
}

var api = builder.AddDotnetProject(
        "api",
        "../TruckDriverTrips.Api/TruckDriverTrips.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithEnvironment("DYNAMODB_TABLE_NAME", "TruckDriverTrips")
    .WithEnvironment("AWS_REGION", "us-east-1")
    .WithEnvironment("Jwt__Issuer", "truck-driver-trips-local")
    .WithEnvironment("Jwt__Audience", "truck-driver-trips-local")
    .WithEnvironment("Jwt__Key", jwtKey)
    .WithEnvironment("Jwt__AccessTokenMinutes", "60")
    .WithReference(dynamodb)
    .WaitFor(dynamodb)
    .WithHttpHealthCheck("/health");

if (!string.IsNullOrWhiteSpace(geoapifyApiKey))
{
    api.WithEnvironment(
        "Geoapify__ApiKey",
        builder.AddParameter("geoapify-api-key", secret: true));
}

var frontendPath = FindFrontendPath(
    builder.AppHostDirectory,
    builder.Configuration["Frontend:Path"]);

var frontend = builder.AddNextJsApp("frontend", frontendPath)
    .WithEnvironment("NEXT_PUBLIC_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WithEnvironment("NEXT_PUBLIC_AUTH_MODE", "local")
    .WithEnvironment("NEXT_PUBLIC_LOCAL_AUTH", "true")
    .WithEnvironment("AUTH_MODE", "local")
    .WithEnvironment("LOCAL_AUTH", "true")
    .WithEnvironment("NEXTAUTH_SECRET", nextAuthSecret)
    .WithReference(api)
    .WaitFor(api);

frontend.WithEnvironment("NEXTAUTH_URL", frontend.GetEndpoint("http"));
api.WithEnvironment("Cors__AllowedOrigins__0", frontend.GetEndpoint("http"));

await builder.Build().RunAsync();

static string FindFrontendPath(string appHostDirectory, string? configuredPath)
{
    if (!string.IsNullOrWhiteSpace(configuredPath))
    {
        var path = Path.GetFullPath(configuredPath, appHostDirectory);
        ValidateFrontendPath(path);
        return path;
    }

    var candidates = new List<string>();
    var current = new DirectoryInfo(appHostDirectory);

    while (current is not null)
    {
        var candidate = Path.Combine(current.FullName, "truck-driver-trips-web");
        if (Directory.Exists(candidate))
        {
            if (File.Exists(Path.Combine(candidate, "package.json")))
            {
                candidates.Add(candidate);
            }
        }

        current = current.Parent;
    }

    var distinctCandidates = candidates
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    if (distinctCandidates.Length == 1)
    {
        return distinctCandidates[0];
    }

    if (distinctCandidates.Length > 1)
    {
        throw new InvalidOperationException(
            "Multiple sibling frontend checkouts were found. Set the 'Frontend:Path' " +
            "configuration value to the intended checkout.");
    }

    throw new DirectoryNotFoundException(
        $"Could not find the sibling frontend repository 'truck-driver-trips-web' while searching from '{appHostDirectory}'. " +
        "Place it beside the repository root or set the 'Frontend:Path' configuration value.");
}

static void ValidateFrontendPath(string path)
{
    if (!Directory.Exists(path) ||
        !File.Exists(Path.Combine(path, "package.json")))
    {
        throw new DirectoryNotFoundException(
            $"The configured frontend path '{path}' does not exist or does not contain package.json.");
    }
}
