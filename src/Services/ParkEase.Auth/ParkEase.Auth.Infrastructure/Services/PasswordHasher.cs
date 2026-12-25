using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.Infrastructure.Services;

public sealed class PasswordHasher : IPasswordHasher
{
    public string Hash(string password)   => BCrypt.Net.BCrypt.HashPassword(password);
    public bool Verify(string password, string hash) => BCrypt.Net.BCrypt.Verify(password, hash);

    private static readonly Lazy<string> Nobody = new(() => BCrypt.Net.BCrypt.HashPassword(Guid.NewGuid().ToString()));

    public void VerifyNothing(string password) => BCrypt.Net.BCrypt.Verify(password, Nobody.Value);
}