using Aban360.Api.ExceptionHandlers;
using Aban360.Api.Extensions;
using Aban360.Api.Filters;
using Aban360.Api.Hubs.Implementations;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

// Add services to the container.
//DI
builder.Services.AddDI();
builder.Services.AddSubscriberRequests(configuration);
builder.Services.AddAuth(configuration);
//builder.Services.AddControllers(options =>
//    options.Filters.Add<EndpointAuthorizationFilter>()
//);
builder.Services.AddHttpContextAccessor();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerService();
builder.Services.AddCaptcha();
builder.Services.AddCustomDbContext(configuration);
builder.Services.AddMigragionsAndSeeds();
builder.AddHangfire();

builder.Services.AddMvc();
builder.Services.AddRazorPages();

builder.Services.AddCustomCors();
builder.Services.AddCustomOptions(configuration);

//Exceptions
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddSingleton<Aban360.Api.Middleware.HttpRequestMetricsBuffer>();
builder.Services.AddHostedService<Aban360.Api.Middleware.HttpRequestMetricsWriter>();

//serilog
//builder.Services.AddSerilog(configuration);

builder.Services
    .AddSerilog(configuration)
    .AddMemoryCache()
    .AddCustomHttpClients(configuration);

builder.Services.AddSignalR();    //todo: replace into configure signalR
builder.Services.AddSingleton<HubConnectionRegistry>();
builder.Services.AddHostedService<HubPresenceHeartbeatService>();

builder.AddStiFonts();

//todo 
//builder.Services.AddTransient<TokenInterceptor>();
var app = builder.Build();
//app.UsePathBase("/aban360");
app.AddSwaggerApp();

// Configure the HTTP request pipeline.

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
        Path.Combine(builder.Environment.ContentRootPath, "lib")),
    RequestPath = "/lib"
});

app.UseRouting();
app.UseMiddleware<Aban360.Api.Middleware.HttpRequestLoggingMiddleware>();
app.UseExceptionHandler("/error");
app.UseCustomCors();
app.UseSerilogInterface();
app.UseAuthentication();
app.UseAuthorization();


app.AddHangfireDashboard(configuration);
//configuration.AddCronjobs();
if (!app.Environment.IsDevelopment())
    configuration.AddCollectBillsCronjob();
app.MapHub<NotifyHub>("/v1/notify-hub", options =>
    options.CloseOnAuthenticationExpiration = configuration.GetValue<bool>("SignalR:CloseOnAuthenticationExpiration"));

app.MapControllers();
app.Run();

public partial class Program { }
