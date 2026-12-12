using System;
using System.Threading.Tasks;
using Soenneker.Blazor.BroadcastChannels.Abstract;
using Soenneker.Tests.HostedUnit;

namespace Soenneker.Blazor.BroadcastChannels.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public sealed class BroadcastChannelsTests : HostedUnitTest
{
    private readonly IBroadcastChannels _blazorlibrary;

    public BroadcastChannelsTests(Host host) : base(host)
    {
        _blazorlibrary = Resolve<IBroadcastChannels>(true);
    }

    [Test]
    public async Task Precancelled_open_does_not_import_JS()
    {
        var info = (System.Text.Json.Serialization.Metadata.JsonTypeInfo<int>)System.Text.Json.JsonSerializerOptions.Default.GetTypeInfo(typeof(int));
        try
        {
            await _blazorlibrary.Open("test", static _ => Task.CompletedTask, info, cancellationToken: new System.Threading.CancellationToken(true));
        }
        catch (OperationCanceledException)
        {
            return;
        }

        throw new InvalidOperationException("A cancelled open must not register a channel.");
    }
}
