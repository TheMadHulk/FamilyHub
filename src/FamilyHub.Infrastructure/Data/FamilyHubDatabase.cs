using FamilyHub.Domain.Entities;
using MongoDB.Driver;

namespace FamilyHub.Infrastructure.Data;

public class FamilyHubDatabase
{
    public FamilyHubDatabase(IMongoDatabase database)
    {
        Users = database.GetCollection<User>("users");
        FamilyMembers = database.GetCollection<FamilyMember>("familyMembers");
        CalendarEvents = database.GetCollection<CalendarEvent>("calendarEvents");
        Shifts = database.GetCollection<Shift>("shifts");
        ShoppingItems = database.GetCollection<ShoppingItem>("shoppingItems");
        MealPlans = database.GetCollection<MealPlan>("mealPlans");
        FamilyRecords = database.GetCollection<FamilyRecord>("familyRecords");
        RotaImports = database.GetCollection<RotaImport>("rotaImports");
        AiConversations = database.GetCollection<AiConversation>("aiConversations");
        AiActionAudits = database.GetCollection<AiActionAudit>("aiActionAudits");
        FamilySettings = database.GetCollection<FamilySettings>("familySettings");
    }

    public IMongoCollection<User> Users { get; }
    public IMongoCollection<FamilyMember> FamilyMembers { get; }
    public IMongoCollection<CalendarEvent> CalendarEvents { get; }
    public IMongoCollection<Shift> Shifts { get; }
    public IMongoCollection<ShoppingItem> ShoppingItems { get; }
    public IMongoCollection<MealPlan> MealPlans { get; }
    public IMongoCollection<FamilyRecord> FamilyRecords { get; }
    public IMongoCollection<RotaImport> RotaImports { get; }
    public IMongoCollection<AiConversation> AiConversations { get; }
    public IMongoCollection<AiActionAudit> AiActionAudits { get; }
    public IMongoCollection<FamilySettings> FamilySettings { get; }
}
