
using System.Security.Cryptography;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// The installer writes a generated image-signing key into appsettings.json when none is set, which
// would then get committed. The demo doesn't need a stable key, so give it a fresh one each run.
if (builder.Environment.IsDevelopment() && string.IsNullOrEmpty(builder.Configuration["Umbraco:CMS:Imaging:HMACSecretKey"]))
{
    builder.Configuration["Umbraco:CMS:Imaging:HMACSecretKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}

builder.CreateUmbracoBuilder()
    .AddBackOffice()
    .AddWebsite()
    .AddDeliveryApi()
    .AddComposers()
    .Build();

WebApplication app = builder.Build();


await app.BootUmbracoAsync();


app.UseUmbraco()
    .WithMiddleware(u =>
    {
        u.UseBackOffice();
        u.UseWebsite();
    })
    .WithEndpoints(u =>
    {
        u.UseBackOfficeEndpoints();
        u.UseWebsiteEndpoints();
    });

await app.RunAsync();
