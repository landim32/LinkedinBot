using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.Domain.Saas.Services;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LinkedinBot.Infra.Saas.Repositories;

public class SaasUserRepository : IUserRepository
{
    private readonly SaasDbContext _context;

    public SaasUserRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<User?> GetByEmailAsync(string email) =>
        _context.Users.FirstOrDefaultAsync(u => u.Email == email);

    public Task<User?> GetByIdAsync(long userId) =>
        _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);

    public Task<bool> ExistsEmailAsync(string email) =>
        _context.Users.AnyAsync(u => u.Email == email);

    public async Task InsertAsync(User user)
    {
        _context.Users.Add(user);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two registrations of the same e-mail at the same time: the unique index decides.
            _context.Entry(user).State = EntityState.Detached;
            throw new ConflictException(AuthService.EMAIL_IN_USE);
        }
    }

    public async Task UpdateAsync(User user)
    {
        _context.Users.Update(user);
        await _context.SaveChangesAsync();
    }
}
