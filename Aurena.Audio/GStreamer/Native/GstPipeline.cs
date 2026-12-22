// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Audio.GStreamer.Native;

/// <summary>
///     A pipeline and the references to everything built into it. The pipeline keeps its own references to its
///     elements, so ours exist only to be released: Dispose stops the pipeline, waits for it to reach Null, and
///     then releases every reference in one place, which is what makes a pipeline's teardown exactly-once
///     however the work inside it ended.
/// </summary>
public sealed class GstPipeline : IDisposable
{
    // How long a stopping pipeline gets to reach Null before its references are released regardless.
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    private readonly GstElement _element;
    private readonly List<GstElement> _children = [];
    private GstBus? _bus;

    private GstPipeline(GstElement element) => _element = element;

    internal nint Pointer => _element.Pointer;

    public static GstPipeline Create(string name)
    {
        GstNative.Init();
        return new GstPipeline(GstElement.NewPipeline(name));
    }

    /// <summary>A pipeline described the way gst-launch takes it, e.g. <c>filesrc ! decodebin ! fakesink</c>.</summary>
    public static GstPipeline Parse(string description) => new(GstElement.ParseLaunch(description));

    /// <summary>An element that is a pipeline in its own right (playbin), which this then owns.</summary>
    public static GstPipeline Own(GstElement pipeline) => new(pipeline);

    /// <summary>The pipeline's bus, which this owns.</summary>
    public GstBus Bus => _bus ??= _element.GetBus();

    /// <summary>Adds <paramref name="child" /> and takes over releasing the caller's reference to it.</summary>
    public GstElement Add(GstElement child)
    {
        _element.Add(child);
        _children.Add(child);
        return child;
    }

    /// <summary>Adds <paramref name="child" /> and leaves releasing the caller's reference to the caller.</summary>
    public void AddShared(GstElement child) => _element.Add(child);

    /// <summary>
    ///     Takes <paramref name="child" /> out of the pipeline and releases it. Only with the pipeline in Null: a
    ///     running element must not leave its bin.
    /// </summary>
    public void Remove(GstElement child)
    {
        _element.Remove(child);
        _children.Remove(child);
        child.Dispose();
    }

    public GstElement Add(string factory, string? name = null) => Add(GstElement.MakeRequired(factory, name));

    /// <summary>An element built into the pipeline by its description, released with the pipeline.</summary>
    public GstElement? Get(string name)
    {
        var found = _element.GetByName(name);
        if (found is not null)
        {
            _children.Add(found);
        }

        return found;
    }

    public GstStateChangeReturn SetState(GstState state) => _element.SetState(state);

    public GstStateChangeReturn GetState(out GstState state, TimeSpan? timeout) => _element.GetState(out state, timeout);

    public long? QueryPosition() => _element.QueryPosition();

    public long? QueryDuration() => _element.QueryDuration();

    public bool SeekSegment(long startNanoseconds, long stopNanoseconds) => _element.SeekSegment(startNanoseconds, stopNanoseconds);

    public bool Seek(long nanoseconds) => _element.Seek(nanoseconds);

    /// <summary>Throws away everything queued in the pipeline and restarts its running time at zero.</summary>
    public void Flush() => _element.Flush();

    /// <summary>Sets a property of the pipeline element itself (playbin's "uri", say).</summary>
    public object this[string property]
    {
        set => _element[property] = value;
    }

    /// <summary>Sets a string property of the pipeline element to exactly the text (a URI, say).</summary>
    public void SetText(string property, string value) => _element.SetText(property, value);

    public void Dispose()
    {
        _element.SetState(GstState.Null);
        _element.GetState(out _, StopTimeout);

        _bus?.Dispose();
        for (var i = _children.Count - 1; i >= 0; i--)
        {
            _children[i].Dispose();
        }

        _element.Dispose();
    }
}
