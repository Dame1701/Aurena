// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core.TypedIds;

namespace Aurena.Tests.Core;

// Guards the [PrefixedGuidId] generator's JSON converter, which is what lets workflow-node parameter
// templates (and anything else) carry typed ids and round-trip. Before the converter was attached via
// [JsonConverter] on the generated struct these assertions failed — an id serialised as an empty object
// and deserialised back to Empty.
public class TypedIdJsonTests
{
    [Fact]
    public void TypedId_SerialisesAsPrefixedString()
    {
        var id = AlbumId.Generate();

        var json = JsonSerializer.Serialize(id);

        // A quoted string ("al-…"), not an object ({}).
        Assert.Equal($"\"{id}\"", json);
    }

    [Fact]
    public void TypedId_RoundTrips()
    {
        var id = AlbumId.Generate();

        var roundTripped = JsonSerializer.Deserialize<AlbumId>(JsonSerializer.Serialize(id));

        Assert.Equal(id, roundTripped);
    }

    [Fact]
    public void TypedId_RoundTripsInsideARecord()
    {
        // The real use case: a node parameter template carrying a typed id.
        var template = new SampleTemplate(AlbumId.Generate(), WorkflowId.Generate(), "target");

        var roundTripped = JsonSerializer.Deserialize<SampleTemplate>(JsonSerializer.Serialize(template));

        Assert.Equal(template, roundTripped);
    }

    private sealed record SampleTemplate(AlbumId AlbumId, WorkflowId WorkflowId, string TargetPath);
}