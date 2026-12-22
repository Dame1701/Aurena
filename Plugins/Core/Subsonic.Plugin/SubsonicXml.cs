// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Serialization;

namespace Subsonic.Plugin;

// Serialises the response envelope as Subsonic XML — the protocol default, and the only dialect older
// clients (e.g. DSub) speak. The XML and JSON shapes are structurally identical: same names, same nesting.
// Rather than maintain a parallel hand-written writer, this walks the same DTO graph by reflection and
// applies the one structural difference — JSON scalars become XML attributes, JSON arrays/objects become
// repeated/child elements — reusing the JSON camelCase policy so element and attribute names match the
// JSON output byte-for-byte.
internal static class SubsonicXml
{
    // DSub and friends only accept payloads in this namespace; it must sit on the root and stay in scope
    // for every descendant.
    private const string Namespace = "http://subsonic.org/restapi";

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();

    public static string Serialize(SubsonicEnvelope envelope)
    {
        var output = new Utf8StringWriter();
        using (var writer = XmlWriter.Create(output, new XmlWriterSettings
               {
                   Indent = false
               }))
        {
            // The envelope's sole property carries the JsonPropertyName "subsonic-response" — the root tag.
            var root = Properties(typeof(SubsonicEnvelope))[0];
            writer.WriteStartElement(ElementName(root), Namespace);
            WriteBody(writer, envelope.SubsonicResponse!);
            writer.WriteEndElement();
        }

        return output.ToString();
    }

    // Writes one object's attributes, then its child elements (XML requires all attributes before content),
    // then any text content. Recurses for nested objects and collection items.
    private static void WriteBody(XmlWriter writer, object value)
    {
        var properties = Properties(value.GetType());
        string? text = null;

        foreach (var property in properties)
        {
            var member = property.GetValue(value);
            if (member is null || !IsScalar(property.PropertyType))
            {
                continue;
            }

            if (property.IsDefined(typeof(XmlTextAttribute)))
            {
                text = ScalarToString(member);
            }
            else
            {
                writer.WriteAttributeString(ElementName(property), ScalarToString(member));
            }
        }

        foreach (var property in properties)
        {
            var member = property.GetValue(value);
            if (member is null || IsScalar(property.PropertyType))
            {
                continue;
            }

            var name = ElementName(property);
            if (member is IEnumerable items and not string)
            {
                // Most collections are modelled as a wrapper DTO whose list property is already named for
                // the item (e.g. SubsonicMusicFolders.MusicFolder), so the default is "repeat the element
                // by property name". An inline list instead carries [XmlArrayItem] to name its items, and
                // its property name becomes the wrapping element — the <genres><genre/></genres> shape.
                var itemName = property.GetCustomAttribute<XmlArrayItemAttribute>()?.ElementName;
                if (itemName is { Length: > 0 })
                {
                    writer.WriteStartElement(name, Namespace);
                    foreach (var item in items)
                    {
                        WriteElement(writer, itemName, item);
                    }

                    writer.WriteEndElement();
                }
                else
                {
                    foreach (var item in items)
                    {
                        WriteElement(writer, name, item);
                    }
                }
            }
            else
            {
                WriteElement(writer, name, member);
            }
        }

        if (text is not null)
        {
            writer.WriteString(text);
        }
    }

    private static void WriteElement(XmlWriter writer, string name, object value)
    {
        writer.WriteStartElement(name, Namespace);
        WriteBody(writer, value);
        writer.WriteEndElement();
    }

    private static bool IsScalar(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal);
    }

    private static string ScalarToString(object value)
    {
        // Subsonic expects lowercase booleans and invariant-formatted numbers.
        return value switch
        {
            bool b => b ? "true" : "false",
            string s => SanitizeXml(s),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    // Strips characters illegal in XML 1.0 (control chars 0x00-0x1F bar tab/LF/CR, lone surrogates) so the
    // writer never throws on data. Retro (SID/HVSC) metadata is the source that hits this: title/author
    // fields are fixed-width, null-padded and PETSCII, so a scanned track name can carry a raw 0x00 or high
    // control byte — which XmlWriter rejects, faulting the whole getAlbum/search response. The common clean
    // string is returned untouched; only a dirty one is rebuilt.
    private static string SanitizeXml(string value)
    {
        var dirty = false;
        foreach (var c in value)
        {
            if (!XmlConvert.IsXmlChar(c))
            {
                dirty = true;
                break;
            }
        }

        if (!dirty)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                builder.Append(c).Append(value[i + 1]);
                i++;
            }
            else if (!char.IsSurrogate(c) && XmlConvert.IsXmlChar(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string ElementName(PropertyInfo property)
    {
        var json = property.GetCustomAttribute<JsonPropertyNameAttribute>();
        return json?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(property.Name);
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2070",
        Justification =
            "The Subsonic DTO graph is rooted in SubsonicEnvelope, whose public properties JSON source " +
            "generation already preserves; this plugin is also published untrimmed.")]
    private static PropertyInfo[] Properties(Type type)
    {
        return PropertyCache.GetOrAdd(type, t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance));
    }

    // XmlWriter stamps the declaration's encoding from the writer's reported encoding; the default
    // StringWriter reports UTF-16, so override it to keep the declaration honest about the UTF-8 bytes
    // the HTTP response actually emits.
    private sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}