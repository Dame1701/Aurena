using Audora.Core.Jukebox;
using Audora.Core.Serializers;

namespace Audora.Tests.Core;

// MessagePackSerializer backs event-bus payload transport and deep cloning. JukeboxEntry is a Core
// [MessagePackObject] record, so it round-trips through the configured resolvers.
public class MessagePackSerializerTests
{
    private readonly MessagePackSerializer _serializer = new();

    private static JukeboxEntry SampleEntry()
    {
        return new JukeboxEntry(
            Guid.NewGuid(), "user-1", "Alice",
            Guid.NewGuid(), 4,
            "Some Track", "Some Artist", "Some Album", 213.5,
            new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
    }

    [Fact]
    public void SerializeDeserialize_RoundTripsAllFields()
    {
        // Arrange
        var original = SampleEntry();

        // Act
        var restored = _serializer.Deserialize<JukeboxEntry>(_serializer.Serialize(original));

        // Assert
        Assert.Equal(original, restored);
    }

    [Fact]
    public void Serialize_ProducesNonEmptyPayload()
    {
        // Arrange / Act
        var payload = _serializer.Serialize(SampleEntry());

        // Assert
        Assert.NotEmpty(payload);
    }

    [Fact]
    public void Clone_ReturnsEqualButDistinctInstance()
    {
        // Arrange
        var original = SampleEntry();

        // Act
        var clone = _serializer.Clone(original);

        // Assert
        Assert.Equal(original, clone);
        Assert.NotSame(original, clone);
    }
}
