// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Aurena.Testing;

// NSubstitute DI helpers, mirroring an earlier project's shared test library: register a substitute as the singleton
// implementation of a service so a test can wire the system-under-test's container with mocked
// collaborators in one line, then configure them via the resolved instance.
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSubstitute<T>(this IServiceCollection services) where T : class
        => services.AddSingleton(_ => Substitute.For<T>());

    public static IServiceCollection AddKeyedSubstitute<T>(this IServiceCollection services, object? key)
        where T : class
        => services.AddKeyedSingleton<T>(key, (_, _) => Substitute.For<T>());
}