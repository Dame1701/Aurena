// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace RetroFormats.Plugin.Engine;

/// <summary>
///     Minimal <see cref="IAgentWorkerFactory" /> for the NostalgicPlayer agents the
///     plugin instantiates directly. NostalgicPlayer agents resolve their worker's
///     constructor dependencies through this factory; the only dependency reached
///     from the formats the plugin supports is <see cref="ISettingsFactory" />.
/// </summary>
internal sealed class AurenaAgentWorkerFactory(ISettingsFactory settingsFactory) : IAgentWorkerFactory
{
    public T GetWorkerInstance<T>(Guid typeId, params object[] extraArguments) where T : IAgentWorker
    {
        var ctor = typeof(T).GetConstructors().Single();
        var parameters = ctor.GetParameters();

        var arguments = new List<object>();

        if (parameters.Length > 0 && parameters[0].ParameterType == typeof(Guid))
        {
            arguments.Add(typeId);
        }

        arguments.AddRange(extraArguments);
        arguments.AddRange(parameters.Skip(arguments.Count).Select(p => Resolve(p.ParameterType)));

        return (T)ctor.Invoke(arguments.ToArray());
    }

    private object Resolve(Type parameterType)
    {
        if (parameterType == typeof(ISettingsFactory))
        {
            return settingsFactory;
        }

        throw new InvalidOperationException($"No dependency registered for '{parameterType}'.");
    }
}