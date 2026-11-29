namespace TruckDriverTrips.Api.Storage;

internal static class DynamoDbSchema
{
    public const string EntityIndexName = "EntityIndex";
    public const string DriverTripIndexName = "DriverTripIndex";
    public const string UserEmailIndexName = "UserEmailIndex";

    public const string EntityTypeAttribute = "EntityType";
    public const string EntitySortKeyAttribute = "EntitySortKey";
    public const string DriverKeyAttribute = "DriverKey";
    public const string TripSortKeyAttribute = "TripSortKey";
    public const string EmailKeyAttribute = "EmailKey";
    public const string EmailSortKeyAttribute = "EmailSortKey";

    public const string TripEntityType = "TRIP";
    public const string TruckEntityType = "TRUCK";

    public static string TripSortKey(Models.Trip trip) =>
        $"{trip.Date:yyyy-MM-dd}#{trip.CreatedAtUtc.Ticks:D19}#{trip.Id:D}";

    public static string TruckSortKey(Models.Truck truck) =>
        truck.RegistrationNumber;

    public static string DriverKey(string driverId) =>
        $"DRIVER#{driverId}";

    public static string EmailKey(string email) =>
        $"EMAIL#{email.Trim().ToUpperInvariant()}";
}
