using System;
using System.IO;
using Dax.Vpax.Obfuscator;
using Dax.Vpax.Obfuscator.Common;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class DaxModelExtensions
{
    extension(Dax.Metadata.Model daxModel)
    {
        /// <summary>
        /// Gets a value indicating whether the model is obfuscated. It's also <see langword="true"/> for a file that
        /// another tool deobfuscated, because the library leaves the dictionary's ID in the model.
        /// </summary>
        public bool IsObfuscated => daxModel.ObfuscatorDictionaryId is not null;

        /// <summary>
        /// Brings back the real names and DAX code of the model. If this fails, the model may be only partly
        /// deobfuscated.
        /// </summary>
        public Result Deobfuscate(Stream dictionary)
        {
            try
            {
                new VpaxObfuscator().Deobfuscate(daxModel, ObfuscationDictionary.ReadFrom(dictionary));
                daxModel.ObfuscatorDictionaryId = null;

                return Result.Success;
            }
            // The library doesn't document the exceptions that it throws.
            catch (Exception exception)
            {
                return AnalyzeModelErrors.DeobfuscationFailed(exception);
            }
        }
    }
}
