using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Navigation.Identity.Application;
using Npgsql;

namespace Navigation.Identity.Infrastructure;

public static class IdentityServices
{
    public static void AddIdentityStorage(this IServiceCollection services, string connectionString)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString) { IncludeErrorDetail = false };
        services.AddDbContext<IdentityDatabase>(options => options.UseNpgsql(connection.ConnectionString));
        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 12;
        })
        .AddRoles<IdentityRole<Guid>>()
        .AddEntityFrameworkStores<IdentityDatabase>();

        services.AddScoped<IIdentityStore, IdentityStore>();
    }

    public static async Task InitializeIdentityAsync(this IServiceProvider services, string adminEmail, string adminPassword)
    {
        await using var scope = services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<IdentityDatabase>();
        await database.Database.MigrateAsync();

        await using var transaction = await database.Database.BeginTransactionAsync();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var name in new[] { "Admin", "User" })
        {
            if (!await roles.RoleExistsAsync(name))
            {
                EnsureSuccess(await roles.CreateAsync(new IdentityRole<Guid>(name)));
            }
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await users.FindByEmailAsync(adminEmail);
        if (admin is null)
        {
            admin = new ApplicationUser { UserName = adminEmail, Email = adminEmail };
            EnsureSuccess(await users.CreateAsync(admin, adminPassword));
            EnsureSuccess(await users.AddToRoleAsync(admin, "Admin"));
        }
        else if (!await users.IsInRoleAsync(admin, "Admin") || admin.Status != Domain.AccountStatus.Active)
        {
            throw new InvalidOperationException("Seed email is not an active administrator.");
        }

        await transaction.CommitAsync();
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity seed failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
        }
    }
}
