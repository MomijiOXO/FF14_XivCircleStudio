using System;
using System.Globalization;

namespace XivMediaPlayer.Compositing
{
    internal static class ImageUrlUtility
    {
        // Attachment links carry an 'ex' query parameter holding the link
        // expiry as a hexadecimal Unix timestamp. Once it has passed, the CDN
        // answers 404/403 for that URL forever, so the link can be recognised as
        // dead without touching the network.
        private const long MinPlausibleUnixSeconds = 946_684_800;   // 2000-01-01
        private const long MaxPlausibleUnixSeconds = 4_102_444_800; // 2100-01-01

        public static string? Normalize(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            return url.Trim();
        }

        public static bool IsHttpUrl(string? url)
        {
            if (Normalize(url) is not string normalized) return false;

            return Uri.TryCreate(normalized, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

    }
}
