using System;

namespace Aviato.Models
{
    /// <summary>
    /// View model for the user's top song page.
    /// </summary>
    public class TopSongViewModel
    {
        /// <summary>
        /// The track name, or null if none available.
        /// </summary>
        public string? Name { get; set; }

        /// <summary>
        /// Array of artist names. Defaults to an empty array.
        /// </summary>
        public string[] Artists { get; set; } = Array.Empty<string>();

        /// <summary>
        /// A precomputed/display-friendly artist string (e.g. "Artist A, Artist B").
        /// This is set by the controller but if left empty the UI can fall back to joining <see cref="Artists"/>.
        /// </summary>
        public string ArtistDisplay { get; set; } = string.Empty;

        /// <summary>
        /// External Spotify URL for the track (if available).
        /// </summary>
        public string? SpotifyUrl { get; set; }

        /// <summary>
        /// URL for the album/cover image (if available).
        /// </summary>
        public string? CoverImageUrl { get; set; }

        /// <summary>
        /// Optional error message to show if something went wrong fetching the top track.
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// True when a valid song is present (no error and name is set).
        /// </summary>
        public bool HasSong => string.IsNullOrEmpty(ErrorMessage) && !string.IsNullOrWhiteSpace(Name);

        /// <summary>
        /// Returns a display-friendly artist string: prefers <see cref="ArtistDisplay"/> when set,
        /// otherwise joins <see cref="Artists"/>.
        /// </summary>
        public string GetArtistDisplay()
        {
            if (!string.IsNullOrWhiteSpace(ArtistDisplay))
            {
                return ArtistDisplay;
            }

            return (Artists != null && Artists.Length > 0) ? string.Join(", ", Artists) : "(unknown)";
        }
    }
}
