namespace TruckDriverTrips.Api.Models;

public sealed class ApplicationUser
{
    public string Id { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = Infrastructure.IdentitySeed.DriverRole;
    public string PasswordHash { get; set; } = string.Empty;
}
