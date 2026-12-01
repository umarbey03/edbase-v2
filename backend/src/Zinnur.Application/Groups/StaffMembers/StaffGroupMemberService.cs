using Microsoft.EntityFrameworkCore;
using Zinnur.Application.Common.Exceptions;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Domain.Entities;
using Zinnur.Domain.Enums;

namespace Zinnur.Application.Groups.StaffMembers;

/// <summary>Ustozlar guruhining tinglovchisi.</summary>
public sealed record StaffGroupMemberDto(long UserId, string FullName, string Role, DateTimeOffset AddedAt);

/// <summary>Tinglovchi qo'shish so'rovi.</summary>
public sealed record AddStaffGroupMemberRequest(long UserId);

/// <summary>Ustozlar guruhi tinglovchilari (2026-11-30).</summary>
public interface IStaffGroupMemberService
{
    Task<IReadOnlyList<StaffGroupMemberDto>> ListAsync(long groupId, long actorId, CancellationToken ct = default);

    Task<StaffGroupMemberDto> AddAsync(long groupId, AddStaffGroupMemberRequest request, long actorId, CancellationToken ct = default);

    Task RemoveAsync(long groupId, long userId, long actorId, CancellationToken ct = default);

    /// <summary>Qo'shish mumkin bo'lgan ustoz va kuratorlar (hali tinglovchi bo'lmaganlar).</summary>
    Task<IReadOnlyList<StaffGroupMemberDto>> CandidatesAsync(
        long groupId, string? search, long actorId, CancellationToken ct = default);
}

/// <inheritdoc cref="IStaffGroupMemberService"/>
/// <remarks>
/// ★ KIM BOSHQARADI: o'quv bo'limi, administrator va guruhning O'Z metodisti.
/// ★ KIM TINGLOVCHI BO'LADI: faqat ustoz va kurator. O'quvchi bu yerga
///   tushsa, uning darsi to'lov va ball tizimidan chetda qolib ketardi.
/// </remarks>
public sealed class StaffGroupMemberService(IApplicationDbContext db, TimeProvider clock) : IStaffGroupMemberService
{
    public async Task<IReadOnlyList<StaffGroupMemberDto>> ListAsync(
        long groupId, long actorId, CancellationToken ct = default)
    {
        await LoadAuthorizedGroupAsync(groupId, actorId, ct);

        return await db.StaffGroupMembers.AsNoTracking()
            .Where(m => m.GroupId == groupId)
            .OrderBy(m => m.User!.FullName)
            .Select(m => new StaffGroupMemberDto(m.UserId, m.User!.FullName, m.User.Role.ToString(), m.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<StaffGroupMemberDto> AddAsync(
        long groupId, AddStaffGroupMemberRequest request, long actorId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var group = await LoadAuthorizedGroupAsync(groupId, actorId, ct);
        if (!group.IsActive)
            throw new ConflictException("Guruh arxivlangan.");

        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == request.UserId)
            .Select(u => new { u.Id, u.FullName, u.Role, u.IsActive })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException(nameof(User), request.UserId);

        if (user.Role is not (UserRole.Teacher or UserRole.Assistant))
            throw new ConflictException("Ustozlar guruhiga faqat ustoz yoki yordamchi ustoz qo'shiladi.");

        if (!user.IsActive)
            throw new ConflictException("Foydalanuvchi profili faol emas.");

        var existing = await db.StaffGroupMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.GroupId == groupId && m.UserId == user.Id, ct);
        if (existing is not null)
            return new StaffGroupMemberDto(user.Id, user.FullName, user.Role.ToString(), existing.CreatedAt);

        var now = clock.GetUtcNow();
        db.StaffGroupMembers.Add(new StaffGroupMember
        {
            GroupId = groupId,
            UserId = user.Id,
            AddedById = actorId,
            CreatedAt = now,
        });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Parallel ikki "qo'shish" — unikal indeks ikkinchisini to'xtatdi; natija bir xil.
            if (!await db.StaffGroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == user.Id, ct))
                throw;
        }

        return new StaffGroupMemberDto(user.Id, user.FullName, user.Role.ToString(), now);
    }

    public async Task RemoveAsync(long groupId, long userId, long actorId, CancellationToken ct = default)
    {
        await LoadAuthorizedGroupAsync(groupId, actorId, ct);

        var member = await db.StaffGroupMembers.AsTracking()
            .FirstOrDefaultAsync(m => m.GroupId == groupId && m.UserId == userId, ct);
        if (member is null) return;

        db.StaffGroupMembers.Remove(member);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<StaffGroupMemberDto>> CandidatesAsync(
        long groupId, string? search, long actorId, CancellationToken ct = default)
    {
        await LoadAuthorizedGroupAsync(groupId, actorId, ct);

        var query = db.Users.AsNoTracking()
            .Where(u => u.IsActive
                && (u.Role == UserRole.Teacher || u.Role == UserRole.Assistant)
                && !db.StaffGroupMembers.Any(m => m.GroupId == groupId && m.UserId == u.Id));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // EF SQL'ga lower() qilib tarjima qiladi
            query = query.Where(u => u.FullName.ToLower().Contains(term));
#pragma warning restore CA1304, CA1311, CA1862
        }

        return await query
            .OrderBy(u => u.FullName)
            .Take(30)
            .Select(u => new StaffGroupMemberDto(u.Id, u.FullName, u.Role.ToString(), u.CreatedAt))
            .ToListAsync(ct);
    }

    private async Task<Group> LoadAuthorizedGroupAsync(long groupId, long actorId, CancellationToken ct)
    {
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId, ct)
            ?? throw new NotFoundException(nameof(Group), groupId);

        if (!group.IsStaffGroup)
            throw new ConflictException("Bu ustozlar guruhi emas.");

        var role = await db.Users.AsNoTracking()
            .Where(u => u.Id == actorId && u.IsActive)
            .Select(u => (UserRole?)u.Role)
            .FirstOrDefaultAsync(ct);

        var allowed = role is UserRole.Admin or UserRole.Academic
            || (role == UserRole.Methodist && group.TeacherId == actorId);

        if (!allowed)
            throw new ForbiddenException("Tinglovchilarni faqat guruh metodisti yoki o'quv bo'limi boshqaradi.");

        return group;
    }
}
