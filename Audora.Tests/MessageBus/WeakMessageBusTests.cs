using Audora.Core.Serializers;
using Audora.Infrastructure.MessageBus;

namespace Audora.Tests.MessageBus;

public class WeakMemoryMessageBusTests
{
    private const int NumberOfThreads = 1000;
    private const int EventsPerThread = 1000;
    private const int TotalExpectedCount = NumberOfThreads * EventsPerThread;
    
    [Fact]
    public async Task Publish_WhenSubscribe_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new WeakMemoryMessageBus(new MockMessageSerializer());
        var eventCount = 0;

        messageBus.Subscribe<TestEvent>(_ =>
        {
            Interlocked.Increment(ref eventCount);
        });

        // Act
        var tasks = new List<Task>();
        for (var i = 0; i < NumberOfThreads; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < EventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent { Data = $"Event {threadIndex}-{eventIndex}" });
                }
            }));
        }

        await Task.WhenAll(tasks);
        await Task.Delay(1000);

        // Assert
        Assert.Equal(TotalExpectedCount, eventCount);
    }

    [Fact]
    public async Task Publish_WhenSubscribeAsync_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new WeakMemoryMessageBus(new MockMessageSerializer());
        var eventCount = 0;
        
        messageBus.SubscribeAsync<TestEvent>(async _ =>
        {
            Interlocked.Increment(ref eventCount);
            await Task.Yield();
        });

        // Act
        var tasks = new List<Task>();
        for (var i = 0; i < NumberOfThreads; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < EventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent { Data = $"Event {threadIndex}-{eventIndex}" });
                }
            }));
        }

        await Task.WhenAll(tasks);
        await Task.Delay(1000); // Ensure all async tasks complete

        // Assert
        Assert.Equal(TotalExpectedCount, eventCount);
    }

    private class TestEvent
    {
        public string? Data { get; set; }
    }

    private class MockMessageSerializer : IMessageSerializer<byte[]>
    {
        public byte[] Serialize<T>(T obj) => new byte[100];
        public T Deserialize<T>(byte[] data) => Activator.CreateInstance<T>();

        public T Clone<T>(T obj)
        {
            throw new NotImplementedException();
        }
    }
}
