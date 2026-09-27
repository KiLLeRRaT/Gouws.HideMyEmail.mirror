using Gouws.HideMyEmail.Web.Infrastructure;

if (args.Contains(HealthCheckProbe.Argument))
{
	return await HealthCheckProbe.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHideMyEmail();

var app = builder.Build();
app.Logger.LogInformation("Gouws.HideMyEmail {InformationalVersion} starting",
	AppVersion.InformationalVersion);
await app.InitialiseDatabaseAsync();
app.UseHideMyEmailPipeline();
await app.RunAsync();
return 0;

/// <summary>Entry point; public for <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
