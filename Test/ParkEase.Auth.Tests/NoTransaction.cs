using ParkEase.Auth.Application.Interface;

namespace ParkEase.Auth.Tests;

/// <summary>For tests without a relational database.</summary>
internal sealed class NoTransaction : IUnitOfWork
{
    public Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken ct = default) => work();
}
