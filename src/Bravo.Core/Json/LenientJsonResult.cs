using System.Collections.Generic;

namespace Bravo.Core.Json;

internal sealed record LenientJsonResult<T>(T Value, IReadOnlyList<JsonMemberError> Errors);
