namespace ParkEase.Payment.Application.Services;

/// <summary>Who asks for a payment. A driver sees their own, a manager those of their lots, an admin all of them.</summary>
public enum PaymentViewer
{
    Driver,
    Manager,
    Admin
}
