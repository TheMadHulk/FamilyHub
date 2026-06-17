using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure.Data;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure;

public class FamilyVaultService(
    FamilyHubDatabase db,
    IVaultEncryptionService encryption) : IFamilyVaultService
{
    public async Task<bool> HasPinAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        return user?.VaultPinHash is not null;
    }

    public async Task SetPinAsync(Guid userId, string pin, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstAsync(ct);
        user.VaultPinHash = BCrypt.Net.BCrypt.HashPassword(pin);
        await db.Users.ReplaceOneAsync(u => u.Id == userId, user, cancellationToken: ct);
    }

    public async Task<bool> VerifyPinAsync(Guid userId, string pin, CancellationToken ct = default)
    {
        var user = await db.Users.Find(u => u.Id == userId).FirstOrDefaultAsync(ct);
        if (user?.VaultPinHash is null) return false;
        return BCrypt.Net.BCrypt.Verify(pin, user.VaultPinHash);
    }

    public async Task<IReadOnlyList<FamilyRecordDto>> GetRecordsAsync(Guid familyMemberId, bool reveal, CancellationToken ct = default)
    {
        var records = await db.FamilyRecords.Find(r => r.FamilyMemberId == familyMemberId).ToListAsync(ct);
        var memberName = await MongoQueries.GetMemberNameAsync(db, familyMemberId, ct) ?? "Unknown";

        return records.Select(r =>
        {
            var plain = reveal ? encryption.Decrypt(r.EncryptedValue) : encryption.Mask(encryption.Decrypt(r.EncryptedValue));
            return new FamilyRecordDto(r.Id, memberName, r.RecordType.ToString(), plain, r.ExpiresAt);
        }).ToList();
    }

    public async Task<FamilyRecordDto> UpsertRecordAsync(Guid familyMemberId, string recordType, string value, DateOnly? expiresAt, CancellationToken ct = default)
    {
        var type = Enum.Parse<FamilyRecordType>(recordType, ignoreCase: true);
        var record = await db.FamilyRecords
            .Find(r => r.FamilyMemberId == familyMemberId && r.RecordType == type)
            .FirstOrDefaultAsync(ct);

        if (record is null)
        {
            record = new FamilyRecord
            {
                Id = Guid.NewGuid(),
                FamilyMemberId = familyMemberId,
                RecordType = type
            };
            record.EncryptedValue = encryption.Encrypt(value);
            record.ExpiresAt = expiresAt;
            record.UpdatedAt = DateTime.UtcNow;
            await db.FamilyRecords.InsertOneAsync(record, cancellationToken: ct);
        }
        else
        {
            record.EncryptedValue = encryption.Encrypt(value);
            record.ExpiresAt = expiresAt;
            record.UpdatedAt = DateTime.UtcNow;
            await db.FamilyRecords.ReplaceOneAsync(r => r.Id == record.Id, record, cancellationToken: ct);
        }

        var memberName = await MongoQueries.GetMemberNameAsync(db, familyMemberId, ct) ?? "Unknown";
        return new FamilyRecordDto(record.Id, memberName, record.RecordType.ToString(),
            encryption.Mask(value), record.ExpiresAt);
    }

    public async Task<bool> DeleteRecordAsync(Guid recordId, CancellationToken ct = default)
    {
        var result = await db.FamilyRecords.DeleteOneAsync(r => r.Id == recordId, ct);
        return result.DeletedCount > 0;
    }

    public async Task<IReadOnlyList<FamilyMemberDto>> GetFamilyMembersAsync(CancellationToken ct = default)
    {
        var members = await db.FamilyMembers.Find(_ => true).SortBy(m => m.Name).ToListAsync(ct);
        return members.Select(m => new FamilyMemberDto(m.Id, m.Name, m.Role.ToString())).ToList();
    }
}
