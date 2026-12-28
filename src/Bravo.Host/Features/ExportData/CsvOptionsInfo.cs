using Bravo.Core.Features.ExportData;

namespace Bravo.Host.Features.ExportData;

/// <summary>
/// Represents the options of a CSV file. Without a delimiter, Bravo uses the list separator of the user's regional
/// format.
/// </summary>
internal sealed record CsvOptionsInfo(CsvEncoding Encoding, bool QuoteText, char? Delimiter = null)
{
    public CsvOptions ToCsvOptions()
    {
        return new CsvOptions(Encoding, Delimiter, QuoteText);
    }
}
