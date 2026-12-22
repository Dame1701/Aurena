// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace Asap.Tests;

// Minimal in-memory ISettings so the worker can be tested without pulling in Aurena's settings bridge.
// Backs every typed entry with a dictionary keyed by (section, entry); anything unset returns the
// caller's default, which is exactly what the agent relies on for its "Asap"/"DefaultLengthSeconds" setting.
internal sealed class TestSettingsFactory : ISettingsFactory
{
    private readonly TestSettings _settings = new();

    public ISettings GetSettings() => _settings;

    private sealed class TestSettings : ISettings
    {
        private readonly Dictionary<(string, string), object> _entries = new();

        public void LoadSettings(string component)
        {
        }

        public void SaveSettings()
        {
        }

        public void DeleteSettings() => _entries.Clear();

        public void RemoveSection(string section)
        {
            foreach (var key in _entries.Keys.Where(k => k.Item1 == section).ToList())
            {
                _entries.Remove(key);
            }
        }

        public bool RemoveEntry(string section, string entry) => _entries.Remove((section, entry));

        public bool ContainsEntry(string section, string entry) => _entries.ContainsKey((section, entry));

        public string GetStringEntry(string section, string entry, string defaultValue = "")
            => Get(section, entry, defaultValue);

        public string GetStringEntry(string section, int entryNum, out string entryName, string defaultValue = "")
        {
            entryName = string.Empty;
            return defaultValue;
        }

        public bool GetBoolEntry(string section, string entry, bool defaultValue = false)
            => Get(section, entry, defaultValue);

        public int GetIntEntry(string section, string entry, int defaultValue = 0)
            => Get(section, entry, defaultValue);

        public long GetLongEntry(string section, string entry, long defaultValue = 0)
            => Get(section, entry, defaultValue);

        public float GetFloatEntry(string section, string entry, float defaultValue = 0f)
            => Get(section, entry, defaultValue);

        public T GetEnumEntry<T>(string section, string entry, T defaultValue) where T : struct, Enum
            => Get(section, entry, defaultValue);

        public void SetStringEntry(string section, string entry, string value) => _entries[(section, entry)] = value;

        public void SetBoolEntry(string section, string entry, bool value) => _entries[(section, entry)] = value;

        public void SetIntEntry(string section, string entry, int value) => _entries[(section, entry)] = value;

        public void SetLongEntry(string section, string entry, long value) => _entries[(section, entry)] = value;

        public void SetFloatEntry(string section, string entry, float value) => _entries[(section, entry)] = value;

        public void SetEnumEntry<T>(string section, string entry, T value) where T : struct, Enum
            => _entries[(section, entry)] = value;

        private T Get<T>(string section, string entry, T defaultValue)
            => _entries.TryGetValue((section, entry), out var value) ? (T)value : defaultValue;
    }
}