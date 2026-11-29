using TruckDriverTrips.Api.Dtos.Trucks;
using TruckDriverTrips.Api.Infrastructure;
using TruckDriverTrips.Api.Models;
using TruckDriverTrips.Api.Storage;

namespace TruckDriverTrips.Api.Services;

public sealed class TruckService(
    ITruckStore truckStore,
    IUserStore userStore,
    TimeProvider timeProvider) : ITruckService
{
    private readonly TimeProvider _timeProvider = timeProvider;
    public async Task<IReadOnlyList<TruckResponse>> GetTrucksAsync(
        bool includeRetired,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var trucks = await truckStore.GetAllAsync(cancellationToken);
        var filtered = trucks.Where(x => isAdmin && includeRetired || x.IsActive);
        var ordered = filtered.OrderBy(x => x.RegistrationNumber).ToList();
        return await Task.WhenAll(ordered.Select(truck =>
            ToResponseAsync(truck, cancellationToken)));
    }

    public async Task<TruckResponse?> GetTruckAsync(
        Guid id,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var truck = await truckStore.GetAsync(id, cancellationToken);
        if (truck is null || (!isAdmin && !truck.IsActive))
        {
            return null;
        }

        return await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<TruckResponse> CreateTruckAsync(
        TruckCreateRequest request,
        CancellationToken cancellationToken)
    {
        var registrationNumber = NormalizeRegistrationNumber(request.RegistrationNumber);
        if (await truckStore.GetByRegistrationNumberAsync(
                registrationNumber,
                cancellationToken) is not null)
        {
            throw new TruckConflictException(
                $"A truck with registration number '{registrationNumber}' already exists.");
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var truck = new Truck
        {
            Id = Guid.NewGuid(),
            RegistrationNumber = registrationNumber,
            Make = NormalizeOptional(request.Make),
            Model = NormalizeOptional(request.Model),
            IsActive = true,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow
        };
        await truckStore.PutAsync(truck, cancellationToken);
        return await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<TruckResponse?> UpdateTruckAsync(
        Guid id,
        TruckUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var truck = await truckStore.GetAsync(id, cancellationToken);
        if (truck is null)
        {
            return null;
        }

        var registrationNumber = NormalizeRegistrationNumber(request.RegistrationNumber);
        var existingTruck = await truckStore.GetByRegistrationNumberAsync(
            registrationNumber,
            cancellationToken);
        if (existingTruck is not null && existingTruck.Id != id)
        {
            throw new TruckConflictException(
                $"A truck with registration number '{registrationNumber}' already exists.");
        }

        truck.RegistrationNumber = registrationNumber;
        truck.Make = NormalizeOptional(request.Make);
        truck.Model = NormalizeOptional(request.Model);

        if (request.IsActive is false)
        {
            Retire(truck);
        }
        else if (request.IsActive is true)
        {
            truck.IsActive = true;
            truck.RetiredAtUtc = null;
        }

        truck.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await truckStore.PutAsync(truck, cancellationToken);
        return await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<TruckResponse?> RetireTruckAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var truck = await truckStore.GetAsync(id, cancellationToken);
        if (truck is null)
        {
            return null;
        }

        if (truck.IsActive)
        {
            Retire(truck);
            truck.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            await truckStore.PutAsync(truck, cancellationToken);
        }

        return await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<TruckResponse?> GetCurrentAssignmentAsync(
        string driverId,
        CancellationToken cancellationToken)
    {
        var truck = (await truckStore.GetAllAsync(cancellationToken))
            .FirstOrDefault(x => x.AssignedDriverId == driverId && x.IsActive);
        return truck is null
            ? null
            : await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<TruckResponse?> AssignTruckToDriverAsync(
        string driverId,
        Guid? truckId,
        CancellationToken cancellationToken)
    {
        var driver = await userStore.GetAsync(driverId, cancellationToken);
        if (driver is null)
        {
            throw new DriverNotFoundException(driverId);
        }
        if (!string.Equals(driver.Role, IdentitySeed.DriverRole, StringComparison.Ordinal))
        {
            throw new TruckConflictException("Only users with the Driver role may receive a truck assignment.");
        }

        var currentTrucks = await truckStore.GetAllAsync(cancellationToken);
        var currentAssignment = currentTrucks
            .FirstOrDefault(x => x.AssignedDriverId == driverId);

        if (truckId is null)
        {
            if (currentAssignment is not null)
            {
                currentAssignment.AssignedDriverId = null;
                currentAssignment.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
                await truckStore.ReplaceAssignmentAsync(null, currentAssignment, cancellationToken);
            }

            return null;
        }

        var truck = await truckStore.GetAsync(truckId.Value, cancellationToken);
        if (truck is null)
        {
            throw new TruckNotFoundException(truckId.Value);
        }
        if (!truck.IsActive)
        {
            throw new TruckConflictException("A retired truck cannot be assigned.");
        }

        if (currentAssignment is not null && currentAssignment.Id != truck.Id)
        {
            currentAssignment.AssignedDriverId = null;
            currentAssignment.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        }

        truck.AssignedDriverId = driverId;
        truck.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        await truckStore.ReplaceAssignmentAsync(currentAssignment, truck, cancellationToken);
        return await ToResponseAsync(truck, cancellationToken);
    }

    public async Task<bool> ClearTruckAssignmentAsync(
        Guid truckId,
        CancellationToken cancellationToken)
    {
        var truck = await truckStore.GetAsync(truckId, cancellationToken);
        if (truck is null)
        {
            return false;
        }

        if (truck.AssignedDriverId is not null)
        {
            truck.AssignedDriverId = null;
            truck.UpdatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
            await truckStore.PutAsync(truck, cancellationToken);
        }

        return true;
    }

    public static string NormalizeRegistrationNumber(string value) =>
        value.Trim().ToUpperInvariant();

    private async Task<TruckResponse> ToResponseAsync(
        Truck truck,
        CancellationToken cancellationToken)
    {
        ApplicationUser? assignedDriver = null;
        if (!string.IsNullOrWhiteSpace(truck.AssignedDriverId))
        {
            assignedDriver = await userStore.GetAsync(truck.AssignedDriverId, cancellationToken);
        }

        return new TruckResponse(
            truck.Id,
            truck.RegistrationNumber,
            truck.Make,
            truck.Model,
            truck.IsActive,
            truck.RetiredAtUtc,
            truck.AssignedDriverId,
            assignedDriver?.Name,
            truck.CreatedAtUtc,
            truck.UpdatedAtUtc);
    }

    private void Retire(Truck truck)
    {
        truck.IsActive = false;
        truck.RetiredAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        truck.AssignedDriverId = null;
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class TruckNotFoundException : Exception
{
    public TruckNotFoundException(Guid truckId)
        : base($"Truck '{truckId}' was not found.") { }
}

public sealed class DriverNotFoundException : Exception
{
    public DriverNotFoundException(string driverId)
        : base($"Driver '{driverId}' was not found.") { }
}

public sealed class TruckConflictException : Exception
{
    public TruckConflictException(string message) : base(message) { }
}
