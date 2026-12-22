// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace RetroFormats.Plugin.Settings;

internal sealed class AurenaSidSettings(RetroFormatsSettings settings) : ISettings
{
    public void LoadSettings(string component)
    {
    }

    public void SaveSettings()
    {
    }

    public void DeleteSettings()
    {
    }

    public void RemoveSection(string section)
    {
    }

    public bool RemoveEntry(string section, string entry)
        => false;

    public bool ContainsEntry(string section, string entry)
    {
        return (section, entry) switch
        {
            ("Filter", "Enabled") => false,
            _ => GetStringEntry(section, entry) != string.Empty
        };
    }

    public string GetStringEntry(string section, string entry, string defaultValue = "")
    {
        return (section, entry) switch
        {
            ("Emulator", "CiaModel") => settings.CiaModel,
            ("Emulator", "ClockSpeed") => settings.ClockSpeed,
            ("Emulator", "ClockSpeedOption") => settings.ClockSpeedOption,
            ("Emulator", "SidModel") => settings.SidModel,
            ("Emulator", "SidModelOption") => settings.SidModelOption,
            ("Options", "Mixer") => settings.Mixer,
            ("HVSC", "Path") => settings.HvscPath,
            _ => defaultValue
        };
    }

    public string GetStringEntry(string section, int entryNum, out string entryName, string defaultValue = "")
    {
        entryName = string.Empty;
        return defaultValue;
    }

    public bool GetBoolEntry(string section, string entry, bool defaultValue = false)
    {
        return (section, entry) switch
        {
            ("Options", "Filter") => settings.FilterEnabled,
            ("Options", "DigiBoost") => settings.DigiBoostEnabled,
            ("HVSC", "Stil") => settings.StilEnabled,
            ("HVSC", "BugList") => settings.BugListEnabled,
            ("HVSC", "SongLength") => settings.SongLengthEnabled,
            _ => defaultValue
        };
    }

    public int GetIntEntry(string section, string entry, int defaultValue = 0)
    {
        return (section, entry) switch
        {
            ("Ay", "AyVolume") => settings.AyVolume,
            ("Ay", "BeeperVolume") => settings.BeeperVolume,
            ("Ay", "StereoSeparation") => settings.AyStereoSeparation,
            ("Ay", "DefaultLengthSeconds") => settings.DefaultAyLengthSeconds,
            ("Asap", "DefaultLengthSeconds") => settings.DefaultAsapLengthSeconds,
            _ => defaultValue
        };
    }

    public long GetLongEntry(string section, string entry, long defaultValue = 0)
        => defaultValue;

    public float GetFloatEntry(string section, string entry, float defaultValue = 0f)
        => defaultValue;

    public T GetEnumEntry<T>(string section, string entry, T defaultValue) where T : struct, Enum
        => defaultValue;

    public void SetStringEntry(string section, string entry, string value)
    {
        switch (section, entry)
        {
            case ("Emulator", "CiaModel"): settings.CiaModel = value; break;
            case ("Emulator", "ClockSpeed"): settings.ClockSpeed = value; break;
            case ("Emulator", "ClockSpeedOption"): settings.ClockSpeedOption = value; break;
            case ("Emulator", "SidModel"): settings.SidModel = value; break;
            case ("Emulator", "SidModelOption"): settings.SidModelOption = value; break;
            case ("Options", "Mixer"): settings.Mixer = value; break;
            case ("HVSC", "Path"): settings.HvscPath = value; break;
        }
    }

    public void SetBoolEntry(string section, string entry, bool value)
    {
        switch (section, entry)
        {
            case ("Options", "Filter"): settings.FilterEnabled = value; break;
            case ("Options", "DigiBoost"): settings.DigiBoostEnabled = value; break;
            case ("HVSC", "Stil"): settings.StilEnabled = value; break;
            case ("HVSC", "BugList"): settings.BugListEnabled = value; break;
            case ("HVSC", "SongLength"): settings.SongLengthEnabled = value; break;
        }
    }

    public void SetIntEntry(string section, string entry, int value)
    {
        switch (section, entry)
        {
            case ("Ay", "AyVolume"): settings.AyVolume = value; break;
            case ("Ay", "BeeperVolume"): settings.BeeperVolume = value; break;
            case ("Ay", "StereoSeparation"): settings.AyStereoSeparation = value; break;
            case ("Ay", "DefaultLengthSeconds"): settings.DefaultAyLengthSeconds = value; break;
            case ("Asap", "DefaultLengthSeconds"): settings.DefaultAsapLengthSeconds = value; break;
        }
    }

    public void SetLongEntry(string section, string entry, long value)
    {
    }

    public void SetFloatEntry(string section, string entry, float value)
    {
    }

    public void SetEnumEntry<T>(string section, string entry, T value) where T : struct, Enum
    {
    }
}