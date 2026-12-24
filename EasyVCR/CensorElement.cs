using System;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace EasyVCR
{
    /// <summary>
    ///     The base class for censor elements.
    /// </summary>
    public abstract class CensorElement
    {
        /// <summary>
        ///     Whether the name is case-sensitive.
        /// </summary>
        protected bool CaseSensitive { get; }

        /// <summary>
        ///     Value to look for.
        /// </summary>
        protected object Value { get; }

        /// <summary>
        ///     Constructor for a new censor element.
        /// </summary>
        /// <param name="value">Value to censor.</param>
        /// <param name="caseSensitive">Whether the value is case-sensitive.</param>
        protected CensorElement(object value, bool caseSensitive)
        {
            Value = value;
            CaseSensitive = caseSensitive;
        }

        /// <summary>
        ///     Checks whether the provided element matches this censor element, accounting for case sensitivity.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <param name="key">The key to check.</param>
        /// <returns>True if the element matches, false otherwise.</returns>
        internal abstract bool Matches(object value, string? key = null);
    }

    /// <summary>
    ///     A censor element, used to define a raw value that should be censored.
    /// </summary>
    public class TextCensorElement : CensorElement
    {
        /// <summary>
        ///     Constructor for a new text censor element.
        /// </summary>
        /// <param name="value">The raw text value of the element to censor.</param>
        /// <param name="caseSensitive">Whether the value is case-sensitive.</param>
        public TextCensorElement(object value, bool caseSensitive) : base(value, caseSensitive)
        {
        }

        /// <summary>
        ///     Checks whether the provided element matches this censor element, accounting for case sensitivity.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <param name="key">The key to check.</param>
        /// <returns>True if the element matches, false otherwise.</returns>
        internal override bool Matches(object value, string? key = null)
        {
            // we only care about the value here
            var inputValueString = value?.ToString() ?? string.Empty;
            var compareValueString = Value?.ToString() ?? string.Empty;
            return CaseSensitive ? inputValueString.Contains(compareValueString) : inputValueString.ToLower().Contains(compareValueString.ToLower());
        }

        /// <summary>
        ///     Replace the provided value with the provided replacement if it matches this censor element.
        ///     Otherwise, return the value as-is.
        /// </summary>
        /// <param name="value">Value to replace.</param>
        /// <param name="replacement">Replacement for the value.</param>
        /// <returns>The value with the replacement inserted if it matches this censor element, otherwise the value as-is.</returns>
        internal string MatchAndReplaceAsNeeded(object value, string replacement)
        {
            // if the passed-in value contains the Value to censor, replace the Value substring with the replacement
            // otherwise, return the original value
            var inputValueString = value?.ToString() ?? string.Empty;
            var compareValueString = Value?.ToString() ?? string.Empty;
            if (compareValueString.Length == 0 || !Matches(value!)) return inputValueString;

            // string.Replace is always case-sensitive (and has no case-insensitive overload in .NET Standard 2.0)
            var options = RegexOptions.CultureInvariant | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
            return Regex.Replace(inputValueString, Regex.Escape(compareValueString), _ => replacement, options);
        }
    }

    /// <summary>
    ///     A censor element, used to define a key-value pair that should be censored.
    /// </summary>
    public class KeyCensorElement : CensorElement
    {
        /// <summary>
        ///     Constructor for a new key censor element.
        /// </summary>
        /// <param name="key">Key of which to censor the corresponding value.</param>
        /// <param name="caseSensitive">Whether the key is case-sensitive.</param>
        public KeyCensorElement(string key, bool caseSensitive) : base(key, caseSensitive)
        {
        }

        /// <summary>
        ///     Checks whether the provided element matches this censor element, accounting for case sensitivity.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <param name="key">The key to check.</param>
        /// <returns>True if the element matches, false otherwise.</returns>
        internal override bool Matches(object value, string? key = null)
        {
            // we only care about the key here
            var compareKeyString = (string)Value;
            return CaseSensitive ? compareKeyString.Equals(key) : compareKeyString.Equals(key, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        ///     Replace any values that appear to belong to this key in unstructured text.
        ///     Recognizes form data (<c>key=value</c>), JSON fragments (<c>"key": "value"</c>) and XML elements (<c>&lt;key&gt;value&lt;/key&gt;</c>).
        /// </summary>
        /// <param name="value">Text to apply the replacement to.</param>
        /// <param name="replacement">Replacement for the values.</param>
        /// <returns>The text with any recognized values replaced.</returns>
        internal string ReplaceInText(string value, string replacement)
        {
            var options = RegexOptions.CultureInvariant | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
            var key = Regex.Escape((string)Value);
            // form data may have the key percent-encoded
            var formKey = $"(?:{key}|{Regex.Escape(Uri.EscapeDataString((string)Value))})";

            // key=value
            value = Regex.Replace(value, $@"(?<![\w.%-])({formKey}=)[^&\s""'<>]+", match => match.Groups[1].Value + replacement, options);
            // "key": "value" (the closing quote may be missing if the body is truncated), "key": 123
            value = Regex.Replace(value, $@"(""{key}""\s*:\s*)(?:""(?:[^""\\]|\\.)*(?:""|\\?\z)|[^\s"",\[\]{{}}]+)", match => $"{match.Groups[1].Value}\"{replacement}\"", options | RegexOptions.Singleline);
            // <key>value</key>
            return Regex.Replace(value, $@"(<{key}(?:\s[^<>]*)?>)[^<]+", match => match.Groups[1].Value + replacement, options);
        }
    }

    /// <summary>
    ///     A censor element, used to define a regex pattern that should be censored.
    /// </summary>
    public class RegexCensorElement : CensorElement
    {
        /// <summary>
        ///     Constructor for a new regex censor element.
        /// </summary>
        /// <param name="pattern">Pattern of the element to censor.</param>
        /// <param name="caseSensitive">Whether the pattern is case-sensitive.</param>
        public RegexCensorElement(string pattern, bool caseSensitive) : base(pattern, caseSensitive)
        {
        }

        /// <summary>
        ///     Replace the provided value with the provided replacement if the value matches the regex pattern.
        ///     Returns the original value if the value does not match the regex pattern.
        /// </summary>
        /// <param name="value">Value to apply the replacement to.</param>
        /// <param name="replacement">Replacement for a detected matching section.</param>
        /// <returns>The value with the replacement inserted, or the original value if no match was found.</returns>
        internal string MatchAndReplaceAsNeeded(object value, string replacement)
        {
            var options = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Singleline;
            if (!CaseSensitive)
            {
                options |= RegexOptions.IgnoreCase;
            }

            var inputValueString = value?.ToString() ?? string.Empty;
            var compareValueString = Value?.ToString() ?? string.Empty;
            return Regex.Replace(
                inputValueString,
                compareValueString,
                replacement,
                options,
                TimeSpan.FromMilliseconds(250)
            );
        }

        /// <summary>
        ///     Checks whether the provided element matches this censor element, accounting for case sensitivity.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <param name="key">The key to check.</param>
        /// <returns>True if the element matches, false otherwise.</returns>
        internal override bool Matches(object value, string? key = null)
        {
            // we only care about the value here
            var options = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Singleline;
            if (!CaseSensitive)
            {
                options |= RegexOptions.IgnoreCase;
            }

            try
            {
                var inputValueString = value?.ToString() ?? string.Empty;
                var compareValueString = Value?.ToString() ?? string.Empty;
                return Regex.IsMatch(
                    inputValueString,
                    compareValueString,
                    options,
                    TimeSpan.FromMilliseconds(250)
                    );
            }
            catch (RegexMatchTimeoutException)
            {
                // we can't tell whether the value is sensitive, so censor it rather than risk recording it
                return true;
            }
        }
    }

    /// <summary>
    ///     A censor element, used to censor anything that looks like a well-known credential, regardless of the key it is stored under.
    ///     Detects EasyPost, AWS, GitHub, Google, Slack and Stripe keys, JSON Web Tokens, Basic/Bearer credentials and private keys.
    ///     This is a safety net, not a replacement for censoring known keys: it can't recognize passwords or other free-form secrets.
    /// </summary>
    public class SecretCensorElement : RegexCensorElement
    {
        // Only add formats that are distinctive enough to not match ordinary data
        private const string SecretPattern =
            @"\bEZ[AT]K[A-Za-z0-9]{54,}" + // EasyPost
            @"|\b(?:AKIA|ASIA)[A-Z2-7]{16}\b" + // AWS
            @"|\bgh[pousr]_[A-Za-z0-9]{36,}|\bgithub_pat_[A-Za-z0-9_]{36,}" + // GitHub
            @"|\bAIza[A-Za-z0-9_-]{35}" + // Google
            @"|\bxox[a-z]-[A-Za-z0-9-]{10,}" + // Slack
            @"|\b(?:sk|rk)_(?:live|test)_[A-Za-z0-9]{16,}|\bwhsec_[A-Za-z0-9]{16,}" + // Stripe
            @"|\beyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]*" + // JSON Web Token
            @"|\b(?:[Bb]earer|[Bb]asic) [A-Za-z0-9+/._~-]{16,}=*" + // Authorization header value
            @"|-----BEGIN [A-Z ]*PRIVATE KEY-----.*?(?:-----END [A-Z ]*PRIVATE KEY-----|\z)";

        /// <summary>
        ///     Constructor for a new secret censor element.
        /// </summary>
        public SecretCensorElement() : base(SecretPattern, true)
        {
        }

        /// <summary>
        ///     Checks whether the provided value contains a well-known credential.
        /// </summary>
        /// <param name="value">The value to check.</param>
        /// <param name="key">The key to check.</param>
        /// <returns>True if the value contains a credential, false otherwise.</returns>
        internal override bool Matches(object value, string? key = null)
        {
            // objects and arrays are searched element by element, so only the secret itself is censored rather than its whole parent
            return !(value is JContainer) && base.Matches(value, key);
        }
    }
}
