using Microsoft.AspNetCore.Identity;
using TruckDriverTrips.Api.Dtos.Auth;
using TruckDriverTrips.Api.Infrastructure;
using TruckDriverTrips.Api.Models;
using TruckDriverTrips.Api.Storage;

namespace TruckDriverTrips.Api.Services;

public sealed class LocalAuthService(
    IUserStore userStore,
    IJwtTokenService jwtTokenService) : IAuthService
{
    private readonly PasswordHasher<ApplicationUser> _passwordHasher = new();

    public async Task<AuthServiceResult> RegisterAsync(
        RegisterRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await userStore.GetByEmailAsync(email, cancellationToken) is not null)
        {
            throw new AuthEmailConflictException();
        }

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid().ToString("D"),
            Email = email,
            Name = request.Name.Trim(),
            Role = IdentitySeed.DriverRole
        };
        user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

        await userStore.PutAsync(user, cancellationToken);
        var token = jwtTokenService.CreateToken(user, user.Role);
        return new AuthServiceResult(
            token,
            new AuthUserResponse(user.Id, user.Email, user.Name, user.Role));
    }

    public async Task<AuthServiceResult?> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await userStore.GetByEmailAsync(email, cancellationToken);
        if (user is null)
        {
            return null;
        }

        var passwordResult = _passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password);
        if (passwordResult == PasswordVerificationResult.Failed)
        {
            return null;
        }

        var token = jwtTokenService.CreateToken(user, user.Role);
        return new AuthServiceResult(
            token,
            new AuthUserResponse(user.Id, user.Email, user.Name, user.Role));
    }

    public async Task PromoteToAdminAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await userStore.GetAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException("User not found.");
        user.Role = IdentitySeed.AdminRole;
        await userStore.PutAsync(user, cancellationToken);
    }
}
