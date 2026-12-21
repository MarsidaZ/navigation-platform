using FluentValidation;

namespace Navigation.Journeys.Application;

public sealed class MonthlyStatisticsValidator : AbstractValidator<MonthlyStatistics>
{
    public MonthlyStatisticsValidator()
    {
        this.RuleFor(x => x.Year).InclusiveBetween(1, 9999);
        this.RuleFor(x => x.Month).InclusiveBetween(1, 12);
        this.RuleFor(x => x.Page).GreaterThan(0);
        this.RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        this.RuleFor(x => x).Must(x => ((long)x.Page - 1) * x.PageSize <= int.MaxValue)
            .WithMessage("Page offset is too large.");
        this.RuleFor(x => x.Direction).Must(direction => direction?.ToUpperInvariant() is "ASC" or "DESC");
        this.RuleFor(x => x.OrderBy).Must(order => order?.ToUpperInvariant() is "USERID" or "TOTALDISTANCEKM");
    }
}
