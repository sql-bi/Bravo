using System.Collections.Generic;
using Bravo.Host.DataModel;

namespace Bravo.Host.Features.FormatDax;

/// <summary>
/// Represents the expressions to format. It has no names of measures, because the DAX Formatter service must never get
/// them.
/// </summary>
internal sealed record FormatDaxRequest(
    IReadOnlyList<string> Expressions,
    FormatOptionsInfo Options,
    ModelSourceInfo Source);
