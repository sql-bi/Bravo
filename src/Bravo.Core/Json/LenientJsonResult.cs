using System.Collections.Generic;

namespace Bravo.Core.Json;

/// <summary>
/// An object read from the valid members of a JSON object, and an error for each member that isn't valid.
/// </summary>
internal sealed record LenientJsonResult<T>(T Value, IReadOnlyList<JsonMemberError> Errors);
