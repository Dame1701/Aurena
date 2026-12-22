// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.IO.Compression;
using System.Text;
using Aurena.Skins;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Skins;

public sealed class SkinImporterTests : IDisposable
{
    private const string ValidManifest = """{"name":"Anime","schemaVersion":1}""";

    private readonly SkinImporter _importer;
    private readonly string _root;
    private readonly string _skinsDirectory;
    private readonly string _tempRoot;

    public SkinImporterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "aurena-skin-import-tests", Path.GetRandomFileName());
        _skinsDirectory = Path.Combine(_root, "skins");
        _tempRoot = Path.Combine(_root, "skins-import-tmp");
        Directory.CreateDirectory(_root);
        _importer = new SkinImporter(_skinsDirectory, _tempRoot, NullLogger<SkinImporter>.Instance);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Valid_pack_installs_a_named_skin_folder_with_its_assets()
    {
        var pack = CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest,
            ["fonts/OFL.txt"] = "licence",
            ["textures/bg.png"] = "not-really-a-png"
        });

        var result = await _importer.ImportAsync(pack);

        Assert.True(result.Success);
        Assert.Equal("Anime", result.SkinName);
        var installed = Path.Combine(_skinsDirectory, "Anime");
        Assert.True(File.Exists(Path.Combine(installed, "skin.json")));
        Assert.True(File.Exists(Path.Combine(installed, "fonts", "OFL.txt")));
        Assert.True(File.Exists(Path.Combine(installed, "textures", "bg.png")));
    }

    [Fact]
    public async Task Macos_archive_cruft_is_stripped()
    {
        var pack = CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest,
            ["__MACOSX/._skin.json"] = "resource-fork",
            ["__MACOSX/fonts/._OFL.txt"] = "resource-fork",
            [".DS_Store"] = "finder-junk",
            ["fonts/.DS_Store"] = "finder-junk",
            ["fonts/._MPLUS.ttf"] = "apple-double"
        });

        var result = await _importer.ImportAsync(pack);

        Assert.True(result.Success);
        var installed = Path.Combine(_skinsDirectory, "Anime");
        Assert.False(Directory.Exists(Path.Combine(installed, "__MACOSX")));
        Assert.False(File.Exists(Path.Combine(installed, ".DS_Store")));
        Assert.False(File.Exists(Path.Combine(installed, "fonts", ".DS_Store")));
        Assert.False(File.Exists(Path.Combine(installed, "fonts", "._MPLUS.ttf")));
    }

    [Fact]
    public async Task Entry_escaping_the_root_is_rejected_and_nothing_is_installed()
    {
        var pack = CreateRawPack("Evil.skin", archive =>
        {
            WriteEntry(archive, "skin.json", ValidManifest);
            WriteEntry(archive, "../escape.txt", "pwned");
        });

        var result = await _importer.ImportAsync(pack);

        Assert.False(result.Success);
        Assert.False(Directory.Exists(Path.Combine(_skinsDirectory, "Evil")));
        Assert.False(File.Exists(Path.Combine(_root, "escape.txt")));
    }

    [Fact]
    public async Task Pack_without_a_manifest_is_rejected()
    {
        var pack = CreatePack("NoManifest.skin", new Dictionary<string, string>
        {
            ["textures/bg.png"] = "data"
        });

        var result = await _importer.ImportAsync(pack);

        Assert.False(result.Success);
        Assert.Contains("skin.json", result.ErrorMessage);
        Assert.False(Directory.Exists(Path.Combine(_skinsDirectory, "NoManifest")));
    }

    [Fact]
    public async Task Malformed_manifest_is_rejected()
    {
        var pack = CreatePack("Broken.skin", new Dictionary<string, string>
        {
            ["skin.json"] = "{ this is not json"
        });

        var result = await _importer.ImportAsync(pack);

        Assert.False(result.Success);
        Assert.False(Directory.Exists(Path.Combine(_skinsDirectory, "Broken")));
    }

    [Fact]
    public async Task A_file_that_is_not_a_zip_is_rejected()
    {
        var notAZip = Path.Combine(_root, "Fake.skin");
        await File.WriteAllTextAsync(notAZip, "definitely not a zip archive");

        var result = await _importer.ImportAsync(notAZip);

        Assert.False(result.Success);
        Assert.Contains("not a valid skin package", result.ErrorMessage);
    }

    [Fact]
    public async Task Reimport_overwrites_the_existing_skin_of_the_same_name()
    {
        await _importer.ImportAsync(CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest,
            ["old.txt"] = "from the first import"
        }));

        var result = await _importer.ImportAsync(CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest,
            ["new.txt"] = "from the second import"
        }));

        Assert.True(result.Success);
        var installed = Path.Combine(_skinsDirectory, "Anime");
        Assert.True(File.Exists(Path.Combine(installed, "new.txt")));
        Assert.False(File.Exists(Path.Combine(installed, "old.txt")));
    }

    [Fact]
    public async Task A_rejected_reimport_leaves_the_previously_installed_skin_intact()
    {
        await _importer.ImportAsync(CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest,
            ["good.txt"] = "keep me"
        }));

        // A second pack with the same derived name but no manifest must not clobber the good install.
        var result = await _importer.ImportAsync(CreatePack("Anime.skin", new Dictionary<string, string>
        {
            ["textures/bg.png"] = "no manifest here"
        }));

        Assert.False(result.Success);
        var installed = Path.Combine(_skinsDirectory, "Anime");
        Assert.True(File.Exists(Path.Combine(installed, "skin.json")));
        Assert.True(File.Exists(Path.Combine(installed, "good.txt")));
    }

    [Fact]
    public async Task The_reserved_default_name_is_rejected()
    {
        var pack = CreatePack("Default.skin", new Dictionary<string, string>
        {
            ["skin.json"] = ValidManifest
        });

        var result = await _importer.ImportAsync(pack);

        Assert.False(result.Success);
        Assert.False(Directory.Exists(Path.Combine(_skinsDirectory, "Default")));
    }

    private string CreatePack(string fileName, IReadOnlyDictionary<string, string> entries) =>
        CreateRawPack(fileName, archive =>
        {
            foreach (var (name, content) in entries)
            {
                WriteEntry(archive, name, content);
            }
        });

    private string CreateRawPack(string fileName, Action<ZipArchive> build)
    {
        var path = Path.Combine(_root, fileName);
        using var stream = new FileStream(path, FileMode.Create);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        build(archive);
        return path;
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}