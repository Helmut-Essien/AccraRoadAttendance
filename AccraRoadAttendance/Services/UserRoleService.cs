using AccraRoadAttendance.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace AccraRoadAttendance.Services
{
    public sealed record RoleUpdateResult(bool Succeeded, string? ErrorMessage = null)
    {
        public static RoleUpdateResult Success { get; } = new(true);
        public static RoleUpdateResult Fail(string message) => new(false, message);
    }

    /// <summary>
    /// Applies a single-role change without ever removing a user's existing role before
    /// the replacement has been assigned. If the add or remove step fails, the account
    /// keeps a usable role instead of being left with no role at all.
    /// </summary>
    public sealed class UserRoleService
    {
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<UserRoleService> _logger;

        public UserRoleService(
            UserManager<User> userManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<UserRoleService> logger)
        {
            _userManager = userManager ?? throw new ArgumentNullException(nameof(userManager));
            _roleManager = roleManager ?? throw new ArgumentNullException(nameof(roleManager));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<RoleUpdateResult> UpdateRoleAsync(User user, string? roleName)
        {
            ArgumentNullException.ThrowIfNull(user);

            if (string.IsNullOrWhiteSpace(roleName))
                return RoleUpdateResult.Fail("The selected role is invalid.");

            roleName = roleName.Trim();
            if (!await _roleManager.RoleExistsAsync(roleName))
                return RoleUpdateResult.Fail($"The role '{roleName}' no longer exists.");

            var currentRoles = await _userManager.GetRolesAsync(user);
            _logger.LogInformation("Current roles for user {UserId}: {Roles}",
                user.Id, string.Join(", ", currentRoles));

            var alreadyHasTarget = currentRoles.Any(
                role => string.Equals(role, roleName, StringComparison.OrdinalIgnoreCase));

            var leavingAdmin = currentRoles.Any(role => string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
                && !string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase);
            if (leavingAdmin)
            {
                var admins = await _userManager.GetUsersInRoleAsync("Admin");
                if (admins.Count <= 1)
                {
                    return RoleUpdateResult.Fail(
                        "This is the last administrator. Assign another administrator before changing this role.");
                }
            }

            // Add the replacement role first. If this fails (or throws), the user still has
            // every role they had before the change started.
            if (!alreadyHasTarget)
            {
                var addResult = await _userManager.AddToRoleAsync(user, roleName);
                if (!addResult.Succeeded)
                {
                    _logger.LogError("Failed to add role {Role} to user {UserId}. Errors: {Errors}",
                        roleName, user.Id, DescribeErrors(addResult.Errors));
                    return RoleUpdateResult.Fail(FormatIdentityErrors(addResult.Errors));
                }
            }

            var rolesToRemove = currentRoles
                .Where(role => !string.Equals(role, roleName, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (rolesToRemove.Count > 0)
            {
                var removeResult = await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
                if (!removeResult.Succeeded)
                {
                    _logger.LogError("Failed to remove old roles for user {UserId}. Errors: {Errors}",
                        user.Id, DescribeErrors(removeResult.Errors));

                    // Best-effort rollback so the account stays on its previous single role.
                    if (!alreadyHasTarget)
                    {
                        var rollbackResult = await _userManager.RemoveFromRoleAsync(user, roleName);
                        if (!rollbackResult.Succeeded)
                        {
                            _logger.LogWarning(
                                "Could not roll back newly added role {Role} for user {UserId}. Errors: {Errors}",
                                roleName, user.Id, DescribeErrors(rollbackResult.Errors));
                        }
                    }

                    return RoleUpdateResult.Fail(FormatIdentityErrors(removeResult.Errors));
                }
            }

            var updatedRoles = await _userManager.GetRolesAsync(user);
            _logger.LogInformation("Roles after update for user {UserId}: {Roles}",
                user.Id, string.Join(", ", updatedRoles));

            if (updatedRoles.Count == 1 &&
                string.Equals(updatedRoles[0], roleName, StringComparison.OrdinalIgnoreCase))
            {
                return RoleUpdateResult.Success;
            }

            _logger.LogWarning("Role update verification failed for user {UserId}. Expected: {ExpectedRole}, Actual: {ActualRoles}",
                user.Id, roleName, string.Join(", ", updatedRoles));
            return RoleUpdateResult.Fail("The role change could not be verified.");
        }

        private static string DescribeErrors(IEnumerable<IdentityError> errors) =>
            string.Join(", ", errors.Select(error => error.Description));

        private static string FormatIdentityErrors(IEnumerable<IdentityError> errors)
        {
            var text = string.Join(" ", errors
                .Select(error => error.Description)
                .Where(description => !string.IsNullOrWhiteSpace(description)));
            return string.IsNullOrWhiteSpace(text) ? "The change could not be saved." : text;
        }
    }
}
