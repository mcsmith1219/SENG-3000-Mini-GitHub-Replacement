using MiniGitHub.Client.Components;
using MiniGitHub.Client.Services;

// MiniGitHub web client: a Blazor Web App using interactive server rendering. Pages call the MiniGitHub API
// from the server through MiniGitHubApi, so the browser only talks to this app.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddScoped<AuthSession>();
builder.Services.AddHttpClient<MiniGitHubApi>(client =>
{
    // Aspire service discovery (services__api__http__0) wins when present; otherwise use Api:BaseUrl.
    var baseUrl = builder.Configuration["services:api:https:0"]
                  ?? builder.Configuration["services:api:http:0"]
                  ?? builder.Configuration["Api:BaseUrl"]
                  ?? "http://localhost:5035";
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
