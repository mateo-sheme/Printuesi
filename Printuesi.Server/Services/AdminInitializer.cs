
using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Printuesi.Server.Data;
using Printuesi.Server.Entities;
using Printuesi.Server.Enums;

namespace Printuesi.Server.Services;

public static class AdminInitializer
{
    private const string InitialAdminKey = "initial-production-admin-v1";

    public static async Task RunAsync(
        IServiceProvider services,
        IConfiguration config,
        IWebHostEnvironment environment,
        ILogger logger)
    {
        if (!environment.IsProduction() ||
            !config.GetValue<bool>("InitialAdmin:Enabled"))
            return;

        using var scope = services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable);

        if (await db.AdminStates.AnyAsync(
            s => s.Key == InitialAdminKey))
        {
            await transaction.CommitAsync();

            logger.LogInformation(
                "Initial administrator already configured.");

            return;
        }

        var username = config["InitialAdmin:Username"]?.Trim();
        var password = config["InitialAdmin:Password"];

        if (string.IsNullOrWhiteSpace(username) ||
            username.Length > 100 ||
            string.IsNullOrWhiteSpace(password) ||
            password.Length < 8)
        {
            throw new InvalidOperationException(
                "Initial administrator requires a valid username " +
                "and a password of at least 8 characters.");
        }

        if (await db.Users.AnyAsync(
            u => u.Name.ToLower() == username.ToLower()))
        {
            throw new InvalidOperationException(
                "Administrator username already exists.");
        }

        var admin = new Users
        {
            Name = username,
            Role = UserRole.Admin,
            CreatedAt = DateTime.UtcNow
        };

        admin.PasswordHash = new PasswordHasher<Users>()
            .HashPassword(admin, password);

        db.Users.Add(admin);

        db.AdminStates.Add(new AdminState
        {
            Key = InitialAdminKey,
            CompletedAt = DateTime.UtcNow
        });

        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        logger.LogInformation(
            "Initial production administrator created successfully.");
    }
}
