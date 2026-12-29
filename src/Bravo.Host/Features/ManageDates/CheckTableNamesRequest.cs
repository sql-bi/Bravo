using System.Collections.Generic;

namespace Bravo.Host.Features.ManageDates;

internal sealed record CheckTableNamesRequest(IReadOnlyList<string> Names);
