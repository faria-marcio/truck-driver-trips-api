using System.Text.Json;
using Amazon;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using TruckDriverTrips.Api.Models;

namespace TruckDriverTrips.Api.Storage;

public sealed class DynamoDbTripStore : ITripStore
{
    private readonly string _tableName;
    private readonly IAmazonDynamoDB _client;

    public DynamoDbTripStore(IConfiguration configuration)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = DynamoDbClientFactory.Create(configuration);
    }

    public async Task<IReadOnlyList<Trip>> GetAllAsync(CancellationToken cancellationToken)
    {
        var items = await DynamoDbScan.ReadAllAsync(
            _client,
            _tableName,
            "TRIP#",
            cancellationToken);

        return items
            .Select(item => JsonSerializer.Deserialize<Trip>(item["Data"].S)!)
            .ToList();
    }

    public async Task<Trip?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await _client.GetItemAsync(new GetItemRequest
        {
            TableName = _tableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"TRIP#{id:D}" }
            }
        }, cancellationToken);

        return response.Item.Count == 0
            ? null
            : JsonSerializer.Deserialize<Trip>(response.Item["Data"].S);
    }

    public async Task PutAsync(
        Trip trip,
        int? expectedVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            await _client.PutItemAsync(new PutItemRequest
            {
                TableName = _tableName,
                Item = new Dictionary<string, AttributeValue>
                {
                    ["PK"] = new() { S = $"TRIP#{trip.Id:D}" },
                    ["Version"] = new() { N = trip.Version.ToString() },
                    ["Data"] = new() { S = JsonSerializer.Serialize(trip) }
                },
                ConditionExpression = expectedVersion is null
                    ? "attribute_not_exists(#pk)"
                    : "#version = :expected",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#pk"] = "PK",
                    ["#version"] = "Version"
                },
                ExpressionAttributeValues = expectedVersion is null
                    ? null
                    : new Dictionary<string, AttributeValue>
                    {
                        [":expected"] = new() { N = expectedVersion.Value.ToString() }
                    }
            }, cancellationToken);
        }
        catch (ConditionalCheckFailedException exception)
        {
            throw new StorageConflictException(
                $"Trip '{trip.Id}' was changed or already exists.", exception);
        }
    }

    public async Task DeleteAsync(
        Guid id,
        int? expectedVersion,
        CancellationToken cancellationToken)
    {
        try
        {
            await _client.DeleteItemAsync(new DeleteItemRequest
            {
                TableName = _tableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    ["PK"] = new() { S = $"TRIP#{id:D}" }
                },
                ConditionExpression = expectedVersion is null
                    ? null
                    : "#version = :expected",
                ExpressionAttributeNames = expectedVersion is null
                    ? null
                    : new Dictionary<string, string> { ["#version"] = "Version" },
                ExpressionAttributeValues = expectedVersion is null
                    ? null
                    : new Dictionary<string, AttributeValue>
                    {
                        [":expected"] = new() { N = expectedVersion.Value.ToString() }
                    }
            }, cancellationToken);
        }
        catch (ConditionalCheckFailedException exception)
        {
            throw new StorageConflictException(
                $"Trip '{id}' was changed before it could be deleted.", exception);
        }
    }
}

public sealed class DynamoDbTruckStore : ITruckStore
{
    private readonly string _tableName;
    private readonly IAmazonDynamoDB _client;

    public DynamoDbTruckStore(IConfiguration configuration)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = DynamoDbClientFactory.Create(configuration);
    }

    public async Task<IReadOnlyList<Truck>> GetAllAsync(CancellationToken cancellationToken)
    {
        var items = await DynamoDbScan.ReadAllAsync(
            _client,
            _tableName,
            "TRUCK#",
            cancellationToken);

        return items
            .Select(item => JsonSerializer.Deserialize<Truck>(item["Data"].S)!)
            .ToList();
    }

    public async Task<Truck?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var response = await _client.GetItemAsync(new GetItemRequest
        {
            TableName = _tableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"TRUCK#{id:D}" }
            }
        }, cancellationToken);

        return response.Item.Count == 0
            ? null
            : JsonSerializer.Deserialize<Truck>(response.Item["Data"].S);
    }

    public Task PutAsync(Truck truck, CancellationToken cancellationToken)
    {
        return _client.PutItemAsync(new PutItemRequest
        {
            TableName = _tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"TRUCK#{truck.Id:D}" },
                ["Data"] = new() { S = JsonSerializer.Serialize(truck) }
            }
        }, cancellationToken);
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        return _client.DeleteItemAsync(new DeleteItemRequest
        {
            TableName = _tableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"TRUCK#{id:D}" }
            }
        }, cancellationToken);
    }

    public Task ReplaceAssignmentAsync(
        Truck? previousTruck,
        Truck truck,
        CancellationToken cancellationToken)
    {
        var actions = new List<TransactWriteItem>
        {
            new()
            {
                Put = new Put
                {
                    TableName = _tableName,
                    Item = TruckItem(truck),
                    ConditionExpression = "attribute_exists(#pk)",
                    ExpressionAttributeNames = new Dictionary<string, string>
                    {
                        ["#pk"] = "PK"
                    }
                }
            }
        };

        if (previousTruck is not null && previousTruck.Id != truck.Id)
        {
            actions.Add(new TransactWriteItem
            {
                Put = new Put
                {
                    TableName = _tableName,
                    Item = TruckItem(previousTruck),
                    ConditionExpression = "attribute_exists(#pk)",
                    ExpressionAttributeNames = new Dictionary<string, string>
                    {
                        ["#pk"] = "PK"
                    }
                }
            });
        }

        return _client.TransactWriteItemsAsync(
            new TransactWriteItemsRequest { TransactItems = actions },
            cancellationToken);
    }

    private static Dictionary<string, AttributeValue> TruckItem(Truck truck) =>
        new()
        {
            ["PK"] = new() { S = $"TRUCK#{truck.Id:D}" },
            ["Data"] = new() { S = JsonSerializer.Serialize(truck) }
        };
}

