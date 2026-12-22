// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

/// <summary>
///     The vault layout, exercised against a recording stand-in for the OS store. Everything here is
///     platform-independent — the whole point of <see cref="BlobSecretStore" /> is that one map lives
///     above the three native stores rather than being reimplemented inside each of them.
/// </summary>
public sealed class BlobSecretStoreTests
{
    [Fact]
    public void Keeps_every_secret_in_a_single_entry()
    {
        var backing = new RecordingSecretStore();
        ISecretStore store = new BlobSecretStore(backing);

        store.Set("smtp.password", "one");
        store.Set("subsonic.password", "two");
        store.Set("podcast.apikey", "three");

        // The macOS keychain grants access per entry, so "how many entries" is the whole feature: three
        // secrets that cost three prompts before must cost one now.
        Assert.Equal([SecretStoreNaming.VaultKey], backing.Entries.Keys);
        Assert.Equal("one", store.Get("smtp.password"));
        Assert.Equal("two", store.Get("subsonic.password"));
        Assert.Equal("three", store.Get("podcast.apikey"));
    }

    [Fact]
    public void Reads_the_vault_once_however_many_secrets_are_asked_for()
    {
        var backing = new RecordingSecretStore();
        backing.Entries[SecretStoreNaming.VaultKey] = """{"smtp.password":"one","subsonic.password":"two"}""";

        ISecretStore store = new BlobSecretStore(backing);
        backing.Reads.Clear();

        store.Get("smtp.password");
        store.Get("smtp.password");
        store.Get("subsonic.password");

        // Subsonic hydrates its password twice (snapshot singleton and IOptions), so a Get that went back
        // to the OS store every time would double the cost of every secret it holds.
        Assert.Equal(1, backing.Reads.Count(key => key == SecretStoreNaming.VaultKey));
    }

    [Fact]
    public void Adopts_a_secret_left_behind_by_the_per_key_layout()
    {
        var backing = new RecordingSecretStore();
        backing.Entries["subsonic.password"] = "from-the-old-layout";

        ISecretStore store = new BlobSecretStore(backing);

        Assert.Equal("from-the-old-layout", store.Get("subsonic.password"));

        // Folded in and the old entry retired, so the upgrade costs its one prompt once rather than on
        // every run — and an installed machine keeps the credentials it already had.
        Assert.DoesNotContain("subsonic.password", backing.Entries.Keys);
        Assert.Contains(SecretStoreNaming.VaultKey, backing.Entries.Keys);
        Assert.Equal("from-the-old-layout", new BlobSecretStore(backing).Get("subsonic.password"));
    }

    [Fact]
    public void Retires_the_old_entry_when_a_secret_is_overwritten()
    {
        var backing = new RecordingSecretStore();
        backing.Entries["smtp.password"] = "stale";

        ISecretStore store = new BlobSecretStore(backing);
        store.Set("smtp.password", "rotated");

        // Writing to the vault without clearing the old entry would leave the previous password readable
        // in the OS store for good — nothing ever reads that key again to notice.
        Assert.DoesNotContain("smtp.password", backing.Entries.Keys);
        Assert.Equal("rotated", store.Get("smtp.password"));
    }

    [Fact]
    public void Removes_the_vault_entry_once_the_last_secret_is_gone()
    {
        var backing = new RecordingSecretStore();
        ISecretStore store = new BlobSecretStore(backing);

        store.Set("smtp.password", "one");
        store.Set("smtp.password", null);

        Assert.Empty(backing.Entries);
        Assert.Null(store.Get("smtp.password"));
    }

    [Fact]
    public void Refuses_the_key_the_vault_itself_occupies()
    {
        ISecretStore store = new BlobSecretStore(new RecordingSecretStore());

        Assert.Throws<ArgumentException>(() => store.Set(SecretStoreNaming.VaultKey, "collision"));
        Assert.Throws<ArgumentException>(() => store.Get(SecretStoreNaming.VaultKey));
    }

    /// <summary>
    ///     Stands in for the OS store: a plain per-key map that also records what was read, so a test can
    ///     assert on the number of trips taken as well as on what came back.
    /// </summary>
    private sealed class RecordingSecretStore : ISecretStore
    {
        internal Dictionary<string, string> Entries { get; } = new(StringComparer.Ordinal);

        internal List<string> Reads { get; } = [];

        public string? Get(string key)
        {
            Reads.Add(key);
            return Entries.GetValueOrDefault(key);
        }

        public void Set(string key, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Delete(key);
                return;
            }

            Entries[key] = value;
        }

        public void Delete(string key) => Entries.Remove(key);
    }
}