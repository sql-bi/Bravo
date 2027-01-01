using System;

namespace Bravo.Host.Features.ManageDates;

internal static class EnumExtensions
{
    extension<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        /// <summary>
        /// Gets the value, or <see langword="null"/> if Bravo doesn't know it. Custom templates and models can contain
        /// any number, such as 455 for the weeks of a quarter.
        /// </summary>
        public TEnum? KnownValue => Enum.IsDefined(value) ? value : null;
    }
}
