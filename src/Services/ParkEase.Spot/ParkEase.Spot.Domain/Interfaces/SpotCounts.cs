namespace ParkEase.Spot.Domain.Interfaces;

/// <summary>How many spots a lot has, and how many of them are free right now.</summary>
public readonly record struct SpotCounts(int Total, int Available);
