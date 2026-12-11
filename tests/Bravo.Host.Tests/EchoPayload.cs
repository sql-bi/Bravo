namespace Bravo.Host.Tests;

public sealed record EchoPayload(string Name, EchoColor Color, string? Note = null);
