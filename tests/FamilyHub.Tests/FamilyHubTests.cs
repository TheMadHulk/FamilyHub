using FamilyHub.Application.DTOs;
using FamilyHub.Application.Interfaces;
using FamilyHub.Domain.Entities;
using FamilyHub.Domain.Enums;
using FamilyHub.Infrastructure;
using FamilyHub.Infrastructure.Data;
using Microsoft.Extensions.Caching.Memory;
using MongoDB.Driver;

namespace FamilyHub.Tests;

internal sealed class NoOpRotaService : IRotaService
{
    public Task<int> ImportAsync(Stream fileStream, string fileName, Guid? userId, CancellationToken ct = default) =>
        Task.FromResult(0);
    public Task<int> ClearImportedShiftsAsync(string? familyMemberName = null, CancellationToken ct = default) =>
        Task.FromResult(0);
    public Task<IReadOnlyList<ShiftDto>> GetShiftsAsync(DateOnly from, DateOnly to, string? familyMemberName = null, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ShiftDto>>([]);
    public Task SyncMidhunRoutineAsync(
        DateOnly from,
        DateOnly to,
        string? addedBy = null,
        string? source = null,
        CancellationToken ct = default) =>
        Task.CompletedTask;
}

public class CalendarServiceTests
{
    private static async Task<FamilyHubDatabase?> TryCreateDbAsync()
    {
        var connectionString = Environment.GetEnvironmentVariable("MONGODB_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString)) return null;

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase("familyhub_test_" + Guid.NewGuid().ToString("N"));
        return new FamilyHubDatabase(database);
    }

    [Fact]
    public async Task CreateEvent_AddsToDatabase()
    {
        var db = await TryCreateDbAsync();
        if (db is null) return;

        await db.FamilyMembers.InsertOneAsync(
            new FamilyMember { Id = Guid.NewGuid(), Name = "Binta", Role = FamilyMemberRole.Adult });

        var service = new CalendarService(db, new NoOpRotaService());
        var result = await service.CreateAsync(new CreateCalendarEventRequest(
            "Annual Leave", null,
            DateTime.UtcNow.Date, DateTime.UtcNow.Date.AddDays(1),
            true, "Leave", null, "Test User", "Manual"));

        Assert.Equal("Annual Leave", result.Title);
        Assert.Equal(1, await db.CalendarEvents.CountDocumentsAsync(FilterDefinition<CalendarEvent>.Empty));
    }

    [Fact]
    public async Task FindFreeWeekends_ReturnsWeekendsWithoutEvents()
    {
        var db = await TryCreateDbAsync();
        if (db is null) return;

        var service = new CalendarService(db, new NoOpRotaService());
        var weekends = await service.FindFreeWeekendsAsync(4);
        Assert.NotEmpty(weekends);
    }
}

public class AiToolExecutorTests
{
    [Fact]
    public async Task AddShoppingItem_AddsItem()
    {
        var connectionString = Environment.GetEnvironmentVariable("MONGODB_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString)) return;

        var client = new MongoClient(connectionString);
        var db = new FamilyHubDatabase(client.GetDatabase("familyhub_test_" + Guid.NewGuid().ToString("N")));

        var user = new User { Id = Guid.NewGuid(), Email = "test@test.com", GoogleSubjectId = "sub", DisplayName = "Test" };
        await db.Users.InsertOneAsync(user);

        var shopping = new ShoppingListService(db);
        var meals = new MealPlannerService(db);
        var rota = new RotaService(
            db,
            Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.RotaOptions()),
            new TestHttpClientFactory(),
            new MemoryCache(new MemoryCacheOptions()));
        var calendar = new CalendarService(db, rota);
        var scheduling = new SchedulingQueryService(db);
        var vault = new FamilyVaultService(db, new VaultEncryptionService(Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.VaultOptions())));
        var vaultSession = new VaultSessionService(Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.VaultOptions()));
        var familySettings = new FamilySettingsService(db, new TestHttpClientFactory());
        var weather = new WeatherService(familySettings, new TestHttpClientFactory(), new MemoryCache(new MemoryCacheOptions()));

        var executor = new AiToolExecutor(calendar, shopping, meals, rota, scheduling, vault, familySettings, weather, vaultSession, db);
        var result = await executor.ExecuteAsync(user.Id, "AddShoppingItem", """{"name":"Milk"}""");
        Assert.Contains("Milk", result);
    }

    [Fact]
    public async Task CreateCalendarEvent_ConvertsOffsetInputToUtc()
    {
        var connectionString = Environment.GetEnvironmentVariable("MONGODB_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString)) return;

        var client = new MongoClient(connectionString);
        var db = new FamilyHubDatabase(client.GetDatabase("familyhub_test_" + Guid.NewGuid().ToString("N")));

        var user = new User { Id = Guid.NewGuid(), Email = "test2@test.com", GoogleSubjectId = "sub2", DisplayName = "Test2" };
        await db.Users.InsertOneAsync(user);

        var shopping = new ShoppingListService(db);
        var meals = new MealPlannerService(db);
        var rota = new RotaService(
            db,
            Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.RotaOptions()),
            new TestHttpClientFactory(),
            new MemoryCache(new MemoryCacheOptions()));
        var calendar = new CalendarService(db, rota);
        var scheduling = new SchedulingQueryService(db);
        var vault = new FamilyVaultService(db, new VaultEncryptionService(Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.VaultOptions())));
        var vaultSession = new VaultSessionService(Microsoft.Extensions.Options.Options.Create(new FamilyHub.Application.Options.VaultOptions()));
        var familySettings = new FamilySettingsService(db, new TestHttpClientFactory());
        var weather = new WeatherService(familySettings, new TestHttpClientFactory(), new MemoryCache(new MemoryCacheOptions()));

        var executor = new AiToolExecutor(calendar, shopping, meals, rota, scheduling, vault, familySettings, weather, vaultSession, db);
        await executor.ExecuteAsync(user.Id, "CreateCalendarEvent", """{"title":"Offset Test","startUtc":"2026-06-16T13:00:00+02:00","endUtc":"2026-06-16T14:00:00+02:00","eventType":"Appointment"}""");

        var created = await db.CalendarEvents.Find(FilterDefinition<CalendarEvent>.Empty).FirstOrDefaultAsync();
        Assert.NotNull(created);
        Assert.Equal(DateTime.Parse("2026-06-16T11:00:00Z").ToUniversalTime(), created!.StartUtc.ToUniversalTime());
        Assert.Equal(DateTime.Parse("2026-06-16T12:00:00Z").ToUniversalTime(), created.EndUtc.ToUniversalTime());
    }
}

internal sealed class TestHttpClientFactory : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new();
}
