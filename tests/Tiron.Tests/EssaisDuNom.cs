using System.IO;
using Tiron.Appli;
using Xunit;

namespace Tiron.Tests;

/// <summary>Le passage de Mnémé Scribe à Tiron ne doit rien perdre.</summary>
public sealed class EssaisDuNom : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("tiron-nom-").FullName;
    string Dans(string nom) => Path.Combine(_d, nom);
    public void Dispose() => Directory.Delete(_d, true);

    void Ancien()
    {
        Directory.CreateDirectory(Dans(@"Mneme\modeles"));
        File.WriteAllText(Dans(@"Mneme\reglages.json"), "{}");
        Directory.CreateDirectory(Dans(@"Mnémé Scribe\une réunion"));
        File.WriteAllText(Dans(@"Mnémé Scribe\une réunion\transcription.json"), "{}");
    }
    string? Reprendre() => Emplacements.Reprendre(Dans("Mneme"), Dans(@"Oceryon\Tiron"), Dans("Mnémé Scribe"), Dans("Tiron"));

    [Fact]
    public void Tout_change_de_dossier()
    {
        Ancien();
        Assert.Null(Reprendre());
        Assert.True(File.Exists(Dans(@"Oceryon\Tiron\reglages.json")));
        Assert.True(Directory.Exists(Dans(@"Oceryon\Tiron\modeles")));
        Assert.True(File.Exists(Dans(@"Tiron\une réunion\transcription.json")));
        Assert.False(Directory.Exists(Dans("Mneme")) || Directory.Exists(Dans("Mnémé Scribe")));
    }

    [Fact]
    public void Sans_ancienne_version_ne_cree_rien()
    {
        Assert.Null(Reprendre());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_d));
    }

    [Fact]
    public void Un_dossier_occupe_reste_en_service_a_sa_place()
    {
        Ancien();
        Directory.CreateDirectory(Dans("Tiron"));
        Assert.Equal(Dans("Mnémé Scribe"), Reprendre());
        Assert.True(File.Exists(Dans(@"Mnémé Scribe\une réunion\transcription.json")));
    }
}
