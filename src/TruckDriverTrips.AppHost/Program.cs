using Aspire.Hosting.AWS;
using Aspire.Hosting.AWS.DynamoDB;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

var builder = DistributedApplication.CreateBuilder(args);

var jwtKey = builder.AddParameter("jwt-key", secret: true);
var nextAuthSecret = builder.AddParameter("nextauth-secret", secret: true);
var geoapifyApiKey = builder.Configuration["Parameters:geoapify-api-key"] ?? string.Empty;
var dynamodb = builder.AddAWSDynamoDBLocal(
    "dynamodb",
    new DynamoDBLocalOptions
    {
        InMemory = false,
        SharedDb = true,
        DisableDynamoDBLocalTelemetry = true
    });
var dynamodbAdmin = builder.AddContainer(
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
    .WithEnvironment("Geoapify__ApiKey", geoapifyApiKey)
    .WithReference(dynamodb)
    .WaitFor(dynamodb);

var frontendPath = FindFrontendPath(builder.AppHostDirectory);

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

static string FindFrontendPath(string appHostDirectory)
{
    var candidates = new List<string>();
    var worktreeCandidates = new List<string>();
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

            foreach (var worktree in Directory.EnumerateDirectories(candidate))
            {
                if (File.Exists(Path.Combine(worktree, "package.json")) &&
                    (File.Exists(Path.Combine(worktree, ".git")) ||
                     Directory.Exists(Path.Combine(worktree, ".git"))))
                {
                    worktreeCandidates.Add(worktree);
                }
            }
        }

        current = current.Parent;
    }

    var preferredWorktree = worktreeCandidates
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderByDescending(candidate =>
            Directory.GetLastWriteTimeUtc(candidate))
        .FirstOrDefault();

    if (preferredWorktree is not null) return preferredWorktree;

    var preferredCandidate = candidates
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .FirstOrDefault(candidate =>
            string.Equals(
                Directory.GetParent(candidate)?.Name,
                "repos",
                StringComparison.OrdinalIgnoreCase));

    if (preferredCandidate is not null) return preferredCandidate;
    if (candidates.Count > 0) return candidates[0];

    throw new DirectoryNotFoundException(
        $"Could not find the sibling frontend repository 'truck-driver-trips-web' while searching from '{appHostDirectory}'. " +
        "Place it beside the repository root or update the AppHost path resolution.");
}