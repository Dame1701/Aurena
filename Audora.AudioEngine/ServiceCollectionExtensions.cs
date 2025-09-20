// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.AudioEngine;

public static class ServiceCollectionExtensions
{
    public static void AddAudioEngineServices(this IServiceCollection services)
    {
        services.AddSingleton<IAudioPlayService, AudioPlayService>();
    }
}