public sealed class DynamoDbUserStore : IUserStore
{
    private readonly string _tableName;
    private readonly IAmazonDynamoDB _client;

    public DynamoDbUserStore(IConfiguration configuration)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = DynamoDbClientFactory.Create(configuration);
    }

    public async Task<ApplicationUser?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var response = await _client.GetItemAsync(new GetItemRequest
        {
            TableName = _tableName,
            Key = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"USER#{id}" }
            }
        }, cancellationToken);

        return response.Item.Count == 0
            ? null
            : JsonSerializer.Deserialize<ApplicationUser>(response.Item["Data"].S);
    }

    public async Task<ApplicationUser?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var items = await DynamoDbScan.ReadAllAsync(
            _client,
            _tableName,
            "USER#",
            cancellationToken);

        foreach (var item in items)
        {
            var user = JsonSerializer.Deserialize<ApplicationUser>(item["Data"].S);
            if (string.Equals(user?.Email, email, StringComparison.OrdinalIgnoreCase))
            {
                return user;
            }
        }

        return null;
    }

    public Task PutAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        return _client.PutItemAsync(new PutItemRequest
        {
            TableName = _tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"USER#{user.Id}" },
                ["Data"] = new() { S = JsonSerializer.Serialize(user) }
            }
        }, cancellationToken);
    }
}

public sealed class DynamoDbTableInitializer
{
    public static async Task EnsureTableAsync(
        IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        using var client = DynamoDbClientFactory.Create(configuration);

        try
        {
            await client.DescribeTableAsync(tableName, cancellationToken);
            return;
        }
        catch (ResourceNotFoundException)
        {
        }

        var endpoint = configuration["AWS_ENDPOINT_URL_DYNAMODB"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            throw new InvalidOperationException(
                $"DynamoDB table '{tableName}' does not exist. Provision it through the AWS deployment infrastructure.");
        }

        await client.CreateTableAsync(new CreateTableRequest
        {
            TableName = tableName,
            AttributeDefinitions =
            [
                new AttributeDefinition { AttributeName = "PK", AttributeType = ScalarAttributeType.S }
            ],
            KeySchema =
            [
                new KeySchemaElement { AttributeName = "PK", KeyType = KeyType.HASH }
            ],
            BillingMode = BillingMode.PAY_PER_REQUEST
        }, cancellationToken);

        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                var described = await client.DescribeTableAsync(tableName, cancellationToken);
                if (described.Table.TableStatus == TableStatus.ACTIVE)
                {
                    return;
                }
            }
            catch (ResourceNotFoundException)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }

        throw new TimeoutException($"DynamoDB table '{tableName}' did not become active.");
    }
}

internal static class DynamoDbClientFactory
{
    public static IAmazonDynamoDB Create(IConfiguration configuration)
    {
        var region = configuration["AWS_REGION"] ?? "us-east-1";
        var endpoint = configuration["AWS_ENDPOINT_URL_DYNAMODB"];
        var awsConfig = new AmazonDynamoDBConfig
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(region)
        };

        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            awsConfig.ServiceURL = endpoint;
            return new AmazonDynamoDBClient(
                new BasicAWSCredentials("local", "local"),
                awsConfig);
        }

        return new AmazonDynamoDBClient(awsConfig);
    }
}

internal static class DynamoDbScan
{
    public static async Task<IReadOnlyList<Dictionary<string, AttributeValue>>> ReadAllAsync(
        IAmazonDynamoDB client,
        string tableName,
        string keyPrefix,
        CancellationToken cancellationToken)
    {
        var items = new List<Dictionary<string, AttributeValue>>();
        Dictionary<string, AttributeValue>? startKey = null;

        do
        {
            var response = await client.ScanAsync(new ScanRequest
            {
                TableName = tableName,
                ProjectionExpression = "#pk, #data",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#pk"] = "PK",
                    ["#data"] = "Data"
                },
                FilterExpression = "begins_with(#pk, :prefix)",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":prefix"] = new() { S = keyPrefix }
                },
                ExclusiveStartKey = startKey
            }, cancellationToken);

            items.AddRange(response.Items);
            startKey = response.LastEvaluatedKey is { Count: > 0 }
                ? response.LastEvaluatedKey
                : null;
        }
        while (startKey is not null);

        return items;
    }
}
