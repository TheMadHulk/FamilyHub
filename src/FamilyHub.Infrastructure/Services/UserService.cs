using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class UserService(FamilyHubDatabase db) : IUserService
{
    public async Task<Guid?> GetUserIdByEmailAsync(string email, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Email == email).FirstOrDefaultAsync(ct);
        return user?.Id;
    }

    public async Task UpsertFromGoogleAsync(string googleSubjectId, string email, string displayName, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.GoogleSubjectId == googleSubjectId).FirstOrDefaultAsync(ct);
        if (user is null)
        {
            user = new User
            {
                Id = Guid.NewGuid(),
                GoogleSubjectId = googleSubjectId,
                Email = email,
                DisplayName = displayName
            };
            await db.Users.InsertOneAsync(user, cancellationToken: ct);

            var members = await db.FamilyMembers.Find(_ => true).ToListAsync(ct);
            var member = members.FirstOrDefault(m =>
                m.Name.Equals(displayName, StringComparison.OrdinalIgnoreCase)
                || email.Contains(m.Name, StringComparison.OrdinalIgnoreCase));
            if (member is not null)
            {
                member.LinkedUserId = user.Id;
                await db.FamilyMembers.ReplaceOneAsync(m => m.Id == member.Id, member, cancellationToken: ct);
            }
        }
        else
        {
            user.Email = email;
            user.DisplayName = displayName;
            await db.Users.ReplaceOneAsync(u => u.Id == user.Id, user, cancellationToken: ct);
        }
    }
}
