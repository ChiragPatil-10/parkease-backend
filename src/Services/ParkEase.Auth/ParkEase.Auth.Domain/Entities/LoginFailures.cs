namespace ParkEase.Auth.Domain.Entities;

/// <summary>Failed sign-ins for one email within the current window. Only a hash of the email is stored.</summary>
public class LoginFailures
{
    public string   EmailHash       { get; private set; } = string.Empty;
    public int      Count           { get; private set; }
    public DateTime WindowStartedAt { get; private set; }
}
