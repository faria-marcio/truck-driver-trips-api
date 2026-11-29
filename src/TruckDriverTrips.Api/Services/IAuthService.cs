using TruckDriverTrips.Api.Dtos.Auth;

namespace TruckDriverTrips.Api.Services;

public interface IAuthService
{
    Task<AuthServiceResult> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<AuthServiceResult?> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task PromoteToAdminAsync(string userId, CancellationToken cancellationToken);
}

public sealed record AuthServiceResult(
    string Token,
    AuthUserResponse User);

public sealed class AuthEmailConflictException : Exception;
