using Bravo.Core.AnalysisServices;

namespace Bravo.Host.DataModel;

/// <summary>
/// Represents the model that a request is about. The ID comes from the route and the provider from the services.
/// </summary>
/// <remarks>
/// The handlers take this instead of the provider itself, because ASP.NET Core's analyzer of route handlers crashes on
/// a parameter whose type is a type parameter.
/// </remarks>
internal sealed record ModelRequest<TProvider>(string ModelId, TProvider Provider)
    where TProvider : IModelProvider;
