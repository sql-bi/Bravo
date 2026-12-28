using System.Collections.Generic;

namespace Bravo.Core.Files;

/// <summary>
/// Represents the folder that the user picked to save some files in.
/// </summary>
/// <param name="Path">The path of the folder.</param>
/// <param name="FilesToReplace">
/// The names of the files that already existed, and that the user agreed to replace. Never replace any other file.
/// </param>
internal sealed record SaveFolder(string Path, IReadOnlyCollection<string> FilesToReplace);
