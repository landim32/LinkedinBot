using LinkedinBot.Domain.Saas.Models;
using LinkedinBot.Domain.Saas.Repositories.Interfaces;
using LinkedinBot.DTO.Exceptions;
using LinkedinBot.Infra.Saas.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace LinkedinBot.Infra.Saas.Repositories;

/// <summary>
/// Resume of the current user: reads are filtered by the DbContext global query filter and inserts always set the
/// owner (never saved without a user).
/// </summary>
public class SaasResumeRepository : IResumeRepository
{
    public const string CONCURRENT_UPLOAD = "The resume was uploaded at the same time by another request. Try again.";

    private readonly SaasDbContext _context;

    public SaasResumeRepository(SaasDbContext context)
    {
        _context = context;
    }

    public Task<UserResume?> GetAsync() => _context.Resumes.FirstOrDefaultAsync();

    public async Task InsertAsync(UserResume resume)
    {
        var userId = _context.CurrentUserId;
        if (userId <= 0)
            throw new UnauthorizedException();
        resume.UserId = userId;

        _context.Resumes.Add(resume);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Two first uploads at the same time: the unique index on user_id decides.
            _context.Entry(resume).State = EntityState.Detached;
            resume.ResumeId = 0;
            throw new ConflictException(CONCURRENT_UPLOAD);
        }
    }

    public async Task UpdateAsync(UserResume resume)
    {
        _context.Resumes.Update(resume);
        await _context.SaveChangesAsync();
    }

    public async Task DeleteAsync(UserResume resume)
    {
        _context.Resumes.Remove(resume);
        await _context.SaveChangesAsync();
    }

    /// <summary>PostgreSQL 23505; SQLite (unit tests) SQLITE_CONSTRAINT (19).</summary>
    internal static bool IsUniqueViolation(DbUpdateException ex) => ex.InnerException switch
    {
        PostgresException pg => pg.SqlState == PostgresErrorCodes.UniqueViolation,
        { } inner => inner.GetType().Name == "SqliteException" && inner.Message.Contains("UNIQUE", StringComparison.Ordinal),
        _ => false
    };
}
