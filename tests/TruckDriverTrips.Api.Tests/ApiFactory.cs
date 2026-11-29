using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TruckDriverTrips.Api.Models;
using TruckDriverTrips.Api.Services;
using TruckDriverTrips.Api.Storage;

namespace TruckDriverTrips.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly TestTripStore _tripStore = new();
    private readonly TestTruckStore _truckStore = new();
    private readonly TestUserStore _userStore = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ITripStore>();
            services.RemoveAll<ITruckStore>();
            services.RemoveAll<IUserStore>();
            services.AddSingleton<ITripStore>(_tripStore);
            services.AddSingleton<ITruckStore>(_truckStore);
            services.AddSingleton<IUserStore>(_userStore);
        });
    }

    public async Task PromoteToAdminAsync(string userId)
    {
        using var scope = Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
        await authService.PromoteToAdminAsync(userId, CancellationToken.None);
    }

    public async Task<Guid> EnsureActiveTruckAsync(string registrationNumber)
    {
        var normalizedRegistrationNumber = registrationNumber.Trim().ToUpperInvariant();
        var existing = (await _truckStore.GetAllAsync(CancellationToken.None))
            .SingleOrDefault(x =>
                string.Equals(x.RegistrationNumber, normalizedRegistrationNumber, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            return existing.Id;
        }

        var truck = new Truck
        {
            Id = Guid.NewGuid(),
            RegistrationNumber = normalizedRegistrationNumber,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        await _truckStore.PutAsync(truck, CancellationToken.None);
        return truck.Id;
    }

    private sealed class TestTripStore : ITripStore
    {
        private readonly ConcurrentDictionary<Guid, Trip> _trips = new();

        public Task<IReadOnlyList<Trip>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Trip>>(_trips.Values.Select(Clone).ToList());

        public Task<IReadOnlyList<Trip>> GetForDriverAsync(
            string driverId,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Trip>>(
                _trips.Values.Where(trip => trip.DriverId == driverId).Select(Clone).ToList());

        public Task<Trip?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_trips.TryGetValue(id, out var trip) ? Clone(trip) : null);

        public Task PutAsync(
            Trip trip,
            int? expectedVersion,
            CancellationToken cancellationToken)
        {
            if (expectedVersion is not null &&
                (!_trips.TryGetValue(trip.Id, out var existing) ||
                 existing.Version != expectedVersion))
            {
                throw new StorageConflictException("Trip version conflict.");
            }

            _trips[trip.Id] = Clone(trip);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(
            Guid id,
            int? expectedVersion,
            CancellationToken cancellationToken)
        {
            if (expectedVersion is not null &&
                (!_trips.TryGetValue(id, out var existing) ||
                 existing.Version != expectedVersion))
            {
                throw new StorageConflictException("Trip version conflict.");
            }

            _trips.TryRemove(id, out _);
            return Task.CompletedTask;
        }

        private static Trip Clone(Trip trip) =>
            JsonSerializer.Deserialize<Trip>(JsonSerializer.Serialize(trip))!;
    }

    private sealed class TestTruckStore : ITruckStore
    {
        private readonly ConcurrentDictionary<Guid, Truck> _trucks = new();

        public Task<IReadOnlyList<Truck>> GetAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Truck>>(_trucks.Values.ToList());

        public Task<Truck?> GetByRegistrationNumberAsync(
            string registrationNumber,
            CancellationToken cancellationToken) =>
            Task.FromResult(_trucks.Values.SingleOrDefault(truck =>
                string.Equals(
                    truck.RegistrationNumber,
                    registrationNumber,
                    StringComparison.OrdinalIgnoreCase)));

        public Task<Truck?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(_trucks.TryGetValue(id, out var truck) ? truck : null);

        public Task PutAsync(Truck truck, CancellationToken cancellationToken)
        {
            _trucks[truck.Id] = truck;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id, CancellationToken cancellationToken)
        {
            _trucks.TryRemove(id, out _);
            return Task.CompletedTask;
        }

        public Task ReplaceAssignmentAsync(
            Truck? previousTruck,
            Truck truck,
            CancellationToken cancellationToken)
        {
            if (previousTruck is not null)
            {
                _trucks[previousTruck.Id] = previousTruck;
            }

            _trucks[truck.Id] = truck;
            return Task.CompletedTask;
        }
    }

    private sealed class TestUserStore : IUserStore
    {
        private readonly ConcurrentDictionary<string, ApplicationUser> _users = new();

        public Task<ApplicationUser?> GetAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(_users.TryGetValue(id, out var user) ? user : null);

        public Task<ApplicationUser?> GetByEmailAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(_users.Values.SingleOrDefault(x =>
                string.Equals(x.Email, email, StringComparison.OrdinalIgnoreCase)));

        public Task PutAsync(ApplicationUser user, CancellationToken cancellationToken)
        {
            _users[user.Id] = user;
            return Task.CompletedTask;
        }
    }
}
