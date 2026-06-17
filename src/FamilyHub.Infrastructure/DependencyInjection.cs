using FamilyHub.Application.Interfaces;
using FamilyHub.Application.Options;
using FamilyHub.Infrastructure.Data;
using FamilyHub.Infrastructure.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using Quartz;

namespace FamilyHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));

        services.Configure<MongoDbOptions>(configuration.GetSection(MongoDbOptions.SectionName));

        services.AddSingleton<IMongoClient>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<MongoDbOptions>>().Value;
            var connectionString = options.ConnectionString;
            if (string.IsNullOrWhiteSpace(connectionString))
                connectionString = configuration.GetConnectionString("MongoDB") ?? "";
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("MongoDB connection string is not configured.");
            return new MongoClient(connectionString);
        });

        services.AddSingleton(sp =>
        {
            var client = sp.GetRequiredService<IMongoClient>();
            var dbName = sp.GetRequiredService<IOptions<MongoDbOptions>>().Value.DatabaseName;
            return client.GetDatabase(dbName);
        });

        services.AddSingleton<FamilyHubDatabase>();

        services.AddMemoryCache();
        services.AddHttpClient();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IShoppingListService, ShoppingListService>();
        services.AddScoped<IMealPlannerService, MealPlannerService>();
        services.AddScoped<IRotaService, RotaService>();
        services.AddScoped<IFamilyVaultService, FamilyVaultService>();
        services.AddScoped<IFamilySettingsService, FamilySettingsService>();
        services.AddScoped<IWeatherService, WeatherService>();
        services.AddScoped<IGoogleCalendarService, GoogleCalendarService>();
        services.AddScoped<ISchedulingQueryService, SchedulingQueryService>();
        services.AddScoped<IAiToolExecutor, AiToolExecutor>();
        services.AddScoped<IAiService, AiService>();
        services.AddSingleton<IVaultEncryptionService, VaultEncryptionService>();
        services.AddSingleton<IVaultSessionService, VaultSessionService>();

        services.AddQuartz(q =>
        {
            q.AddJob<GoogleCalendarSyncJob>(opts => opts.WithIdentity("google-sync"));
            q.AddTrigger(opts => opts
                .ForJob("google-sync")
                .WithIdentity("google-sync-trigger")
                .WithCronSchedule("0 */15 * * * ?"));

            q.AddJob<CleanupJob>(opts => opts.WithIdentity("cleanup"));
            q.AddTrigger(opts => opts
                .ForJob("cleanup")
                .WithIdentity("cleanup-trigger")
                .WithCronSchedule("0 0 3 ? * SUN"));

            q.AddJob<ReminderJob>(opts => opts.WithIdentity("reminder"));
            q.AddTrigger(opts => opts
                .ForJob("reminder")
                .WithIdentity("reminder-trigger")
                .WithCronSchedule("0 0 7 * * ?"));
        });
        services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

        return services;
    }

    public static async Task InitializeDatabaseAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FamilyHubDatabase>();
        await MongoIndexInitializer.EnsureIndexesAsync(db);
        await SeedData.SeedAsync(db);
    }
}
