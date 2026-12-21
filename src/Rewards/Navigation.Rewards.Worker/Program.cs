using Microsoft.EntityFrameworkCore;
using Navigation.Observability;
using Navigation.Rewards.Infrastructure;

namespace Navigation.Rewards.Worker;

public sealed class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddObservability();
        builder.Services.AddRewards(builder.Configuration);
        builder.Services.AddHealthChecks().AddCheck<RewardReadiness>("rewards", timeout: TimeSpan.FromSeconds(2));

        var app = builder.Build();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<RewardDatabase>().Database.MigrateAsync();
        }

        app.UseObservability();
        await app.RunAsync();
    }
}
