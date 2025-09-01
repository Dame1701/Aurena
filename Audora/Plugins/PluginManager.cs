// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.IO;

namespace Audora.Plugins;

public interface IPluginManager
{
}

internal class PluginManager : IPluginManager
{
    public void Scan()
    {
        var pluginDirectoryPath = "../Plugins";
        var pluginDirectory = new DirectoryInfo(pluginDirectoryPath);
        var plugins = pluginDirectory.GetFiles("*.dll");
    }
}