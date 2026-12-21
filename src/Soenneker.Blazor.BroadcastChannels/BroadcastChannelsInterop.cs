using Soenneker.Atomics.ValueBools;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.JSInterop;
using Soenneker.Blazor.Utils.ModuleImport.Abstract;
using Soenneker.Blazor.BroadcastChannels.Abstract;

namespace Soenneker.Blazor.BroadcastChannels;

public sealed class BroadcastChannelsInterop(IModuleImportUtil modules) : IBroadcastChannelsInterop
{
    private const string ModulePath = "./_content/Soenneker.Blazor.BroadcastChannels/js/broadcastchannelsinterop.js";
    private readonly ConcurrentDictionary<string, IAsyncDisposable> _channels = new(concurrencyLevel: 4, capacity: 11);
    private readonly CancellationTokenSource _lifetime = new();
    private ValueAtomicBool _disposed;
    private readonly object _disposeSync = new();
    private Task? _disposeTask;
    private async ValueTask<IJSObjectReference> Module(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed.Value, this);
        return await modules.GetContentModuleReference(ModulePath, cancellationToken);
    }
    public async ValueTask Initialize(CancellationToken cancellationToken = default) => _ = await Module(cancellationToken);
    public async ValueTask<bool> IsSupported(CancellationToken cancellationToken = default) =>
        await (await Module(cancellationToken)).InvokeAsync<bool>("isSupported", cancellationToken);
    public async ValueTask<IBroadcastChannel<T>> Open<T>(string name, Func<T, Task> onMessage, JsonTypeInfo<T> typeInfo,
        Func<Exception, Task>? onError = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(onMessage);
        ArgumentNullException.ThrowIfNull(typeInfo);
        cancellationToken.ThrowIfCancellationRequested();
        CancellationToken lifetime = _lifetime.Token;
        using var linked = cancellationToken.CanBeCanceled ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime) : null;
        CancellationToken token = linked?.Token ?? lifetime;
        IJSObjectReference module = await Module(token);
        var channel = new BroadcastChannel<T>(name, module, onMessage, typeInfo, onError, this);
        _channels.TryAdd(channel.Id, channel);
        try
        {
            try
            {
                token.ThrowIfCancellationRequested();
                // Registration must finish before cancellation cleanup can close the JS object.
                await module.InvokeVoidAsync("open", channel.Id, name, channel.Reference);
            }
            finally { channel.Registered.TrySetResult(); }
            token.ThrowIfCancellationRequested();
            return channel;
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }
    internal void Remove(string id) => _channels.TryRemove(id, out _);

    public ValueTask DisposeAsync()
    {
        lock (_disposeSync)
            return new ValueTask(_disposeTask ??= DisposeCore());
    }

    private async Task DisposeCore()
    {
        if (!_disposed.TrySetTrue())
            return;
        try
        {
            await _lifetime.CancelAsync();
        }
        finally
        {
            try
            {
                if (!_channels.IsEmpty)
                {
                    var snapshot = _channels.Values;
                    if (snapshot.Count == 1)
                        await snapshot.Single().DisposeAsync();
                    else
                        await Task.WhenAll(snapshot.Select(static item => item.DisposeAsync().AsTask()));
                }
            }
            finally
            {
                _lifetime.Dispose();
            }
        }
    }
}