using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.Infrastructure.Services;

public sealed class PasswordHasher : IPasswordHasher
{
    /// <summary>2^11 rounds, about a tenth of a second. Raising it affects new hashes only; old ones still verify.</summary>
    private const int WorkFactor = 11;

    public string Hash(string password)   => BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);
    public bool Verify(string password, string hash) => BCrypt.Net.BCrypt.Verify(password, hash);

    private static readonly Lazy<string> Nobody = new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString(), WorkFactor));

    public void VerifyNothing(string password) => BCrypt.Net.BCrypt.Verify(password, Nobody.Value);
}