// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;

namespace Aurena.UI.Editors;

internal static class DesignStubs
{
    internal static readonly IMemoryMessageBus MessageBus = new NullMessageBus();
    internal static readonly IEmailService EmailService = new NullEmailService();

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            return Disposable.Empty;
        }

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        {
            return Disposable.Empty;
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }

    private sealed class NullEmailService : IEmailService
    {
        public bool IsConfigured => false;

        public Task<bool> SendAsync(string to, string subject, string body, string? attachmentPath = null,
            CancellationToken ct = default)
        {
            return Task.FromResult(false);
        }
    }
}