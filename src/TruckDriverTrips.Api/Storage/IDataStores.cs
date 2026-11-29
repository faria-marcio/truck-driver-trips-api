using TruckDriverTrips.Api.Models;

namespace TruckDriverTrips.Api.Storage;

public interface ITripStore
{
    Task<IReadOnlyList<Trip>> GetAllAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<Trip>> GetForDriverAsync(string driverId, CancellationToken cancellationToken);
    Task<Trip?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task PutAsync(Trip trip, int? expectedVersion, CancellationToken cancellationToken);
    Task DeleteAsync(Guid id, int? expectedVersion, CancellationToken cancellationToken);
}

public interface ITruckStore
{
    Task<IReadOnlyList<Truck>> GetAllAsync(CancellationToken cancellationToken);
    Task<Truck?> GetByRegistrationNumberAsync(string registrationNumber, CancellationToken cancellationToken);
    Task<Truck?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task PutAsync(Truck truck, CancellationToken cancellationToken);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken);
    Task ReplaceAssignmentAsync(
        Truck? previousTruck,
        Truck truck,
        CancellationToken cancellationToken);
}

public interface IUserStore
{
    Task<ApplicationUser?> GetAsync(string id, CancellationToken cancellationToken);
    Task<ApplicationUser?> GetByEmailAsync(string email, CancellationToken cancellationToken);
    Task PutAsync(ApplicationUser user, CancellationToken cancellationToken);
}

public sealed class StorageConflictException : Exception
{
    public StorageConflictException(string message) : base(message) { }
    public StorageConflictException(string message, Exception innerException)
        : base(message, innerException) { }
}
