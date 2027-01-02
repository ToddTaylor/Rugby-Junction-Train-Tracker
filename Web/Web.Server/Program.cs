using Mapster;
using MapsterMapper;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Web.Server.BackgroundServices;
using Web.Server.Data;
using Web.Server.Enums;
using Web.Server.Hubs;
using Web.Server.Mappers;
using Web.Server.Middleware;
using Web.Server.Providers;
using Web.Server.Repositories;
using Web.Server.Services;
using Web.Server.Services.Rules;

// Configure Serilog from appsettings.json (with fallback to code-based configuration)
var configuration = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production"}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .Build();

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(configuration)
    .CreateLogger();

try
{
    var env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Production";
    Log.Information("Starting Web Server application - Environment: {Environment}", env);

    var builder = WebApplication.CreateBuilder(args);

    // Use Serilog for logging
    builder.Host.UseSerilog();

    // Add configuration files
    builder.Configuration
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
        .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
        .AddEnvironmentVariables();

    if (builder.Environment.IsDevelopment())
    {
        builder.Configuration.AddUserSecrets<Program>(optional: true);
    }

    var corsPolicyName = "AllowFrontend";

    // Register services
    builder.Services.AddCors(options =>
    {
        options.AddPolicy(name: corsPolicyName, policy =>
        {
            policy.SetIsOriginAllowed(origin =>
                origin.EndsWith(".rugbyjunction.us", StringComparison.OrdinalIgnoreCase) ||
                origin == "https://localhost:53848") // Frontend origin
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials(); // Needed for SignalR or cookies
        });
    });

    // Register Mapster mappings from the server assembly.
    var mapsterConfig = TypeAdapterConfig.GlobalSettings;
    mapsterConfig.Scan(typeof(MapsterProfile).Assembly);
    builder.Services.AddSingleton(mapsterConfig);
    builder.Services.AddSingleton<IMapper, ServiceMapper>();

    // Add services to the container.
    builder.Services.AddControllers()
        .AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });
    // Compresses the map data, scripts and styles (see the UseWhen below). The rail-lines GeoJSON shrinks to about a fifth of its size.
    builder.Services.AddResponseCompression(options =>
    {
        options.EnableForHttps = true;
        options.Providers.Add<BrotliCompressionProvider>();
        options.Providers.Add<GzipCompressionProvider>();
        options.MimeTypes = ["application/json", "text/javascript", "application/javascript", "text/css", "image/svg+xml"];
    });
    builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.Optimal);
    builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.Optimal);
    builder.Services.AddSignalR(options =>
    {
        // Azure free tier web app does not support WebSockets, so we need to use Server-Sent Events
        options.SupportedProtocols.Add(HttpTransportType.WebSockets.ToString());
        // Detailed errors send exception messages to the browser, so they stay off outside Development.
        options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    });

    // Add DbContext with SQLite connection string
    builder.Services.AddDbContext<TelemetryDbContext>(options =>
       options.UseSqlite(builder.Configuration.GetConnectionString("TelemetryDatabase")));

    // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
        var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
        options.IncludeXmlComments(xmlPath, includeControllerXmlComments: true);
        options.EnableAnnotations();
        options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
        {
            Title = "Train Telemetry API",
            Version = "v1",
            Description = "API for reporting train telemetry data for train tracking."
        });
        options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
        {
            Description = "API Key needed to access the endpoints. Add it to the request headers using the key 'X-Api-Key'.",
            Type = SecuritySchemeType.ApiKey,
            Name = "X-Api-Key",
            In = ParameterLocation.Header,
            Scheme = "ApiKeyScheme"
        });

        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "ApiKey"
                },
                Scheme = "ApiKeyScheme",
                Name = "ApiKey",
                In = ParameterLocation.Header
            },
            new List<string>()
        }
        });
    });

    // Custom repositories
    builder.Services.AddScoped<IBeaconRepository, BeaconRepository>();
    builder.Services.AddScoped<IBeaconRailroadRepository, BeaconRailroadRepository>();
    builder.Services.AddScoped<IBeaconDiagnosticsRepository, BeaconDiagnosticsRepository>();
    builder.Services.AddScoped<IBeaconServerStateRepository, BeaconServerStateRepository>();
    builder.Services.AddScoped<IBeaconDeviceKeyRepository, BeaconDeviceKeyRepository>();
    builder.Services.AddScoped<IBeaconCommandRepository, BeaconCommandRepository>();
    builder.Services.AddScoped<IMapPinRepository, MapPinRepository>();
    builder.Services.AddScoped<IMapPinHistoryRepository, MapPinHistoryRepository>();
    builder.Services.AddScoped<IMapPinMergeRepository, MapPinMergeRepository>();
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<IContributionRepository, ContributionRepository>();
    builder.Services.AddScoped<IRailroadRepository, RailroadRepository>();
    builder.Services.AddScoped<ISubdivisionRepository, SubdivisionRepository>();
    builder.Services.AddScoped<ITelemetryRepository, TelemetryRepository>();
    builder.Services.AddScoped<IUserTrackedPinRepository, UserTrackedPinRepository>();
    builder.Services.AddScoped<IUserSettingsRepository, UserSettingsRepository>();
    builder.Services.AddScoped<ISubdivisionTrackageRightRepository, SubdivisionTrackageRightRepository>();
    builder.Services.AddScoped<IAmtrakTrackedTrainRepository, AmtrakTrackedTrainRepository>();
    builder.Services.AddScoped<IAmtrakPollingConfigurationRepository, AmtrakPollingConfigurationRepository>();
    builder.Services.AddScoped<IPassengerMapPinRepository, PassengerMapPinRepository>();

    // Map pin processors - register each processor
    builder.Services.AddScoped<Web.Server.Services.Processors.DpuMapPinProcessor>();
    builder.Services.AddScoped<Web.Server.Services.Processors.HotEotMapPinProcessor>();

    // Custom services
    builder.Services.AddScoped<IBeaconService, BeaconService>();
    builder.Services.AddScoped<IBeaconRailroadService, BeaconRailroadService>();
    builder.Services.AddScoped<IServerHealthService, ServerHealthService>();
    builder.Services.AddScoped<IServerCommandService, ServerCommandService>();

    // Register MapPinService with processor map factory
    builder.Services.AddScoped<IMapPinService>(sp =>
    {
        var dpu = sp.GetRequiredService<Web.Server.Services.Processors.DpuMapPinProcessor>();
        var hotEot = sp.GetRequiredService<Web.Server.Services.Processors.HotEotMapPinProcessor>();

        var processorMap = new Dictionary<string, Web.Server.Services.Processors.IMapPinProcessor>
        {
            { SourceEnum.DPU, dpu },
            { SourceEnum.HOT, hotEot },
            { SourceEnum.EOT, hotEot },
        };

        return new MapPinService(
            sp.GetRequiredService<Web.Server.Services.IBeaconRailroadService>(),
            sp.GetRequiredService<Web.Server.Services.IMapPinHistoryService>(),
            sp.GetRequiredService<Web.Server.Repositories.IMapPinRepository>(),
            sp.GetRequiredService<Microsoft.AspNetCore.SignalR.IHubContext<Web.Server.Hubs.NotificationHub>>(),
            sp.GetRequiredService<MapsterMapper.IMapper>(),
            sp.GetRequiredService<Web.Server.Providers.ITimeProvider>(),
            sp.GetRequiredService<Web.Server.Repositories.ITelemetryRepository>(),
            sp.GetRequiredService<Web.Server.Services.Rules.IMapPinRuleEngine>(),
            sp.GetRequiredService<Web.Server.Services.Rules.ITelemetryRuleEngine>(),
            sp.GetRequiredService<Web.Server.Repositories.ISubdivisionTrackageRightRepository>(),
            sp.GetRequiredService<Web.Server.Repositories.IUserTrackedPinRepository>(),
            sp.GetRequiredService<Web.Server.Services.IMapPinMergeService>(),
            sp.GetRequiredService<Web.Server.Services.ITrainsBetweenBeaconsStore>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Web.Server.Services.MapPinService>>(),
            sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
            processorMap);
    });

    builder.Services.AddScoped<IMapPinHistoryService, MapPinHistoryService>();
    builder.Services.AddScoped<IMapPinMergeService, MapPinMergeService>();
    builder.Services.AddScoped<IUserService, UserService>();
    builder.Services.AddScoped<IContributionService, ContributionService>();
    builder.Services.AddScoped<IRailroadService, RailroadService>();
    builder.Services.AddScoped<ISubdivisionService, SubdivisionService>();
    builder.Services.AddScoped<ITelemetryService, TelemetryService>();
    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IUserTrackedPinService, UserTrackedPinService>();
    builder.Services.AddScoped<IUserSettingsService, UserSettingsService>();
    builder.Services.AddScoped<ISubdivisionTrackageRightService, SubdivisionTrackageRightService>();
    builder.Services.AddScoped<IEmailService, EmailService>();
    builder.Services.AddScoped<IAmtrakConfigurationService, AmtrakConfigurationService>();
    builder.Services.AddScoped<IPassengerMapPinService, PassengerMapPinService>();
    builder.Services.AddHttpClient<IPassengerRailProviderClient, AmtrakerPassengerProviderClient>(client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["PassengerRailProviders:Amtrak:BaseUrl"] ?? "https://api.amtraker.com/");
        client.Timeout = TimeSpan.FromSeconds(15);
    });
    builder.Services.AddSingleton<IPassengerRouteShapeStore, PassengerRouteShapeStore>();
    builder.Services.AddSingleton<ITrainsBetweenBeaconsStore, TrainsBetweenBeaconsStore>();
    builder.Services.AddHttpClient(AmtrakGtfsRefreshService.HttpClientName, client =>
    {
        client.Timeout = TimeSpan.FromMinutes(2);
    });

    // Register telemetry rules - Order matters!
    builder.Services.AddScoped<ITelemetryRule, DpuAntiPingPongRule>();
    builder.Services.AddScoped<ITelemetryRule, EotHotAntiPingPongRule>();
    builder.Services.AddScoped<ITelemetryRule, TrainSpeedSanityCheckRule>();
    builder.Services.AddScoped<ITelemetryRuleEngine, TelemetryRuleEngine>();

    // Register map pin rules - Order matters!
    builder.Services.AddScoped<IMapPinRule, TrackageRightsRule>();
    builder.Services.AddScoped<IMapPinRuleEngine, MapPinRuleEngine>();

    builder.Services.AddScoped<ITimeProvider, SystemTimeProvider>();

    builder.Services.AddHostedService<BeaconRailroadHealthService>();
    builder.Services.AddHostedService<RecordCleanupService>();
    builder.Services.AddHostedService<TelemetryConsumerService>();
    builder.Services.AddHostedService<PassengerRailPollingService>();
    builder.Services.AddHostedService<AmtrakGtfsRefreshService>();
    builder.Services.AddHostedService<ServerHealthMonitorService>();
    builder.Services.AddHostedService<TrainsBetweenBeaconsMonitorService>();

    var app = builder.Build();

    // CORS must come early in the pipeline
    app.UseCors(corsPolicyName);

    // Automatically creates DB and applies migrations.
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<TelemetryDbContext>();
        try
        {
            dbContext.Database.Migrate();
            SeedData.SeedDatabase(dbContext);
        }
        catch (Exception ex)
        {
            File.WriteAllText("db-migration-error.txt", ex.ToString());
            throw;
        }
    }

    // Use the API Key Middleware
    app.UseMiddleware<Web.Server.Middleware.ApiKeyMiddleware>();

    // Use the Auth Token Middleware (updates LastLogin)
    app.UseMiddleware<Web.Server.Middleware.AuthTokenMiddleware>();

    app.UseDefaultFiles();

    // Only public files are compressed, so API responses that carry tokens are never exposed to compression side channels.
    app.UseWhen(context => StaticFileCaching.IsCompressed(context.Request.Path), files => files.UseResponseCompression());

    // Enable .geojson file serving
    var provider = new FileExtensionContentTypeProvider();
    provider.Mappings[".geojson"] = "application/json";

    app.UseStaticFiles(new StaticFileOptions
    {
        ContentTypeProvider = provider,
        OnPrepareResponse = StaticFileCaching.Apply
    });

    // Route after static files so the /docs fallback below cannot claim user guide files before they are served.
    app.UseRouting();

    // Configure the HTTP request pipeline.

    // The API description lists every endpoint and its payloads, so it is served in Development only.
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger(options =>
        {
            options.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi2_0;
        });
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Telemetry API v1");
        });
    }

    app.UseHttpsRedirection();

    app.UseAuthorization();

    app.MapControllers();
    app.MapHub<NotificationHub>("/hubs/notificationhub");
    // Unknown user guide URLs get the Docusaurus 404 page instead of the React app.
    var pageOptions = new StaticFileOptions { OnPrepareResponse = StaticFileCaching.Apply };
    app.MapFallbackToFile("/docs/{**path}", "docs/404.html", pageOptions);
    app.MapFallbackToFile("/index.html", pageOptions);

    if (app.Environment.IsDevelopment())
    {
        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        lifetime.ApplicationStarted.Register(() =>
        {
            var url = app.Urls.FirstOrDefault(u => u.StartsWith("https")) ?? app.Urls.FirstOrDefault();
            if (url != null)
                Process.Start(new ProcessStartInfo($"{url}/swagger") { UseShellExecute = true });
        });
    }

    app.Run();

}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
