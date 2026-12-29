namespace Bravo.Core.Features.ManageDates;

/// <summary>
/// Specifies which day gives a fiscal year its number. Models store the numbers, so never change them.
/// </summary>
internal enum TypeStartFiscalYear
{
    FirstDayOfFiscalYear = 0,
    LastDayOfFiscalYear = 1,
}
