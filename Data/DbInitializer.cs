using System.Data;
using A1_EventSignup.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace A1_EventSignup.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var strategy = db.Database.CreateExecutionStrategy();

        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            foreach (var role in new[] { EventRoles.Organizer, EventRoles.Attendee })
            {
                if (!await roles.RoleExistsAsync(role))
                    EnsureSucceeded(await roles.CreateAsync(new IdentityRole(role)), $"create role '{role}'");

                var email = configuration[$"Lab6Demo:{role}Email"];
                var password = configuration[$"Lab6Demo:{role}Password"];
                if (!string.IsNullOrWhiteSpace(password))
                {
                    if (string.IsNullOrWhiteSpace(email))
                        throw new InvalidOperationException($"Configure Lab6Demo:{role}Email before seeding that account.");

                    await SeedUserAsync(users, role, email, password);
                }
            }

            if (!await db.Events.AnyAsync())
            {
                var organizerEmail = configuration["Lab6Demo:OrganizerEmail"];
                var organizer = string.IsNullOrWhiteSpace(organizerEmail)
                    ? null
                    : await users.FindByEmailAsync(organizerEmail);
                var organizerUserId = organizer is not null && await users.IsInRoleAsync(organizer, EventRoles.Organizer)
                    ? organizer.Id
                    : null;
                var events = CreateEvents();
                foreach (var item in events)
                    item.OrganizerUserId = organizerUserId;

                db.Events.AddRange(events);
                await db.SaveChangesAsync();
            }

            await transaction.CommitAsync();
        });
    }

    private static async Task SeedUserAsync(UserManager<IdentityUser> users, string role, string email, string password)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is not null)
        {
            if (!await users.IsInRoleAsync(user, role))
                throw new InvalidOperationException($"The configured {role} demo email belongs to an account without that role.");

            return;
        }

        user = new IdentityUser { UserName = email, Email = email };
        EnsureSucceeded(await users.CreateAsync(user, password), $"create the {role} demo account");
        EnsureSucceeded(await users.AddToRoleAsync(user, role), $"assign the {role} demo account");
    }

    private static void EnsureSucceeded(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Could not {operation}. Identity errors: {errors}.");
        }
    }

    private static Event[] CreateEvents() =>
    [
        Create("Career Fair", "Meet local employers, explore career opportunities, and bring your questions and resume.", new DateTime(2027, 2, 1, 10, 0, 0), "Gym", "Alex Morgan", "Jordan Lee"),
        Create("Tech Talk", "Join a practical discussion about building and deploying modern web applications.", new DateTime(2027, 2, 8, 14, 0, 0), "Auditorium", "Sam Patel", "Taylor Chen"),
        Create("Hack Night", "Work with fellow students on a small project. All experience levels are welcome.", new DateTime(2027, 2, 15, 18, 0, 0), "Library", "Casey Wilson", "Riley Smith")
    ];
    private static Event Create(string title, string description, DateTime date, string location, params string[] names)
        => new()
        {
            Title = title, Description = description, Date = date, Location = location,
            Attendees = names.Select(n => new Attendee
            {
                Name = n, Email = n.ToLowerInvariant().Replace(' ', '.') + "@example.com"
            }).ToList()
        };
}
