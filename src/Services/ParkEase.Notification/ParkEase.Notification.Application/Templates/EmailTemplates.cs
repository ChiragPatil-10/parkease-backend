namespace ParkEase.Notification.Application.Templates;

/// <summary>
/// Static placeholder-substitution templates — one subject + HTML body per event
/// type, per spec §4 ("simple placeholder-substitution renderer, no heavy library
/// needed"). Bodies share a common header/footer via Wrap(). {Placeholder} tokens
/// are substituted by EmailTemplateService.
/// </summary>
public static class EmailTemplates
{
    public const string BookingCreated               = "BookingCreated";
    public const string BookingConfirmed              = "BookingConfirmed";
    public const string BookingCancelled              = "BookingCancelled";
    public const string BookingCompleted              = "BookingCompleted";
    public const string BookingNoShow                 = "BookingNoShow";
    public const string PaymentCaptured               = "PaymentCaptured";
    public const string PaymentRefunded               = "PaymentRefunded";
    public const string VehicleDeactivated            = "VehicleDeactivated";
    public const string LotApproved                   = "LotApproved";
    public const string LotRejected                   = "LotRejected";
    public const string ManagerApplicationApproved     = "ManagerApplicationApproved";
    public const string ManagerApplicationRejected     = "ManagerApplicationRejected";
    public const string UserSuspended                  = "UserSuspended";
    public const string UserReactivated                = "UserReactivated";
    public const string PasswordChanged                = "PasswordChanged";
    public const string UserRegistered                 = "UserRegistered";
    public const string PasswordResetRequested         = "PasswordResetRequested";

    public static readonly IReadOnlyDictionary<string, (string Subject, string Body)> All =
        new Dictionary<string, (string, string)>
        {
            [BookingCreated] = (
                "Booking Created — ParkEase",
                Wrap("Booking created, payment processing…",
                     "Your booking <strong>{BookingId}</strong> has been created and payment is now being processed. We'll email you again once it's confirmed.")),

            [BookingConfirmed] = (
                "Booking Confirmed 🎉",
                Wrap("Your booking is confirmed! 🎉",
                     "Booking <strong>{BookingId}</strong> is confirmed. See you soon!")),

            [BookingCancelled] = (
                "Booking Cancelled",
                Wrap("Booking cancelled",
                     "Booking <strong>{BookingId}</strong> was cancelled: {CancelReasonText}")),

            [BookingCompleted] = (
                "Checked Out — ParkEase",
                Wrap("You've checked out",
                     "Booking <strong>{BookingId}</strong> is complete. Total charged: <strong>₹{FinalAmount}</strong>")),

            [BookingNoShow] = (
                "Missed Reservation",
                Wrap("You missed your reserved slot",
                     "You missed your reserved slot for booking <strong>{BookingId}</strong>. The paid time is over, so the spot has been released. Missed bookings are not refunded.")),

            [PaymentCaptured] = (
                "Payment Receipt — ParkEase",
                Wrap("Payment receipt",
                     "We've captured <strong>₹{Amount}</strong> for booking <strong>{BookingId}</strong> (order {GatewayOrderId}). Thanks for parking with ParkEase!")),

            [PaymentRefunded] = (
                "Refund Processed",
                Wrap("Refund processed",
                     "A refund of <strong>₹{Amount}</strong> has been processed for booking <strong>{BookingId}</strong>.")),

            [VehicleDeactivated] = (
                "Vehicle Removed",
                Wrap("Vehicle removed",
                     "Vehicle <strong>{PlateNumber}</strong> has been removed from your account.")),

            [LotApproved] = (
                "Your Parking Lot is Approved",
                Wrap("Parking lot approved",
                     "Your parking lot '<strong>{LotName}</strong>' has been approved. It stays closed to drivers until you open it from My Lots.")),

            [LotRejected] = (
                "Parking Lot Not Approved",
                Wrap("Parking lot not approved",
                     "Your parking lot '<strong>{LotName}</strong>' was not approved.<br/><br/><strong>Admin feedback:</strong> {Feedback}")),

            [ManagerApplicationApproved] = (
                "Manager Application Approved",
                Wrap("Application approved",
                     "Your manager application for '<strong>{BusinessName}</strong>' has been approved — you can now log in and create parking lots.")),

            [ManagerApplicationRejected] = (
                "Manager Application Update",
                Wrap("Application update",
                     "Your manager application for '<strong>{BusinessName}</strong>' was not approved.<br/><br/><strong>Admin feedback:</strong> {Feedback}")),

            [UserSuspended] = (
                "Account Suspended — Security Alert",
                Wrap("Security alert",
                     "Your ParkEase account has been suspended. If you believe this is a mistake, please contact support.")),

            [UserReactivated] = (
                "Account Reactivated",
                Wrap("Welcome back",
                     "Your ParkEase account has been reactivated. You can now log in as usual.")),

            [PasswordChanged] = (
                "Your Password Was Changed",
                Wrap("Security alert",
                     "This confirms your ParkEase account password was recently changed. If this wasn't you, please contact support immediately.")),

            [PasswordResetRequested] = (
                "Reset your ParkEase password",
                Wrap("Reset your password",
                     "Hi {FullName}, we received a request to reset your ParkEase password. " +
                     "<a href=\"{ResetLink}\">Reset your password</a>. " +
                     "This link expires in {ExpiryMinutes} minutes and can be used once. " +
                     "If you did not ask for this, ignore this email.")),

            [UserRegistered] = (
                "Welcome to ParkEase!",
                Wrap("Welcome to ParkEase",
                     "Hi {FullName}, welcome to ParkEase! Your account has been created and you're ready to go.")),
        };

    private static string Wrap(string heading, string bodyHtml) => $$"""
        <html>
          <body style="font-family: Arial, sans-serif; background:#f4f6f8; margin:0; padding:24px;">
            <div style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:8px;overflow:hidden;">
              <div style="background:#1a73e8;color:#ffffff;padding:20px 24px;">
                <h2 style="margin:0;font-size:18px;">ParkEase</h2>
              </div>
              <div style="padding:24px;color:#202124;">
                <h3 style="margin-top:0;">{{heading}}</h3>
                <p style="font-size:14px;line-height:1.6;">{{bodyHtml}}</p>
              </div>
              <div style="padding:16px 24px;background:#f1f3f4;color:#5f6368;font-size:12px;">
                You're receiving this because you have a ParkEase account. Do not reply to this email.
              </div>
            </div>
          </body>
        </html>
        """;
}
