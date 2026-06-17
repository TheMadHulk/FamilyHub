using System.Collections.Concurrent;
using FamilyHub.Application.Interfaces;
using FamilyHub.Application.Options;
using Microsoft.Extensions.Options;

namespace FamilyHub.Infrastructure;

public class VaultSessionService(IOptions<VaultOptions> options) : IVaultSessionService
{
    private readonly ConcurrentDictionary<Guid, DateTime> _unlockedUntil = new();

    public bool IsVaultUnlocked(Guid userId)
    {
        if (!_unlockedUntil.TryGetValue(userId, out var until))
            return false;
        if (until < DateTime.UtcNow)
        {
            _unlockedUntil.TryRemove(userId, out _);
            return false;
        }
        return true;
    }

    public void UnlockVault(Guid userId)
    {
        _unlockedUntil[userId] = DateTime.UtcNow.AddMinutes(options.Value.PinSessionMinutes);
    }

    public void LockVault(Guid userId) => _unlockedUntil.TryRemove(userId, out _);
}
