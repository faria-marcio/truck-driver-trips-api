namespace TruckDriverTrips.Api.Tests;

public sealed class AppHostResourceTests
{
    [Fact]
    public void AppHost_DefinesPinnedDynamoDbAdminResource()
    {
        var appHostDirectory = FindDirectoryContaining("aspire.config.json");
        var programPath = Path.Combine(
            appHostDirectory,
            "src",
            "TruckDriverTrips.AppHost",
            "Program.cs");
        var program = File.ReadAllText(programPath);

        Assert.Contains("AddContainer(", program);
        Assert.Contains("\"dynamodb-admin\"", program);
        Assert.Contains("\"aaronshaf/dynamodb-admin\"", program);
        Assert.Contains("\"5.3.4\"", program);
        Assert.Contains("targetPort: 8001", program);
        Assert.Contains("KnownNetworkIdentifiers.DefaultAspireContainerNetwork", program);
        Assert.Contains(".WaitFor(dynamodb)", program);
        Assert.Contains(".WithHttpHealthCheck(\"/health\")", program);
        Assert.Contains("builder.Environment.EnvironmentName", program);
        Assert.Contains("\"Development\"", program);
        Assert.Contains("builder.AddParameter(\"geoapify-api-key\", secret: true)", program);
        Assert.Contains("Frontend:Path", program);
        Assert.DoesNotContain("OrderByDescending(candidate =>", program);
    }

    private static string FindDirectoryContaining(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, fileName)))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not find the repository directory containing '{fileName}'.");
    }
}
