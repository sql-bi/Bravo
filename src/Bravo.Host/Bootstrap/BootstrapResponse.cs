namespace Bravo.Host.Bootstrap;

internal sealed record BootstrapResponse(string Version, BootstrapCulture Culture, bool Debug);
