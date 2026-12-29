using System.Net;
using System.Text.RegularExpressions;

namespace LearningBackendAPI.Utils
{
    // Titles and descriptions written in the admin panel's editor are HTML. A push notification can only show plain text.
    public static class PlainText
    {
        private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant;
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);
        private const string Superscript = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        private const string Subscript = "₀₁₂₃₄₅₆₇₈₉";

        /// <summary>The text without tags, with entities decoded and line breaks kept. "a &lt; b" typed as plain text stays as it is.</summary>
        public static string? From(string? html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return html;
            }
            try
            {
                var text = html.Replace("\r", "");
                if (Has(text, @"</?[a-z][^>]*>"))
                {
                    // Line breaks in the HTML source mean nothing; those of the tags below do
                    text = Replace(text, @"<!--.*?-->|<(script|style)\b.*?</\1\s*>", "");
                    text = Replace(text, @"\s+", " ");
                    text = Regex.Replace(text, @"<(sup|sub)\b[^>]*>(\d+)</\1>",
                        m => Raise(m.Groups[2].Value, m.Groups[1].Value.Equals("sup", StringComparison.OrdinalIgnoreCase) ? Superscript : Subscript), Options, Limit);
                    text = Replace(text, @"<li\b[^>]*>", "\n• ");
                    text = Replace(text, @"<br\s*/?>|</?(div|p|h[1-6]|tr|ul|ol|table|blockquote)\b[^>]*>", "\n");
                    text = Replace(text, @"</t[dh]\s*>", "  ");
                    text = Replace(text, @"</?[a-z][^>]*>", "");
                }
                text = WebUtility.HtmlDecode(text).Replace('\u00a0', ' ');
                text = Replace(text, @"[ \t]+", " ");
                return Replace(text, @" ?\n\s*", "\n").Trim();
            }
            catch (RegexMatchTimeoutException)
            {
                return html;
            }
        }

        private static bool Has(string text, string pattern) => Regex.IsMatch(text, pattern, Options, Limit);
        private static string Replace(string text, string pattern, string with) => Regex.Replace(text, pattern, with, Options, Limit);
        private static string Raise(string digits, string letters) => string.Concat(digits.Select(d => d is >= '0' and <= '9' ? letters[d - '0'] : d));
    }
}
