using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace TruckDriverTrips.Api.Storage;

internal sealed class DynamoDbHealthCheck(
    IConfiguration configuration,
    IAmazonDynamoDB client) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var tableName = configuration["DYNAMODB_TABLE_NAME"];
        if (string.IsNullOrWhiteSpace(tableName))
        {
            return HealthCheckResult.Unhealthy("DYNAMODB_TABLE_NAME is not configured.");
        }

        try
        {
            var response = await client.DescribeTableAsync(tableName, cancellationToken);

            return string.Equals(response.Table.TableStatus, "ACTIVE", StringComparison.Ordinal)
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy(
                    $"DynamoDB table '{tableName}' is {response.Table.TableStatus}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy(
                $"DynamoDB table '{tableName}' could not be checked.",
                exception);
        }
    }
}
