using System.Collections.Concurrent;
using Audora.Core.Serializers;
using Audora.Infrastructure.MessageBus;

namespace Audora.Tests.MessageBus;

public class WeakMemoryMessageBusTests
{
    [Fact]
    public async Task Publish_WhenSubscribe_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new WeakMemoryMessageBus(new MockMessageSerializer());
        var eventCount = 0;
        var eventLock = new object();
        const int numberOfThreads = 100;
        const int eventsPerThread = 100;
        var totalExpectedCount = numberOfThreads * eventsPerThread;
        
        messageBus.Subscribe<TestEvent>(_ =>
        {
            lock (eventLock)
            {
                eventCount++;
            }
        });

        // Act
        var tasks = new ConcurrentBag<Task>();
        for (var i = 0; i < numberOfThreads; i++)
        {
            var threadindex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < eventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent { Data = $"Event {threadindex}-{eventIndex}" });
                }
            }));
        }

        await Task.WhenAll(tasks);

        // Assert
        Assert.Equal(totalExpectedCount, eventCount);
    }
    
    [Fact]
    public async Task Publish_WhenSubscribeAsync_ShouldHandleConcurrentPublishersCorrectly()
    {
        // Arrange
        var messageBus = new WeakMemoryMessageBus(new MockMessageSerializer());
        var eventCount = 0;
        var eventLock = new object();
        const int numberOfThreads = 100;
        const int eventsPerThread = 100;
        var totalExpectedCount = numberOfThreads * eventsPerThread;
        
        messageBus.SubscribeAsync<TestEvent>(_ =>
        {
            lock (eventLock)
            {
                eventCount++;
            }
            
            return Task.CompletedTask;
        });

        // Act
        var tasks = new ConcurrentBag<Task>();
        for (var i = 0; i < numberOfThreads; i++)
        {
            var threadIndex = i;
            tasks.Add(Task.Run(() =>
            {
                for (var eventIndex = 0; eventIndex < eventsPerThread; eventIndex++)
                {
                    messageBus.Publish(new TestEvent { Data = $"Event {threadIndex}-{eventIndex}" });
                }
            }));
        }

        await Task.WhenAll(tasks);

        // Assert
        Assert.Equal(totalExpectedCount, eventCount);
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
