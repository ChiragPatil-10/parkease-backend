namespace ParkEase.Auth.Application.Interface;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);

    /// <summary>Takes as long as Verify, for an account that does not exist, so the time does not give that away.</summary>
    void VerifyNothing(string password);
}
