using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = WebApplication.CreateBuilder(args);

// --- Load .env (optional) and merge into environment variables ---
// You can create a `.env` file in the project root with keys like:
// Authentication__Spotify__ClientId=your-client-id
// Authentication__Spotify__ClientSecret=your-client-secret
//
// Example .env (do NOT commit to source control):
// Authentication__Spotify__ClientId="your-client-id"
// Authentication__Spotify__ClientSecret="your-client-secret"
//
// Add `.env` to your .gitignore (example):
// .env
//
// Simple .env loader: parses KEY=VALUE, supports quoted values and ignores comments/empty lines.
try
{
    var envPath = System.IO.Path.Combine(builder.Environment.ContentRootPath, ".env");
    if (System.IO.File.Exists(envPath))
    {
        foreach (var raw in System.IO.File.ReadAllLines(envPath))
        {
            var line = raw?.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith("#")) continue;

            var idx = line.IndexOf('=');
            if (idx <= 0) continue;

            var key = line.Substring(0, idx).Trim();
            var val = line.Substring(idx + 1).Trim();

            // Remove surrounding single/double quotes if present
            if (val.Length >= 2 &&
                ((val.StartsWith("\"") && val.EndsWith("\"")) || (val.StartsWith("'") && val.EndsWith("'"))))
            {
                val = val.Substring(1, val.Length - 2);
            }

            // Set as environment variable. For hierarchical config keys use __ (double underscore),
            // e.g. Authentication__Spotify__ClientId
            try
            {
                Environment.SetEnvironmentVariable(key, val);
            }
            catch
            {
                // ignore any failure to set environment variables
            }
        }

        Console.WriteLine($".env loaded from {envPath}");
    }
    else
    {
        // It's fine if .env doesn't exist; fall back to configuration / environment variables.
        Console.WriteLine(".env not found; skipping .env loading");
    }
}
catch (Exception ex)
{
    Console.WriteLine("Failed to load .env file: " + ex.Message);
}

// --- Configuration / constants ---
const string spotifyScheme = "Spotify";
const string callbackPath = "/signin-spotify"; // must match Spotify dashboard redirect exactly

// --- Read credentials early and validate ---
// Prefer environment variables (including values just set from .env) and fall back to configuration sources.
var clientId = Environment.GetEnvironmentVariable("Authentication__Spotify__ClientId") ?? builder.Configuration["Authentication:Spotify:ClientId"];
var clientSecret = Environment.GetEnvironmentVariable("Authentication__Spotify__ClientSecret") ?? builder.Configuration["Authentication:Spotify:ClientSecret"];

if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
{
    // Fail fast with a clear error so developer knows what to set
    var msg = @"Spotify ClientId/ClientSecret are not configured.
Provide them in appsettings.json under 'Authentication:Spotify' or via environment variables:
  Authentication__Spotify__ClientId
  Authentication__Spotify__ClientSecret

Example appsettings.json entry:
  ""Authentication"": {
    ""Spotify"": {
      ""ClientId"": ""YOUR_CLIENT_ID"",
      ""ClientSecret"": ""YOUR_CLIENT_SECRET""
    }
  }

IMPORTANT: Also register the exact redirect URI(s) in the Spotify Dashboard, for example:
  https://127.0.0.1:5234" + callbackPath + @"
  https://127.0.0.1:7260" + callbackPath + @"

See Spotify Developer Dashboard => Edit Settings => Redirect URIs.
";
    Console.WriteLine(msg);
    throw new InvalidOperationException("Spotify credentials missing. See console output for instructions.");
}

// --- Services ---
builder.Services.AddControllersWithViews();

// Register a named HttpClient for Spotify API calls (can be used by controllers/services)
builder.Services.AddHttpClient("spotify", client =>
{
    client.BaseAddress = new Uri("https://api.spotify.com/v1/");
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
});

