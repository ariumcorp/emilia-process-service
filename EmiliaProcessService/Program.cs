using EmiliaProcessService;
using Infrastructure.BusinessLayer.Implementations;
using Infrastructure.BusinessLayer.Interfaces;
using Infrastructure.DataAccessLayer;
using Infrastructure.DataAccessLayer.Repositories.Implementations;
using Infrastructure.DataAccessLayer.Repositories.Interfaces;
using Infrastructure.Models;
using Infrastructure.Services.Implementations;
using Infrastructure.Services.Interfaces;
using Microsoft.Extensions.Hosting.WindowsServices;
using System.Diagnostics;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.Configure<WorkerOptions>(
    builder.Configuration.GetSection("Worker"));

builder.Services.Configure<DatabaseOptions>(opts =>
{
    opts.EmiliaDatabaseConnection = builder.Configuration.GetConnectionString("ConnectionStrings");
});

// Services
builder.Services.AddSingleton<IDatabaseService, DatabaseService>();
builder.Services.AddSingleton<ISettingsService, SettingsService>();
builder.Services.AddSingleton<IImagesServices, ImagesServices>();

// Repositories (Data Access Layer)
builder.Services.AddTransient<ISystemConfigurationRepository, SystemConfigurationRepository>();
builder.Services.AddTransient<ISurveyProcessedRepository, SurveyProcessedRepository>();
// Business Layer
builder.Services.AddTransient<ISurveyProcessBusiness, SurveyProcessBusiness>();


var isService = WindowsServiceHelpers.IsWindowsService();

if (isService)
{
    builder.Services.AddWindowsService(options =>
    {
        options.ServiceName = "Emilia Process Service";
    });


    builder.Logging.AddEventLog(settings =>
    {
        settings.SourceName = "EmiliaProcessService";
        settings.LogName = "Application";
    });
}


builder.Services.AddHostedService<Worker>();

var host = builder.Build();

// Si estás depurando (F5) o pasas --console, corre en modo consola
if (Debugger.IsAttached || args.Contains("--console"))
{
    await host.RunAsync();
}
else
{
    // En producción, simplemente Run(); si es servicio, usa WindowsServiceLifetime
    host.Run();
}
