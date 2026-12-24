using FluentValidation;
using ParkEase.ParkingLot.Application.DTOs;
 
namespace ParkEase.ParkingLot.Application.Validators;

public sealed class SearchLotsRequestValidator : AbstractValidator<SearchLotsRequest>
{
    public SearchLotsRequestValidator()
    {
        RuleFor(x => x.City)
            .NotEmpty().WithMessage("City is required.");
 
        RuleFor(x => x.Page)
            .GreaterThan(0).WithMessage("Page must be greater than 0.");
 
        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 50).WithMessage("Page size must be between 1 and 50.");
 
        RuleFor(x => x.MinPrice)
            .GreaterThanOrEqualTo(0).WithMessage("Min price must be >= 0.")
            .When(x => x.MinPrice.HasValue);
 
        RuleFor(x => x.MaxPrice)
            .GreaterThanOrEqualTo(x => x.MinPrice ?? 0)
            .WithMessage("Max price must be >= min price.")
            .When(x => x.MaxPrice.HasValue);
    }
}