// Authentication: Cookies + OAuth (Spotify)
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = spotifyScheme;
})
.AddCookie(CookieAuthenticationDefaults.AuthenticationScheme)
.AddOAuth(spotifyScheme, options =>
{
    options.ClientId = clientId!;
    options.ClientSecret = clientSecret!;
    options.CallbackPath = new PathString(callbackPath);

    options.AuthorizationEndpoint = "https://accounts.spotify.com/authorize";
    options.TokenEndpoint = "https://accounts.spotify.com/api/token";
    options.UserInformationEndpoint = "https://api.spotify.com/v1/me";

    // scopes required to read top tracks
    options.Scope.Add("user-top-read");

    // persist tokens in the authentication cookie (for short-term use)
    options.SaveTokens = true;

    // map a few user fields into claims
    options.ClaimActions.MapJsonKey(ClaimTypes.NameIdentifier, "id");
    options.ClaimActions.MapJsonKey(ClaimTypes.Name, "display_name");
    options.ClaimActions.MapJsonKey("urn:spotify:profile", "uri");
    options.ClaimActions.MapJsonKey("urn:spotify:country", "country");

    // Defensive: ensure Backchannel exists before configuring it
    if (options.Backchannel == null)
    {
        options.Backchannel = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
    }

    options.Backchannel.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

    options.Events = new OAuthEvents
    {
        OnCreatingTicket = async context =>
        {
            // Debug logging: token presence and masked values (do not print full secrets in logs)
            try
            {
                string Mask(string? t) => string.IsNullOrEmpty(t) ? "(null)" : (t.Length <= 10 ? t : $"{t.Substring(0, 6)}...{t.Substring(t.Length - 4)}");
                Console.WriteLine($"[OAuth] OnCreatingTicket invoked. AccessTokenLength={(context.AccessToken?.Length ?? 0)}, RefreshTokenPresent={(context.RefreshToken != null)}");
                Console.WriteLine($"[OAuth] AccessToken (masked)={Mask(context.AccessToken)}, RefreshToken (masked)={Mask(context.RefreshToken)}");
            }
            catch (Exception ex)
            {
                // Swallow logging errors to avoid breaking the authentication flow
                Console.WriteLine($"[OAuth] Logging failure in OnCreatingTicket: {ex.Message}");
            }

            // Use the access token to fetch user info and populate claims
            var request = new HttpRequestMessage(HttpMethod.Get, context.Options.UserInformationEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", context.AccessToken);

            var response = await context.Backchannel.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, context.HttpContext.RequestAborted);
            response.EnsureSuccessStatusCode();

            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            context.RunClaimActions(payload.RootElement);

            // Additional debug: attempt to log some user fields returned by /v1/me (masked)
            try
            {
                if (payload.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object)
                {
                    string id = payload.RootElement.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "(null)" : "(missing)";
                    string displayName = payload.RootElement.TryGetProperty("display_name", out var dnEl) ? dnEl.GetString() ?? "(null)" : "(missing)";
                    Console.WriteLine($"[OAuth] User info fetched. id={id}, display_name={displayName}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[OAuth] Failed to read user info payload: {ex.Message}");
            }
        },
        OnRemoteFailure = context =>
        {
            // Log the remote failure details to help debugging
            try
            {
                var failureMessage = context.Failure?.Message ?? "(no failure message)";
                Console.WriteLine($"[OAuth] OnRemoteFailure invoked. Failure: {failureMessage}");
                if (context.Failure?.InnerException != null)
                {
                    Console.WriteLine($"[OAuth] InnerException: {context.Failure.InnerException.Message}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[OAuth] Logging failure in OnRemoteFailure: {ex.Message}");
            }

            // Redirect to home and allow app to handle/display friendly error
            context.Response.Redirect("/");
            context.HandleResponse();
            return Task.CompletedTask;
        }
    };
});

// --- Build app ---
var app = builder.Build();

// Print informative redirect URI guidance when the app starts.
// We register a callback so we can read actual server addresses once Kestrel is started.
app.Lifetime.ApplicationStarted.Register(() =>
{
    try
    {
        // Use the configured app.Urls collection (safer and available on WebApplication)
        var addresses = app.Urls?.ToArray() ?? Array.Empty<string>();

        Console.WriteLine();
        Console.WriteLine("=== Spotify OAuth startup information ===");
        Console.WriteLine("Callback path configured in the app: " + callbackPath);
        if (addresses.Length > 0)
        {
            Console.WriteLine("Detected server addresses (register these + callback path in Spotify Dashboard):");
            foreach (var addr in addresses)
            {
                // Ensure we don't duplicate trailing slashes
                var trimmed = addr.TrimEnd('/');
                Console.WriteLine($"  {trimmed}{callbackPath}");
            }
        }
        else
        {
            // Fallback hints (common development ports)
            Console.WriteLine("No server addresses detected at startup. Common local addresses you may need to register:");
            Console.WriteLine($"  https://127.0.0.1:5234{callbackPath}");
            Console.WriteLine($"  https://127.0.0.1:7260{callbackPath}");
            Console.WriteLine($"  http://127.0.0.1:5234{callbackPath}");
        }

    }
    catch (Exception ex)
    {
        Console.WriteLine("Warning: could not print server addresses for Spotify redirect guidance: " + ex.Message);
    }
});

// --- HTTP pipeline ---
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Important: enable authentication before authorization
app.UseAuthentication();
app.UseAuthorization();

// Keep support for MapStaticAssets if your project has it (original template used it).
try
{
    // If the extension method exists it will be invoked; otherwise ignore.
    app.MapStaticAssets();
}
catch
{
    // ignore if not present
}

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}"
);

// Run the app
app.Run();
