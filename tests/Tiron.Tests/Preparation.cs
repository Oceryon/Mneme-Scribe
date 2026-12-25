using System.IO;
using System.Runtime.CompilerServices;

namespace Tiron.Tests;

static class Preparation
{
    /// <summary>Les essais ne lisent ni n'écrivent jamais les réglages et les transcriptions de la personne.</summary>
    [ModuleInitializer]
    internal static void ALEcart()
    {
        var d = Directory.CreateTempSubdirectory("tiron-essais-").FullName;
        Environment.SetEnvironmentVariable("TIRON_DONNEES", d);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Directory.Delete(d, true); } catch (IOException) { } };
    }
}
