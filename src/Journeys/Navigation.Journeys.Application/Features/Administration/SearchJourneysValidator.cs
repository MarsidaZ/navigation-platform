using FluentValidation;
using Navigation.Journeys.Domain;

namespace Navigation.Journeys.Application;

public sealed class SearchJourneysValidator : AbstractValidator<SearchJourneys>
{
    public SearchJourneysValidator()
    {
        this.RuleFor(x => x.Page).GreaterThan(0);
        this.RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        this.RuleFor(x => x).Must(x => ((long)x.Page - 1) * x.PageSize <= int.MaxValue)
            .WithMessage("Page offset is too large.");
        this.RuleFor(x => x.Direction).Must(direction => direction?.ToUpperInvariant() is "ASC" or "DESC");
        this.RuleFor(x => x.OrderBy).Must(order => order?.ToUpperInvariant() is
            "ID" or "USERID" or "STARTTIME" or "ARRIVALTIME" or "TRANSPORTATIONTYPE" or "DISTANCEKM" or "CREATEDAT");
        this.RuleFor(x => x.TransportationType).Must(value => value is null ||
            Enum.GetNames<TransportationType>().Contains(value, StringComparer.OrdinalIgnoreCase));
        this.RuleFor(x => x.StartTo).Must((x, end) => !(end < x.StartFrom)).WithMessage("Invalid start date range.");
        this.RuleFor(x => x.ArrivalTo).Must((x, end) => !(end < x.ArrivalFrom)).WithMessage("Invalid arrival date range.");
    }
}
