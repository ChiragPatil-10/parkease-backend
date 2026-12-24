using AutoMapper;
using ParkEase.Booking.Application.DTOs;
using ParkEase.Booking.Domain.Entities;
using ParkEase.Booking.Domain.Enums;

namespace ParkEase.Booking.Application.Mappings;

public sealed class BookingProfile : Profile
{
    public BookingProfile()
    {
        CreateMap<BookingEntity, BookingResponse>()
            .ForCtorParam(nameof(BookingResponse.VehicleType), opt => opt.MapFrom(b => b.VehicleType.ToString()))
            .ForCtorParam(nameof(BookingResponse.Status), opt => opt.MapFrom(b => b.Status.ToString()))
            // Set by BookingService, which knows the payment timeout.
            .ForCtorParam(nameof(BookingResponse.PaymentDueAt), opt => opt.MapFrom(_ => (DateTime?)null))
            .ForCtorParam(nameof(BookingResponse.CancelReason),
                opt => opt.MapFrom(b => b.Status == BookingStatus.Cancelled && b.CancelReason != null
                                         ? b.CancelReason.Value.ToString() : null));

        // Manager list row: same status / cancel-reason mapping, no driver or vehicle data.
        CreateMap<BookingEntity, ManagerLotBookingResponse>()
            .ForCtorParam(nameof(ManagerLotBookingResponse.Status), opt => opt.MapFrom(b => b.Status.ToString()))
            .ForCtorParam(nameof(ManagerLotBookingResponse.CancelReason),
                opt => opt.MapFrom(b => b.Status == BookingStatus.Cancelled && b.CancelReason != null
                                         ? b.CancelReason.Value.ToString() : null));
    }
}
