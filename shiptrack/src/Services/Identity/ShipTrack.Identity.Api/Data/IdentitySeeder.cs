using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShipTrack.Contracts;

namespace ShipTrack.Identity.Api.Data;

/// <summary>Applies migrations and creates roles plus demo accounts for local development.</summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppIdentityDbContext>();

        await db.Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { Roles.Customer, Roles.Dispatcher, Roles.Admin })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole(role));
            }
        }

        var demoPassword = config["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            return;
        }

        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        (string Email, string Name, string Role)[] demo =
        [
            ("admin@shiptrack.local", "Avery Admin", Roles.Admin),
            ("dispatcher@shiptrack.local", "Dana Dispatcher", Roles.Dispatcher),
            ("customer@shiptrack.local", "Casey Customer", Roles.Customer),
        ];

        foreach (var (email, name, role) in demo)
        {
            if (await users.FindByEmailAsync(email) is not null)
            {
                continue;
            }

            var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true, DisplayName = name };
            var result = await users.CreateAsync(user, demoPassword);
            if (result.Succeeded)
            {
                await users.AddToRoleAsync(user, role);
                logger.LogInformation("Seeded demo user {Email} ({Role})", email, role);
            }
        }
    }
}
