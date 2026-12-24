namespace ParkEase.Payment.Tests;

/// <summary>
/// The same Npgsql date setting as the service. Npgsql reads it once, on first use, so it has to be set before
/// any test of this project runs.
/// </summary>
[SetUpFixture]
public class TestSetup
{
    [OneTimeSetUp]
    public void UseTheDateSettingOfTheService() => AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
}
