using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Aviato.Models;
using Aviato.Data;

namespace Aviato.Controllers
{
    [Route("[controller]/[action]")]
    public class SpotifyAuthController : Controller
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<SpotifyAuthController> _logger;
        private readonly AppDbContext _context;


        public SpotifyAuthController(IHttpClientFactory httpClientFactory, ILogger<SpotifyAuthController> logger, AppDbContext context)
        {
            _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }


        /// <summary>
        /// Redirects the user to Spotify's OAuth consent screen.
        /// </summary>
        [HttpGet]
        public IActionResult Login(string? returnUrl = "/")
        {
            var props = new Microsoft.AspNetCore.Authentication.AuthenticationProperties
            {
                RedirectUri = returnUrl ?? "/"
            };

            // "Spotify" is the authentication scheme configured in Program.cs
            return Challenge(props, "Spotify");
        }


        [Authorize]
        [HttpGet]
        public async Task<IActionResult> TopSong()
        {
            try
            {
                var accessToken = await HttpContext.GetTokenAsync("access_token");
                if (string.IsNullOrEmpty(accessToken))
                {
                    _logger.LogWarning("Access token was not found in the authentication session.");
                    // Redirect to login so the user can authenticate; preserve returnUrl to come back here.
                    var returnUrl = Url.Action("TopSong", "SpotifyAuth") ?? "/";
                    return RedirectToAction("Login", "SpotifyAuth", new { returnUrl });
                }

                var client = _httpClientFactory.CreateClient();
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

                // Request user's top tracks (limit 1)
                using var response = await client.GetAsync("https://api.spotify.com/v1/me/top/tracks?limit=1");
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Spotify API returned non-success status {StatusCode}: {Body}", response.StatusCode, body);
                    return View("TopSong", new Aviato.Models.TopSongViewModel { ErrorMessage = $"Spotify API returned {(int)response.StatusCode}" });
                }

                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("items", out var items) && items.GetArrayLength() > 0)
                {
                    var first = items[0];

                    var name = first.GetProperty("name").GetString() ?? "(unknown)";
                    var artists = first.GetProperty("artists")
                                       .EnumerateArray()
                                       .Select(a => a.GetProperty("name").GetString() ?? string.Empty)
                                       .Where(s => !string.IsNullOrWhiteSpace(s))
                                       .ToArray();
                    var artistStr = artists.Length > 0 ? string.Join(", ", artists) : "(unknown)";

                    string? spotifyUrl = null;
                    if (first.TryGetProperty("external_urls", out var external) && external.TryGetProperty("spotify", out var spotify))
                    {
                        spotifyUrl = spotify.GetString();
                    }

                    string? coverUrl = null;
                    if (first.TryGetProperty("album", out var album) && album.TryGetProperty("images", out var images) && images.ValueKind == System.Text.Json.JsonValueKind.Array && images.GetArrayLength() > 0)
                    {
                        // Choose the first/primary image if available
                        coverUrl = images[0].GetProperty("url").GetString();
                    }

                    var model = new Aviato.Models.TopSongViewModel
                    {
                        Name = name,
                        Artists = artists,
                        ArtistDisplay = artistStr,
                        SpotifyUrl = spotifyUrl,
                        CoverImageUrl = coverUrl
                    };
                    // Guardar en SQLite
                    var record = new SongRecord
                    {
                        UserName = User.Identity?.Name ?? "Unknown",
                        SongName = name,
                        Artists = artistStr,
                        SpotifyUrl = spotifyUrl,
                        RetrievedAt = DateTime.UtcNow
                    };

                    _context.SongRecords.Add(record);
                    await _context.SaveChangesAsync();


                    // Render a Razor view named TopSong (Views/SpotifyAuth/TopSong.cshtml) with the model
                    return View("TopSong", model);
                }

                return View("TopSong", new Aviato.Models.TopSongViewModel { ErrorMessage = "No top tracks found for this user." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error while fetching top song from Spotify.");
                return View("TopSong", new Aviato.Models.TopSongViewModel { ErrorMessage = "An error occurred while fetching top song." });
            }
        }

        /// <summary>
        /// Signs the user out of the local application (clears the auth cookie).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }
    }
}
