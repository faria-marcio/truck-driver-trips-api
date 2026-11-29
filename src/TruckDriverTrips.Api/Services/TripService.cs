using TruckDriverTrips.Api.Dtos.Trips;
using TruckDriverTrips.Api.Models;
using TruckDriverTrips.Api.Storage;

namespace TruckDriverTrips.Api.Services;

public sealed class TripService(
    ITripStore tripStore,
    ITruckStore truckStore) : ITripService
{
    private const int DefaultPageSize = 50;

    public async Task<IReadOnlyList<TripResponse>> GetTripsAsync(
        TripQueryRequest query,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trips = await GetAuthorizedTripsAsync(query, currentUserId, isAdmin, cancellationToken);
        trips = trips
            .OrderByDescending(x => x.Date)
            .ThenByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .ToList();

        if (query.Page.HasValue || query.PageSize.HasValue)
        {
            var page = query.Page ?? 1;
            var pageSize = query.PageSize ?? DefaultPageSize;
            trips = trips
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();
        }

        return await Task.WhenAll(trips.Select(trip =>
            ToResponseAsync(trip, cancellationToken)));
    }

    public async Task<TripResponse?> GetTripAsync(
        Guid id,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trip = await tripStore.GetAsync(id, cancellationToken);
        if (trip is null || (!isAdmin && trip.DriverId != currentUserId))
        {
            return null;
        }

        return await ToResponseAsync(trip, cancellationToken);
    }

    public async Task<TripResponse> CreateTripAsync(
        TripUpsertRequest request,
        string currentUserId,
        CancellationToken cancellationToken)
    {
        var truckId = await ResolveTruckIdAsync(
            request.TruckId,
            currentUserId,
            existingTruckId: null,
            cancellationToken);

        var utcNow = DateTime.UtcNow;
        var trip = new Trip
        {
            Id = Guid.NewGuid(),
            DriverId = currentUserId,
            TruckId = truckId,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
            Version = 1
        };

        ApplyEditableFields(trip, request, truckId);
        await tripStore.PutAsync(trip, expectedVersion: null, cancellationToken);
        return await ToResponseAsync(trip, cancellationToken);
    }

    public async Task<TripResponse?> UpdateTripAsync(
        Guid id,
        TripUpsertRequest request,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trip = await tripStore.GetAsync(id, cancellationToken);
        if (trip is null || (!isAdmin && trip.DriverId != currentUserId))
        {
            return null;
        }

        var truckId = await ResolveTruckIdAsync(
            request.TruckId,
            currentUserId,
            trip.TruckId,
            cancellationToken);

        ApplyEditableFields(trip, request, truckId);
        trip.UpdatedAtUtc = DateTime.UtcNow;
        trip.Version++;
        await tripStore.PutAsync(trip, expectedVersion: trip.Version - 1, cancellationToken);
        return await ToResponseAsync(trip, cancellationToken);
    }

    public async Task<bool> DeleteTripAsync(
        Guid id,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trip = await tripStore.GetAsync(id, cancellationToken);
        if (trip is null || (!isAdmin && trip.DriverId != currentUserId))
        {
            return false;
        }

        await tripStore.DeleteAsync(id, expectedVersion: trip.Version, cancellationToken);
        return true;
    }

    public async Task<TripSummaryResponse> GetSummaryAsync(
        TripQueryRequest query,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trips = await GetAuthorizedTripsAsync(query, currentUserId, isAdmin, cancellationToken);
        var count = trips.Count;
        var totalDistance = trips.Sum(x => x.DistanceKm);
        var totalCommission = trips.Sum(x => x.CommissionAmount);
        var commissionPerKm = totalDistance == 0
            ? 0
            : totalCommission / totalDistance;

        return new TripSummaryResponse(
            count,
            totalDistance,
            totalCommission,
            commissionPerKm);
    }

    private async Task<List<Trip>> GetAuthorizedTripsAsync(
        TripQueryRequest query,
        string currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trips = await tripStore.GetAllAsync(cancellationToken);
        var filtered = trips.AsEnumerable();

        if (!isAdmin)
        {
            filtered = filtered.Where(x => x.DriverId == currentUserId);
        }
        if (query.From.HasValue)
        {
            filtered = filtered.Where(x => x.Date >= query.From.Value);
        }
        if (query.To.HasValue)
        {
            filtered = filtered.Where(x => x.Date <= query.To.Value);
        }
        if (!string.IsNullOrWhiteSpace(query.TruckId))
        {
            var identifier = query.TruckId.Trim();
            if (Guid.TryParse(identifier, out var truckId))
            {
                filtered = filtered.Where(x => x.TruckId == truckId);
            }
            else
            {
                var registrationNumber = TruckService.NormalizeRegistrationNumber(identifier);
                var trucks = await truckStore.GetAllAsync(cancellationToken);
                var truck = trucks.FirstOrDefault(x =>
                    string.Equals(x.RegistrationNumber, registrationNumber, StringComparison.OrdinalIgnoreCase));
                filtered = truck is null
                    ? []
                    : filtered.Where(x => x.TruckId == truck.Id);
            }
        }

        return filtered.ToList();
    }

    private async Task<Guid> ResolveTruckIdAsync(
        string? truckIdentifier,
        string currentUserId,
        Guid? existingTruckId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(truckIdentifier))
        {
            if (existingTruckId.HasValue)
            {
                return existingTruckId.Value;
            }

            var trucks = await truckStore.GetAllAsync(cancellationToken);
            var assignedTruck = trucks.FirstOrDefault(x =>
                x.AssignedDriverId == currentUserId && x.IsActive);
            return assignedTruck?.Id
                ?? throw new TripValidationException(
                    "TruckId is required when the authenticated driver has no active truck assignment.");
        }

        var identifier = truckIdentifier.Trim();
        Truck? truck;
        if (Guid.TryParse(identifier, out var truckId))
        {
            truck = await truckStore.GetAsync(truckId, cancellationToken);
        }
        else
        {
            var registrationNumber = TruckService.NormalizeRegistrationNumber(identifier);
            truck = (await truckStore.GetAllAsync(cancellationToken))
                .FirstOrDefault(x =>
                    string.Equals(x.RegistrationNumber, registrationNumber, StringComparison.OrdinalIgnoreCase));
        }

        if (truck is null)
        {
            throw new TripValidationException(
                $"TruckId '{identifier}' does not identify an existing truck.");
        }
        if (!truck.IsActive && truck.Id != existingTruckId)
        {
            throw new TripConflictException("A retired truck cannot be used for a new trip assignment.");
        }

        return truck.Id;
    }

    private async Task<TripResponse> ToResponseAsync(
        Trip trip,
        CancellationToken cancellationToken)
    {
        var truck = await truckStore.GetAsync(trip.TruckId, cancellationToken);
        return new TripResponse(
            trip.Id,
            trip.Date,
            trip.TruckId,
            truck?.RegistrationNumber ?? string.Empty,
            trip.StartKm,
            trip.EndKm,
            trip.DistanceKm,
            trip.PickupLocation,
            trip.DropoffLocation,
            trip.CommissionAmount,
            trip.BolNumber,
            trip.FuelCostAmount,
            trip.WaitTimeMinutes,
            trip.Notes,
            trip.DriverId,
            trip.CreatedAtUtc,
            trip.UpdatedAtUtc,
            trip.Version);
    }

    private static void ApplyEditableFields(
        Trip trip,
        TripUpsertRequest request,
        Guid truckId)
    {
        trip.Date = request.Date!.Value;
        trip.TruckId = truckId;
        trip.StartKm = request.StartKm;
        trip.EndKm = request.EndKm;
        trip.DistanceKm = request.EndKm - request.StartKm;
        trip.PickupLocation = request.PickupLocation.Trim();
        trip.DropoffLocation = request.DropoffLocation.Trim();
        trip.CommissionAmount = request.CommissionAmount;
        trip.BolNumber = string.IsNullOrWhiteSpace(request.BolNumber)
            ? null
            : request.BolNumber.Trim();
        trip.FuelCostAmount = request.FuelCostAmount;
        trip.WaitTimeMinutes = request.WaitTimeMinutes;
        trip.Notes = string.IsNullOrWhiteSpace(request.Notes)
            ? null
            : request.Notes.Trim();
    }
}

public sealed class TripValidationException : Exception
{
    public TripValidationException(string message) : base(message) { }
}

public sealed class TripConflictException : Exception
{
    public TripConflictException(string message) : base(message) { }
}
