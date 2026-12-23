using System.Text.Json;

namespace Bravo.Core.Json;

internal sealed record JsonMemberError(string Name, JsonException Exception);
