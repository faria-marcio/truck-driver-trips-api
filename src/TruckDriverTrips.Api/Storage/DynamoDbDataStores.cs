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

    public DynamoDbTripStore(IConfiguration configuration, IAmazonDynamoDB client)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = client;
    }

    public async Task<IReadOnlyList<Trip>> GetAllAsync(CancellationToken cancellationToken)
    {
        var items = await DynamoDbQuery.ReadAllAsync(
            _client,
            new QueryRequest
            {
                TableName = _tableName,
                IndexName = DynamoDbSchema.EntityIndexName,
                KeyConditionExpression = "#type = :type",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#type"] = DynamoDbSchema.EntityTypeAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":type"] = new() { S = DynamoDbSchema.TripEntityType }
                }
            },
            cancellationToken);

        return items
            .Select(item => JsonSerializer.Deserialize(item["Data"].S, AppJsonContext.Default.Trip)!)
            .ToList();
    }

    public async Task<IReadOnlyList<Trip>> GetForDriverAsync(
        string driverId,
        CancellationToken cancellationToken)
    {
        var items = await DynamoDbQuery.ReadAllAsync(
            _client,
            new QueryRequest
            {
                TableName = _tableName,
                IndexName = DynamoDbSchema.DriverTripIndexName,
                KeyConditionExpression = "#driver = :driver",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#driver"] = DynamoDbSchema.DriverKeyAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":driver"] = new() { S = DynamoDbSchema.DriverKey(driverId) }
                }
            },
            cancellationToken);

        return items
            .Select(item => JsonSerializer.Deserialize(item["Data"].S, AppJsonContext.Default.Trip)!)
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
            : JsonSerializer.Deserialize(response.Item["Data"].S, AppJsonContext.Default.Trip);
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
                    [DynamoDbSchema.EntityTypeAttribute] = new() { S = DynamoDbSchema.TripEntityType },
                    [DynamoDbSchema.EntitySortKeyAttribute] = new() { S = DynamoDbSchema.TripSortKey(trip) },
                    [DynamoDbSchema.DriverKeyAttribute] = new() { S = DynamoDbSchema.DriverKey(trip.DriverId) },
                    [DynamoDbSchema.TripSortKeyAttribute] = new() { S = DynamoDbSchema.TripSortKey(trip) },
                    ["Data"] = new() { S = JsonSerializer.Serialize(trip, AppJsonContext.Default.Trip) }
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

    public DynamoDbTruckStore(IConfiguration configuration, IAmazonDynamoDB client)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = client;
    }

    public async Task<IReadOnlyList<Truck>> GetAllAsync(CancellationToken cancellationToken)
    {
        var items = await DynamoDbQuery.ReadAllAsync(
            _client,
            new QueryRequest
            {
                TableName = _tableName,
                IndexName = DynamoDbSchema.EntityIndexName,
                KeyConditionExpression = "#type = :type",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#type"] = DynamoDbSchema.EntityTypeAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":type"] = new() { S = DynamoDbSchema.TruckEntityType }
                }
            },
            cancellationToken);

        return items
            .Select(item => JsonSerializer.Deserialize(item["Data"].S, AppJsonContext.Default.Truck)!)
            .ToList();
    }

    public async Task<Truck?> GetByRegistrationNumberAsync(
        string registrationNumber,
        CancellationToken cancellationToken)
    {
        var items = await DynamoDbQuery.ReadAllAsync(
            _client,
            new QueryRequest
            {
                TableName = _tableName,
                IndexName = DynamoDbSchema.EntityIndexName,
                KeyConditionExpression = "#type = :type AND #sort = :sort",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#type"] = DynamoDbSchema.EntityTypeAttribute,
                    ["#sort"] = DynamoDbSchema.EntitySortKeyAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":type"] = new() { S = DynamoDbSchema.TruckEntityType },
                    [":sort"] = new() { S = registrationNumber }
                }
            },
            cancellationToken);

        return items.Count == 0
            ? null
            : JsonSerializer.Deserialize(items[0]["Data"].S, AppJsonContext.Default.Truck);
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
            : JsonSerializer.Deserialize(response.Item["Data"].S, AppJsonContext.Default.Truck);
    }

    public Task PutAsync(Truck truck, CancellationToken cancellationToken)
    {
        return _client.PutItemAsync(new PutItemRequest
        {
            TableName = _tableName,
            Item = new Dictionary<string, AttributeValue>
            {
                ["PK"] = new() { S = $"TRUCK#{truck.Id:D}" },
                [DynamoDbSchema.EntityTypeAttribute] = new() { S = DynamoDbSchema.TruckEntityType },
                [DynamoDbSchema.EntitySortKeyAttribute] = new() { S = DynamoDbSchema.TruckSortKey(truck) },
                ["Data"] = new() { S = JsonSerializer.Serialize(truck, AppJsonContext.Default.Truck) }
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
            [DynamoDbSchema.EntityTypeAttribute] = new() { S = DynamoDbSchema.TruckEntityType },
            [DynamoDbSchema.EntitySortKeyAttribute] = new() { S = DynamoDbSchema.TruckSortKey(truck) },
            ["Data"] = new() { S = JsonSerializer.Serialize(truck, AppJsonContext.Default.Truck) }
        };
}

public sealed class DynamoDbUserStore : IUserStore
{
    private readonly string _tableName;
    private readonly IAmazonDynamoDB _client;

    public DynamoDbUserStore(IConfiguration configuration, IAmazonDynamoDB client)
    {
        _tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");
        _client = client;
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
            : JsonSerializer.Deserialize(response.Item["Data"].S, AppJsonContext.Default.ApplicationUser);
    }

    public async Task<ApplicationUser?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var items = await DynamoDbQuery.ReadAllAsync(
            _client,
            new QueryRequest
            {
                TableName = _tableName,
                IndexName = DynamoDbSchema.UserEmailIndexName,
                KeyConditionExpression = "#email = :email",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    ["#email"] = DynamoDbSchema.EmailKeyAttribute
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":email"] = new() { S = DynamoDbSchema.EmailKey(email) }
                }
            },
            cancellationToken);

        foreach (var item in items)
        {
            var user = JsonSerializer.Deserialize(item["Data"].S, AppJsonContext.Default.ApplicationUser);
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
                [DynamoDbSchema.EmailKeyAttribute] = new() { S = DynamoDbSchema.EmailKey(user.Email) },
                [DynamoDbSchema.EmailSortKeyAttribute] = new() { S = user.Id },
                ["Data"] = new() { S = JsonSerializer.Serialize(user, AppJsonContext.Default.ApplicationUser) }
            }
        }, cancellationToken);
    }
}

