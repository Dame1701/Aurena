// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.ComponentModel;
using System.Globalization;
using Material.Icons;

namespace Aurena.UI.Icons;

// Instantiated by compiled XAML (!XamlIlPopulate) in the Aurena host assembly via the
// [TypeConverter] attribute on IconDescriptor, so it must be reachable out-of-assembly.
public sealed class IconDescriptorTypeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
    {
        return sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);
    }

    public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
    {
        if (value is string str && Enum.TryParse<MaterialIconKind>(str, out var kind))
        {
            return (IconDescriptor)kind;
        }

        return base.ConvertFrom(context, culture, value)!;
    }
}