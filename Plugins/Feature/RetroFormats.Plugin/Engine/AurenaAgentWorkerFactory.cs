// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;
using Polycode.NostalgicPlayer.Platform;

namespace RetroFormats.Plugin.Engine;

/// <summary>
///     Minimal <see cref="IAgentWorkerFactory" /> for the NostalgicPlayer agents the
///     plugin instantiates directly. NostalgicPlayer agents resolve their worker's
///     constructor dependencies through this factory; the dependencies reached
///     from the formats the plugin supports are <see cref="ISettingsFactory" /> and
///     SidPlay's <see cref="IFontFactory" />.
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

        if (parameterType == typeof(IFontFactory))
        {
            return UnsupportedFontFactory.Instance;
        }

        throw new InvalidOperationException($"No dependency registered for '{parameterType}'.");
    }

    // SidPlay takes a font factory only to build CommentFont, the C64 font NostalgicPlayer's Windows UI shows
    // Stereo Sidplayer comments in. Aurena shows comments as text and never asks for that font, so nothing may
    // reach this — fail loudly if something starts to.
    private sealed class UnsupportedFontFactory : IFontFactory
    {
        public static readonly UnsupportedFontFactory Instance = new();

        public void AddFont(byte[] fontData)
            => throw new NotSupportedException("Aurena does not render NostalgicPlayer comment fonts.");

        public IFont CreateFont(string familyName, float emSize)
            => throw new NotSupportedException("Aurena does not render NostalgicPlayer comment fonts.");
    }
}
