using System.Text.Json.Serialization;
using TruckDriverTrips.Api.Models;

namespace TruckDriverTrips.Api.Storage;

[JsonSerializable(typeof(Trip))]
[JsonSerializable(typeof(Truck))]
[JsonSerializable(typeof(ApplicationUser))]
internal partial class AppJsonContext : JsonSerializerContext;
