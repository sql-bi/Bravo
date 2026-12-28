namespace Bravo.Core.Features.ExportData;

internal static class StringExtensions
{
    extension(string text)
    {
        /// <summary>
        /// Returns at most the given number of characters from the start of the text. Never cuts a surrogate pair, such
        /// as an emoji, in half.
        /// </summary>
        public string Truncate(int maxLength)
        {
            if (text.Length <= maxLength)
            {
                return text;
            }

            var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;

            return text[..length];
        }
    }
}