public sealed class DynamoDbTableInitializer
{
    public static async Task EnsureTableAsync(
        IConfiguration configuration,
        IAmazonDynamoDB client,
        CancellationToken cancellationToken)
    {
        var tableName = configuration["DYNAMODB_TABLE_NAME"]
            ?? throw new InvalidOperationException("DYNAMODB_TABLE_NAME is required.");

        try
        {
            var existing = await client.DescribeTableAsync(tableName, cancellationToken);
            EnsureRequiredIndexes(existing.Table);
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
                new AttributeDefinition { AttributeName = "PK", AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.EntityTypeAttribute, AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.EntitySortKeyAttribute, AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.DriverKeyAttribute, AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.TripSortKeyAttribute, AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.EmailKeyAttribute, AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = DynamoDbSchema.EmailSortKeyAttribute, AttributeType = ScalarAttributeType.S }
            ],
            KeySchema =
            [
                new KeySchemaElement { AttributeName = "PK", KeyType = KeyType.HASH }
            ],
            GlobalSecondaryIndexes =
            [
                new GlobalSecondaryIndex
                {
                    IndexName = DynamoDbSchema.EntityIndexName,
                    KeySchema =
                    [
                        new KeySchemaElement { AttributeName = DynamoDbSchema.EntityTypeAttribute, KeyType = KeyType.HASH },
                        new KeySchemaElement { AttributeName = DynamoDbSchema.EntitySortKeyAttribute, KeyType = KeyType.RANGE }
                    ],
                    Projection = new Projection { ProjectionType = "ALL" }
                },
                new GlobalSecondaryIndex
                {
                    IndexName = DynamoDbSchema.DriverTripIndexName,
                    KeySchema =
                    [
                        new KeySchemaElement { AttributeName = DynamoDbSchema.DriverKeyAttribute, KeyType = KeyType.HASH },
                        new KeySchemaElement { AttributeName = DynamoDbSchema.TripSortKeyAttribute, KeyType = KeyType.RANGE }
                    ],
                    Projection = new Projection { ProjectionType = "ALL" }
                },
                new GlobalSecondaryIndex
                {
                    IndexName = DynamoDbSchema.UserEmailIndexName,
                    KeySchema =
                    [
                        new KeySchemaElement { AttributeName = DynamoDbSchema.EmailKeyAttribute, KeyType = KeyType.HASH },
                        new KeySchemaElement { AttributeName = DynamoDbSchema.EmailSortKeyAttribute, KeyType = KeyType.RANGE }
                    ],
                    Projection = new Projection { ProjectionType = "ALL" }
                }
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
                    EnsureRequiredIndexes(described.Table);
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

    private static void EnsureRequiredIndexes(TableDescription table)
    {
        var indexes = table.GlobalSecondaryIndexes?
            .Select(index => index.IndexName)
            .ToHashSet(StringComparer.Ordinal)
            ?? [];
        var missing = new[]
        {
            DynamoDbSchema.EntityIndexName,
            DynamoDbSchema.DriverTripIndexName,
            DynamoDbSchema.UserEmailIndexName
        }.Where(index => !indexes.Contains(index)).ToArray();

        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"DynamoDB table is missing required global secondary indexes: {string.Join(", ", missing)}. " +
                "Update the deployed table schema before starting the API.");
        }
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

internal static class DynamoDbQuery
{
    public static async Task<IReadOnlyList<Dictionary<string, AttributeValue>>> ReadAllAsync(
        IAmazonDynamoDB client,
        QueryRequest request,
        CancellationToken cancellationToken)
    {
        var items = new List<Dictionary<string, AttributeValue>>();
        Dictionary<string, AttributeValue>? startKey = null;

        do
        {
            request.ExclusiveStartKey = startKey;
            var response = await client.QueryAsync(request, cancellationToken);

            items.AddRange(response.Items);
            startKey = response.LastEvaluatedKey is { Count: > 0 }
                ? response.LastEvaluatedKey
                : null;
        }
        while (startKey is not null);

        return items;
    }
}
