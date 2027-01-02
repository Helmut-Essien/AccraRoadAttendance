using AccraRoadAttendance.Data;
using AccraRoadAttendance.Models;
using AccraRoadAttendance.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AccraRoadAttendance.Tests;

/// <summary>
/// Spins up the real AttendanceDbContext/AttendanceService against an in-memory SQLite
/// database with the real Identity services, so tests exercise the same model and logic
/// as the application without needing SQL Server LocalDB.
/// </summary>
internal sealed class TestHost : IAsyncDisposable
{
    public const string Password = "Passw0rd!";
    public const string DefaultEmail = "tester@example.com";

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _provider;
    private readonly AsyncServiceScope _scope;

    public AttendanceDbContext Db { get; }
    public AttendanceService Attendance { get; }
    public CurrentUserService CurrentUser { get; }
    public UserManager<User> UserManager { get; }
    public RoleManager<IdentityRole> RoleManager { get; }
    public UserRoleService UserRoles { get; }

    private TestHost(
        SqliteConnection connection,
        ServiceProvider provider,
        AsyncServiceScope scope,
        AttendanceDbContext db)
    {
        _connection = connection;
        _provider = provider;
        _scope = scope;
        Db = db;
        Attendance = scope.ServiceProvider.GetRequiredService<AttendanceService>();
        CurrentUser = provider.GetRequiredService<CurrentUserService>();
        UserManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        RoleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        UserRoles = scope.ServiceProvider.GetRequiredService<UserRoleService>();
    }

    public static async Task<TestHost> CreateAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AttendanceDbContext>(options => options.UseSqlite(connection));
        services.AddIdentityCore<User>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AttendanceDbContext>();
        services.AddSingleton<CurrentUserService>();
        services.AddScoped<AttendanceService>();
        services.AddScoped<UserRoleService>();

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AttendanceDbContext>();
        await db.Database.EnsureCreatedAsync();

        return new TestHost(connection, provider, scope, db);
    }

    /// <summary>Creates a second context on the same in-memory database for assertions and setup.</summary>
    public AttendanceDbContext NewContext()
    {
        var options = new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseSqlite(_connection)
            .Options;
        return new AttendanceDbContext(options);
    }

    /// <summary>Creates (if needed) and signs in a test user, returning the user's Id.</summary>
    public async Task<string> SignInAsync(string email = DefaultEmail)
    {
        var user = await UserManager.FindByEmailAsync(email);
        if (user == null)
        {
            user = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true
            };
            var create = await UserManager.CreateAsync(user, Password);
            Assert.True(create.Succeeded, string.Join("; ", create.Errors.Select(e => e.Description)));
        }

        var loggedIn = await CurrentUser.LoginAsync(email, Password);
        Assert.True(loggedIn, "Test user could not sign in.");
        return user.Id;
    }

    public async Task<Member> AddMemberAsync(
        string firstName,
        string lastName,
        Member.Gender sex,
        bool isActive = true,
        DateTime? membershipStart = null,
        string? phone = null,
        Member.Zone? zone = null)
    {
        var member = new Member
        {
            FirstName = firstName,
            LastName = lastName,
            Sex = sex,
            IsActive = isActive,
            MembershipStartDate = membershipStart ?? new DateTime(2020, 1, 1),
            PhoneNumber = phone,
            Email = null,
            zone = zone
        };
        Db.Members.Add(member);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return member;
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
