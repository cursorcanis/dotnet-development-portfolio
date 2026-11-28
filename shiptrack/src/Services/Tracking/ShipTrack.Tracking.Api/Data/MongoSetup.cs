using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;
using MongoDB.Driver.Core.Extensions.DiagnosticSources;
using ShipTrack.Tracking.Api.Domain;
using ShipTrack.ServiceDefaults;

namespace ShipTrack.Tracking.Api.Data;

public static class MongoSetup
{
    public const string ActivitySource = "MongoDB.Driver.Core.Extensions.DiagnosticSources";
    private static int _registered;

    /// <summary>camelCase fields, enums as strings, DateTimeOffset as native BSON dates.</summary>
    public static void RegisterConventions()
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1)
        {
            return;
        }

        ConventionRegistry.Register("shiptrack", new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new EnumRepresentationConvention(BsonType.String),
            new IgnoreExtraElementsConvention(true),
        }, _ => true);

        BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        BsonSerializer.RegisterSerializer(new DateTimeOffsetSerializer(BsonType.DateTime));
    }

    public static IHostApplicationBuilder AddTrackingMongo(this IHostApplicationBuilder builder)
    {
        RegisterConventions();
        var connectionString = builder.Configuration.GetRequiredConnectionString("TrackingDb");
        var url = MongoUrl.Create(connectionString);

        builder.Services.AddSingleton<IMongoClient>(_ =>
        {
            var settings = MongoClientSettings.FromUrl(url);
            settings.ClusterConfigurator = cb => cb.Subscribe(new DiagnosticsActivityEventSubscriber());
            return new MongoClient(settings);
        });
        builder.Services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(url.DatabaseName ?? "shiptrack-tracking"));
        builder.Services.AddSingleton<ShipmentRepository>();

        builder.Services.AddHealthChecks().AddMongoDb(
            sp => sp.GetRequiredService<IMongoClient>(),
            name: "mongodb",
            tags: [ServiceDefaultsExtensions.ReadyTag]);

        return builder;
    }
}
