namespace ParkEase.Notification.Application.Interfaces;

/// <summary>The email can never be sent as it is (bad address, refused by the mail server, missing settings). Retrying is useless.</summary>
public sealed class EmailRejectedException(string message, Exception? inner = null) : Exception(message, inner);
