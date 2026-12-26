using System.Runtime.CompilerServices;

namespace Samples.Tests.UnitTesting;

internal static class VerifyInitializer
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        VerifierSettings.ScrubInlineGuids();
        VerifierSettings.ScrubInlineDateTimes("yyyy-MM-ddTHH:mm:ss");
        VerifierSettings.SortPropertiesAlphabetically();
    }
}
