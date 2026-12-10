using LinkedinBot.Domain.Saas.Models;

namespace LinkedinBot.Domain.Saas.Repositories.Interfaces;

/// <summary>SaaS accounts. Users are not user-owned data, so there is no per-user filter here.</summary>
public interface IUserRepository
{
    /// <param name="email">Already normalized (trimmed, lower case).</param>
    Task<User?> GetByEmailAsync(string email);

    Task<User?> GetByIdAsync(long userId);

    Task<bool> ExistsEmailAsync(string email);

    /// <summary>Inserts the user and fills <see cref="User.UserId"/>. A duplicate e-mail throws ConflictException.</summary>
    Task InsertAsync(User user);

    Task UpdateAsync(User user);
}
