using AccraRoadAttendance.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccraRoadAttendance.Tests;

public class UserRoleServiceTests
{
    private static async Task EnsureRolesAsync(TestHost host, params string[] roleNames)
    {
        foreach (var roleName in roleNames)
        {
            if (!await host.RoleManager.RoleExistsAsync(roleName))
            {
                var result = await host.RoleManager.CreateAsync(new IdentityRole(roleName));
                Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }
        host.Db.ChangeTracker.Clear();
    }

    private static async Task<User> CreateUserAsync(TestHost host, string email, string roleName)
    {
        var user = new User
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true
        };
        var create = await host.UserManager.CreateAsync(user, TestHost.Password);
        Assert.True(create.Succeeded, string.Join("; ", create.Errors.Select(e => e.Description)));

        var addRole = await host.UserManager.AddToRoleAsync(user, roleName);
        Assert.True(addRole.Succeeded, string.Join("; ", addRole.Errors.Select(e => e.Description)));

        return user;
    }

    [Fact]
    public async Task UpdateRole_ReplacesExistingRoleWithSelectedRole()
    {
        await using var host = await TestHost.CreateAsync();
        await EnsureRolesAsync(host, "Admin", "User");
        var user = await CreateUserAsync(host, "change@example.com", "User");

        var result = await host.UserRoles.UpdateRoleAsync(user, "Admin");

        Assert.True(result.Succeeded, result.ErrorMessage);
        host.Db.ChangeTracker.Clear();
        var refreshed = await host.UserManager.FindByIdAsync(user.Id);
        Assert.NotNull(refreshed);
        Assert.Equal(["Admin"], await host.UserManager.GetRolesAsync(refreshed));
    }

    [Fact]
    public async Task UpdateRole_InvalidRole_LeavesExistingRoleUntouched()
    {
        await using var host = await TestHost.CreateAsync();
        await EnsureRolesAsync(host, "User");
        var user = await CreateUserAsync(host, "invalid@example.com", "User");

        var result = await host.UserRoles.UpdateRoleAsync(user, "MissingRole");

        Assert.False(result.Succeeded);
        host.Db.ChangeTracker.Clear();
        var refreshed = await host.UserManager.FindByIdAsync(user.Id);
        Assert.NotNull(refreshed);
        Assert.Equal(["User"], await host.UserManager.GetRolesAsync(refreshed));
    }

    [Fact]
    public async Task UpdateRole_LastAdministrator_CannotBeDemoted()
    {
        await using var host = await TestHost.CreateAsync();
        await EnsureRolesAsync(host, "Admin", "User");
        var admin = await CreateUserAsync(host, "lastadmin@example.com", "Admin");

        var result = await host.UserRoles.UpdateRoleAsync(admin, "User");

        Assert.False(result.Succeeded);
        Assert.Contains("last administrator", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        host.Db.ChangeTracker.Clear();
        var refreshed = await host.UserManager.FindByIdAsync(admin.Id);
        Assert.NotNull(refreshed);
        Assert.Equal(["Admin"], await host.UserManager.GetRolesAsync(refreshed));
    }

    [Fact]
    public async Task UpdateRole_WhenAddingReplacementFails_KeepsPreviousRole()
    {
        await using var host = await TestHost.CreateAsync();
        await EnsureRolesAsync(host, "Admin", "User");
        var user = await CreateUserAsync(host, "addfail@example.com", "User");

        await host.Db.Database.ExecuteSqlRawAsync(
            """
            CREATE TRIGGER fail_role_insert
            BEFORE INSERT ON AspNetUserRoles
            WHEN NEW.RoleId = (SELECT Id FROM AspNetRoles WHERE Name = 'Admin')
            BEGIN
                SELECT RAISE(ABORT, 'Role insert failed');
            END;
            """);

        await Assert.ThrowsAnyAsync<Exception>(() => host.UserRoles.UpdateRoleAsync(user, "Admin"));

        host.Db.ChangeTracker.Clear();
        var refreshed = await host.UserManager.FindByIdAsync(user.Id);
        Assert.NotNull(refreshed);
        Assert.Equal(["User"], await host.UserManager.GetRolesAsync(refreshed));
    }

    [Fact]
    public async Task UpdateRole_LastAdministratorCheck_IsCaseInsensitive()
    {
        await using var host = await TestHost.CreateAsync();
        await EnsureRolesAsync(host, "Admin", "User");
        var admin = await CreateUserAsync(host, "caseadmin@example.com", "Admin");

        var result = await host.UserRoles.UpdateRoleAsync(admin, "admin");

        Assert.True(result.Succeeded, result.ErrorMessage);
        host.Db.ChangeTracker.Clear();
        var refreshed = await host.UserManager.FindByIdAsync(admin.Id);
        Assert.NotNull(refreshed);
        Assert.Equal(["Admin"], await host.UserManager.GetRolesAsync(refreshed));
    }
}
