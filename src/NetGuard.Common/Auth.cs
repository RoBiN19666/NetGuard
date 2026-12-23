using System;
using System.Security.Cryptography;
using System.Text;

namespace NetGuard
{
    /// <summary>
    /// Challenge/response authentication based on a pre-shared token.
    /// </summary>
    public static class Auth
    {
        public static string NewNonce()
        {
            var bytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }

            return Convert.ToBase64String(bytes);
        }

        public static string ComputeHmac(string token, string command, string nonce)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token ?? string.Empty)))
            {
                byte[] payload = Encoding.UTF8.GetBytes((nonce ?? string.Empty) + "|" + (command ?? string.Empty));
                return Convert.ToBase64String(hmac.ComputeHash(payload));
            }
        }

        /// <summary>
        /// Constant-time comparison of two strings.
        /// </summary>
        public static bool FixedTimeEquals(string left, string right)
        {
            if (left == null || right == null)
            {
                return false;
            }

            int diff = left.Length ^ right.Length;
            int length = Math.Min(left.Length, right.Length);
            for (int i = 0; i < length; i++)
            {
                diff |= left[i] ^ right[i];
            }

            for (int i = length; i < left.Length; i++)
            {
                diff |= left[i];
            }

            for (int i = length; i < right.Length; i++)
            {
                diff |= right[i];
            }

            return diff == 0;
        }

        public static bool IsTokenValid(string expected, string provided)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(provided))
            {
                return false;
            }

            return FixedTimeEquals(expected, provided);
        }
    }
}
