using System.Text;
using Microsoft.CodeAnalysis;
using Katera.Generator.Parsing;
using Katera.Generator.Lowering;
using Katera.Generator.Utilities;

namespace Katera.Generator.Emission;

internal static class Common
{
    internal static string GetHintName(string ns, string typeName, bool invalid) =>
        $"{EncodeHintPart(ns)}.{EncodeHintPart(typeName)}.{(invalid ? "invalid" : "layout")}.g.cs";

    private static string EncodeHintPart(string value)
    {
        StringBuilder result = new();

        foreach (char c in value)
        {
            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                result.Append(c);
            else
                result.Append('_').Append(((int)c).ToString("X4"));
        }

        return result.ToString();
    }

    internal static void EmitOwnedHeader(LoweredLayout layout, SourceBuilder sb) =>
        sb.OpenBlock($"{GetAccessibility(layout.Accessibility)} partial {GetOwnedTypeKeyword(layout)} {layout.TypeName}");

    private static string GetOwnedTypeKeyword(LoweredLayout layout)
        => layout.IsRecordStruct ? "record struct" : "struct";

    internal static string GetMaskLiteral(int bitWidth)
    {
        if (bitWidth == 0)
            return "0";

        if (bitWidth >= 64)
            return "0xFFFFFFFFFFFFFFFFUL";

        ulong mask = (1UL << bitWidth) - 1UL;
        return "0x" + mask.ToString("X");
    }

    internal static string GetMaskLiteralULong(int bitWidth) =>
        GetMaskLiteral(bitWidth) + ((bitWidth >= 64) ? "": "UL");

    internal static string GetAccessibility(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public               => "public",
        Accessibility.Internal             => "internal",
        Accessibility.Private              => "private",
        Accessibility.Protected            => "protected",
        Accessibility.ProtectedOrInternal  => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _                                  => "private"
    };

    internal static string BitOrderToEndianness(BitOrder bitOrder) => bitOrder switch
    {
        BitOrder.LSBFirst => "LittleEndian",
        BitOrder.MSBFirst => "BigEndian",
        _                 => ""
    };

    internal static string GetSignedIntermediateType(string backingType)
    {
        return backingType switch
        {
            "byte" or "sbyte" or "ushort" or "short" or "uint" or "int" => "int",
            "ulong" or "long"                                           => "long",
            _                                                           => "int"
        };
    }

    internal static int ComputeShift(LoweredLayout layout, BitFieldItem field)
    {
        int totalBits = layout.SizeBytes * 8;
        return layout.BitOrder == BitOrder.LSBFirst
            ? field.Offset
            : totalBits - field.Offset - field.Length;
    }

    internal static string BuildReadUInt64Expression(LoweredLayout layout, string spanExpr, int offset)
    {
        int remainingBytes = layout.SizeBytes - offset;

        if (remainingBytes >= 8)
            return $"global::System.Buffers.Binary.BinaryPrimitives.ReadUInt64{BitOrderToEndianness(layout.BitOrder)}({spanExpr}.Slice({offset}))";

        var expression = new StringBuilder();

        for (int b = 0; b < remainingBytes; b++)
        {
            if (b > 0)
                expression.Append(" | ");

            if (layout.BitOrder == BitOrder.LSBFirst)
                expression.Append($"((ulong){spanExpr}[{offset + b}] << {b * 8})");
            else
                expression.Append($"((ulong){spanExpr}[{offset + b}] << {(remainingBytes - 1 - b) * 8})");
        }

        return expression.Length == 0 ? "0" : expression.ToString();
    }

    internal static void EmitReadUInt64IntoVariable(SourceBuilder sb, LoweredLayout layout, string spanExpr, int offset, string variableName)
        => sb.Line($"ulong {variableName} = {BuildReadUInt64Expression(layout, spanExpr, offset)};");

    internal static void EmitWriteUInt64FromVariable(SourceBuilder sb, LoweredLayout layout, string spanExpr, int offset, string valueExpr)
    {
        int remainingBytes = layout.SizeBytes - offset;

        if (remainingBytes >= 8)
        {
            sb.Line($"global::System.Buffers.Binary.BinaryPrimitives.WriteUInt64{BitOrderToEndianness(layout.BitOrder)}({spanExpr}.Slice({offset}), {valueExpr});");
            return;
        }

        for (int b = 0; b < remainingBytes; b++)
        {
            if (layout.BitOrder == BitOrder.LSBFirst)
                sb.Line($"{spanExpr}[{offset + b}] = (byte)({valueExpr} >> {b * 8});");
            else
                sb.Line($"{spanExpr}[{offset + b}] = (byte)({valueExpr} >> {(remainingBytes - 1 - b) * 8});");
        }
    }
}
