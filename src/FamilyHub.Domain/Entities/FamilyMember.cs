using FamilyHub.Domain.Enums;

namespace FamilyHub.Domain.Entities;

public class FamilyMember
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public FamilyMemberRole Role { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Guid? LinkedUserId { get; set; }
}
