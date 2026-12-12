using System.Globalization;

namespace VisualWeb.Engine.Css;

/// <summary>Typed static CSS values. Percentages remain unresolved until layout supplies a containing size.</summary>
/// <remarks>Spec: css-values; <see href="https://www.w3.org/TR/css-values-4/#lengths">lengths</see>,
/// including <see href="https://www.w3.org/TR/css-values-4/#absolute-lengths">absolute lengths</see>.
/// Absolute and em/rem lengths become px; line-height numbers remain multipliers.</remarks>
public abstract record CssValue;
public sealed record CssKeyword(string Value) : CssValue;
public sealed record CssLength(double Value, string Unit) : CssValue;
/// <summary>A bounded combination of simultaneous text decoration lines.</summary>
/// <remarks>Spec: css-text-decoration;
/// <see href="https://drafts.csswg.org/css-text-decor-3/#propdef-text-decoration-line">text-decoration-line</see>.</remarks>
public sealed record CssTextDecorationLines(bool Underline, bool Overline, bool LineThrough) : CssValue;
/// <summary>Computed horizontal and vertical separated-border distances.</summary>
/// <remarks>Spec: css2-tables; <see href="https://www.w3.org/TR/CSS22/tables.html#propdef-border-spacing">border-spacing</see>.</remarks>
public sealed record CssBorderSpacing(CssLength Horizontal, CssLength Vertical) : CssValue;
public sealed record CssNumber(double Value) : CssValue;
/// <summary>Clamped 8-bit sRGB channels; high-precision color management is deferred.</summary>
/// <remarks>Spec: css-color; <see href="https://www.w3.org/TR/css-color-4/#rgb-functions">RGB colors</see>.</remarks>
public sealed record CssColor(byte Red, byte Green, byte Blue, byte Alpha = 255) : CssValue;
/// <summary>Ordered font family names, before text shaping resolves available faces.</summary>
/// <remarks>Spec: css-fonts; <see href="https://www.w3.org/TR/css-fonts-4/#font-family-prop">font-family</see>.</remarks>
public sealed record CssFontFamilies(IReadOnlyList<string> Names) : CssValue;

internal sealed record CssProperty(CssValue Initial, bool Inherited);
internal sealed record CssAssignment(string Name, CssValue Value, bool Important, int Offset);

internal static class CssProperties
{
    internal static CssLength? AbsoluteFontSize(string keyword) => keyword switch
    {
        "xx-small" => new(9, "px"),
        "x-small" => new(10, "px"),
        "small" => new(13, "px"),
        "medium" => new(16, "px"),
        "large" => new(18, "px"),
        "x-large" => new(24, "px"),
        "xx-large" => new(32, "px"),
        "xxx-large" => new(48, "px"),
        _ => null
    };

    private static readonly HashSet<string> Wide = new(["initial", "inherit", "unset", "revert"], StringComparer.Ordinal);
    private static readonly string[] Sides = ["top", "right", "bottom", "left"];
    internal static readonly IReadOnlyDictionary<string, CssProperty> Registry = CreateRegistry();
    private static readonly HashSet<string> BorderStyles = new(
        ["none", "hidden", "solid", "dotted", "dashed", "double", "groove", "ridge", "inset", "outset"], StringComparer.Ordinal);

    private static IReadOnlyDictionary<string, CssProperty> CreateRegistry()
    {
        var result = new Dictionary<string, CssProperty>(StringComparer.Ordinal)
        {
            ["display"] = new(new CssKeyword("inline"), false),
            ["content-visibility"] = new(new CssKeyword("visible"), false),
            ["list-style-type"] = new(new CssKeyword("disc"), true),
            ["list-style-position"] = new(new CssKeyword("outside"), true),
            ["list-style-image"] = new(new CssKeyword("none"), true),
            ["table-layout"] = new(new CssKeyword("auto"), false),
            ["caption-side"] = new(new CssKeyword("top"), true),
            ["border-collapse"] = new(new CssKeyword("separate"), true),
            ["border-spacing"] = new(new CssBorderSpacing(new(0, "px"), new(0, "px")), true),
            ["vertical-align"] = new(new CssKeyword("baseline"), false),
            ["overflow-x"] = new(new CssKeyword("visible"), false),
            ["overflow-y"] = new(new CssKeyword("visible"), false),
            ["color"] = new(new CssColor(0, 0, 0), true),
            ["background-color"] = new(new CssColor(0, 0, 0, 0), false),
            ["font-family"] = new(new CssFontFamilies(Array.AsReadOnly(new[] { "serif" })), true),
            ["font-size"] = new(new CssLength(16, "px"), true),
            ["font-weight"] = new(new CssNumber(400), true),
            ["font-style"] = new(new CssKeyword("normal"), true),
            ["line-height"] = new(new CssKeyword("normal"), true),
            ["text-align"] = new(new CssKeyword("start"), true),
            ["text-align-last"] = new(new CssKeyword("auto"), true),
            ["text-indent"] = new(new CssLength(0, "px"), true),
            ["text-transform"] = new(new CssKeyword("none"), true),
            ["word-spacing"] = new(new CssKeyword("normal"), true),
            ["text-decoration-line"] = new(new CssKeyword("none"), false),
            ["text-decoration-thickness"] = new(new CssKeyword("auto"), false),
            ["text-decoration-style"] = new(new CssKeyword("solid"), false),
            ["text-decoration-color"] = new(new CssKeyword("currentcolor"), false),
            ["white-space"] = new(new CssKeyword("normal"), true),
            ["box-sizing"] = new(new CssKeyword("content-box"), false)
        };
        foreach (var dimension in new[] { "width", "height" })
        {
            result[dimension] = new(new CssKeyword("auto"), false);
            result["min-" + dimension] = new(new CssKeyword("auto"), false);
            result["max-" + dimension] = new(new CssKeyword("none"), false);
        }
        foreach (var side in Sides)
        {
            result["margin-" + side] = new(new CssLength(0, "px"), false);
            result["padding-" + side] = new(new CssLength(0, "px"), false);
            result["border-" + side + "-width"] = new(new CssLength(3, "px"), false);
            result["border-" + side + "-style"] = new(new CssKeyword("none"), false);
            result["border-" + side + "-color"] = new(new CssKeyword("currentcolor"), false);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, CssProperty>(result);
    }

    internal static List<CssAssignment> Expand(IEnumerable<CssDeclaration> declarations, CssContext context)
    {
        var result = new List<CssAssignment>();
        foreach (var declaration in declarations)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var name = declaration.Name;
            var value = declaration.Value.Where(t => t.Kind != CssTokenKind.Whitespace).ToList();
            var wide = value.Count == 1 && value[0].Kind == CssTokenKind.Ident && Wide.Contains(CssText.Lower(value[0].Value))
                ? new CssKeyword(CssText.Lower(value[0].Value)) : null;
            if (name.StartsWith("--", StringComparison.Ordinal) || value.Any(t => t.Kind == CssTokenKind.Function
                && CssText.Lower(t.Value) is "var" or "env" or "calc" or "min" or "max" or "clamp"))
            {
                context.Error("unsupported-value", declaration.Offset, "Custom properties and calculated/substituted values are deferred.");
                continue;
            }
            if (name == "all")
            {
                if (wide is null) { Invalid(); continue; }
                foreach (var property in Registry.Keys) { Add(property, wide); }
            }
            else if (name is "margin" or "padding" or "border-width" or "border-style" or "border-color")
            {
                var prefix = name.Split('-')[0];
                var suffix = name.StartsWith("border-", StringComparison.Ordinal) ? "-" + name.Split('-')[1] : "";
                var names = Sides.Select(s => prefix + "-" + s + suffix).ToArray();
                if (wide is not null) { foreach (var property in names) { Add(property, wide); } continue; }
                var components = Components(value);
                if (components.Count is < 1 or > 4) { Invalid(); continue; }
                var values = components.Select(t => Parse(names[0], t)).ToList();
                if (values.Any(v => v is null)) { Invalid(); continue; }
                var expanded = new[] { values[0], values.Count > 1 ? values[1] : values[0],
                    values.Count > 2 ? values[2] : values[0], values.Count > 3 ? values[3] : values.Count > 1 ? values[1] : values[0] };
                for (var i = 0; i < 4; i++) { Add(names[i], expanded[i]!); }
            }
            else if (name == "border" || Sides.Any(s => name == "border-" + s))
            {
                var sides = name == "border" ? Sides : [name["border-".Length..]];
                if (wide is not null)
                {
                    foreach (var side in sides)
                    {
                        foreach (var kind in new[] { "width", "style", "color" }) { Add("border-" + side + "-" + kind, wide); }
                    }
                    continue;
                }
                CssValue? width = null, style = null, color = null;
                var components = Components(value);
                var valid = components.Count is >= 1 and <= 3;
                foreach (var component in components)
                {
                    if (Parse("border-top-width", component) is { } w && width is null) { width = w; }
                    else if (Parse("border-top-style", component) is { } s && style is null) { style = s; }
                    else if (Parse("border-top-color", component) is { } c && color is null) { color = c; }
                    else { valid = false; }
                }
                if (!valid) { Invalid(); continue; }
                foreach (var side in sides)
                {
                    Add("border-" + side + "-width", width ?? Registry["border-top-width"].Initial);
                    Add("border-" + side + "-style", style ?? Registry["border-top-style"].Initial);
                    Add("border-" + side + "-color", color ?? Registry["border-top-color"].Initial);
                }
            }
            else if (name == "font")
            {
                var names = new[] { "font-style", "font-weight", "font-size", "line-height", "font-family" };
                if (wide is not null) { foreach (var property in names) { Add(property, wide); } continue; }
                CssValue? style = null, weight = null, size = null;
                var index = 0;
                var prefixCount = 0;
                var valid = true;
                while (index < value.Count)
                {
                    var component = new List<CssToken> { value[index++] };
                    if (Parse("font-size", component) is { } parsedSize) { size = parsedSize; break; }
                    if (++prefixCount > 4) { valid = false; break; }
                    if (component[0].Kind == CssTokenKind.Ident && CssText.Lower(component[0].Value) == "normal") { continue; }
                    if (style is null && Parse("font-style", component) is { } parsedStyle) { style = parsedStyle; }
                    else if (weight is null && Parse("font-weight", component) is { } parsedWeight) { weight = parsedWeight; }
                    else { valid = false; break; }
                }
                if (!valid || size is null) { Invalid(); continue; }
                var line = Registry["line-height"].Initial;
                if (index < value.Count && value[index].Kind == CssTokenKind.Delim && value[index].Value == "/")
                {
                    index++;
                    if (index == value.Count || Parse("line-height", [value[index++]]) is not { } parsedLine)
                    { Invalid(); continue; }
                    line = parsedLine;
                }
                if (ParseFamilies(value.Skip(index).ToArray()) is not { } families) { Invalid(); continue; }
                Add(names[0], style ?? Registry[names[0]].Initial);
                Add(names[1], weight ?? Registry[names[1]].Initial);
                Add(names[2], size);
                Add(names[3], line);
                Add(names[4], families);
            }
            else if (name == "background")
            {
                CssValue? color = wide;
                if (wide is null)
                {
                    var components = Components(value);
                    var valid = components.Count is >= 1 and <= 2;
                    var none = false;
                    foreach (var component in components)
                    {
                        if (component.Count == 1 && component[0].Kind == CssTokenKind.Ident
                            && CssText.Lower(component[0].Value) == "none" && !none) { none = true; }
                        else if (color is null && Color(component) is { } parsed) { color = parsed; }
                        else { valid = false; }
                    }
                    if (!valid) { Invalid(); continue; }
                }
                Add("background-color", color ?? Registry["background-color"].Initial);
            }
            else if (name == "list-style")
            {
                var names = new[] { "list-style-type", "list-style-position", "list-style-image" };
                if (wide is not null) { foreach (var property in names) { Add(property, wide); } continue; }
                CssValue? type = null, position = null;
                var noneCount = 0;
                var valid = value.Count is >= 1 and <= 3;
                foreach (var token in value)
                {
                    var keyword = token.Kind == CssTokenKind.Ident ? CssText.Lower(token.Value) : "";
                    if (keyword == "none") { noneCount++; }
                    else if (keyword == "outside" && position is null) { position = new CssKeyword(keyword); }
                    else if (type is null && IsListStyleType(keyword)) { type = new CssKeyword(keyword); }
                    else { valid = false; }
                }
                if (!valid || noneCount > 2 || noneCount == 2 && type is not null) { Invalid(); continue; }
                Add(names[0], type ?? (noneCount > 0 ? new CssKeyword("none") : Registry[names[0]].Initial));
                Add(names[1], position ?? Registry[names[1]].Initial);
                Add(names[2], Registry[names[2]].Initial);
            }
            else if (name == "text-decoration")
            {
                if (wide is not null)
                {
                    Add("text-decoration-line", wide);
                    Add("text-decoration-thickness", wide);
                    Add("text-decoration-style", wide);
                    Add("text-decoration-color", wide);
                    continue;
                }
                var components = Components(value);
                var valid = components.Count is >= 1 and <= 6;
                var lineTokens = new List<CssToken>();
                CssValue? thickness = null, style = null, color = null;
                foreach (var component in components)
                {
                    if (Parse("text-decoration-line", component) is not null) { lineTokens.AddRange(component); }
                    else if (thickness is null && Parse("text-decoration-thickness", component) is { } parsedThickness) { thickness = parsedThickness; }
                    else if (style is null && Parse("text-decoration-style", component) is { } parsedStyle) { style = parsedStyle; }
                    else if (color is null && Parse("text-decoration-color", component) is { } parsedColor) { color = parsedColor; }
                    else { valid = false; }
                }
                var line = lineTokens.Count == 0 ? Registry["text-decoration-line"].Initial
                    : Parse("text-decoration-line", lineTokens);
                if (!valid || line is null) { Invalid(); continue; }
                Add("text-decoration-line", line);
                Add("text-decoration-thickness", thickness ?? Registry["text-decoration-thickness"].Initial);
                Add("text-decoration-style", style ?? Registry["text-decoration-style"].Initial);
                Add("text-decoration-color", color ?? Registry["text-decoration-color"].Initial);
            }
            else if (Registry.ContainsKey(name))
            {
                var parsed = wide ?? Parse(name, declaration.Value);
                if (parsed is null) { Invalid(); }
                else { Add(name, parsed); }
            }
            else
            {
                context.Error("unsupported-property", declaration.Offset, $"Property '{name}' is outside the supported static subset.");
            }

            void Add(string property, CssValue parsed)
            {
                context.Assignment();
                result.Add(new(property, parsed, declaration.Important, declaration.Offset));
            }
            void Invalid() => context.Error("invalid-property-value", declaration.Offset, $"Unsupported or invalid value for '{name}'.");
        }
        return result;
    }

    private static CssValue? Parse(string name, IReadOnlyList<CssToken> input)
    {
        var tokens = input.Where(t => t.Kind != CssTokenKind.Whitespace).ToList();
        if (tokens.Count == 0) { return null; }
        if (name is "color" or "background-color" || name.EndsWith("-color", StringComparison.Ordinal)) { return Color(tokens); }
        if (name == "font-family") { return ParseFamilies(input); }
        if (name == "text-decoration-line") { return ParseDecorationLines(tokens); }
        if (name == "border-spacing")
        {
            if (tokens.Count is < 1 or > 2) { return null; }
            var horizontal = Length(tokens[0], false);
            if (horizontal is not { Value: >= 0 }) { return null; }
            var vertical = tokens.Count == 2 ? Length(tokens[1], false) : horizontal;
            return vertical is { Value: >= 0 } v ? new CssBorderSpacing(horizontal, v) : null;
        }
        if (tokens.Count != 1) { return null; }
        var token = tokens[0];
        var keyword = token.Kind == CssTokenKind.Ident ? CssText.Lower(token.Value) : "";
        if (name == "display")
        {
            return Keyword(keyword, "none", "block", "inline", "inline-block", "list-item",
                "table", "table-caption", "table-column-group", "table-column", "table-row-group",
                "table-header-group", "table-footer-group", "table-row", "table-cell");
        }
        if (name == "content-visibility") { return Keyword(keyword, "visible", "hidden", "auto"); }
        if (name == "table-layout") { return Keyword(keyword, "auto"); }
        if (name == "caption-side") { return Keyword(keyword, "top", "bottom"); }
        if (name == "border-collapse") { return Keyword(keyword, "separate"); }
        if (name == "vertical-align") { return Keyword(keyword, "baseline", "top", "middle", "bottom"); }
        if (name == "list-style-type") { return IsListStyleType(keyword) ? new CssKeyword(keyword) : null; }
        if (name == "list-style-position") { return Keyword(keyword, "outside"); }
        if (name == "list-style-image") { return Keyword(keyword, "none"); }
        if (name is "overflow-x" or "overflow-y") { return Keyword(keyword, "visible", "hidden", "auto"); }
        if (name == "box-sizing") { return Keyword(keyword, "content-box", "border-box"); }
        if (name == "font-style") { return Keyword(keyword, "normal", "italic", "oblique"); }
        if (name == "text-align-last")
        { return Keyword(keyword, "auto", "start", "end", "left", "right", "center", "justify"); }
        if (name == "text-align") { return Keyword(keyword, "start", "end", "left", "right", "center", "justify"); }
        if (name == "text-transform") { return Keyword(keyword, "none", "uppercase", "lowercase"); }
        if (name == "word-spacing")
        {
            if (keyword == "normal") { return new CssKeyword(keyword); }
            var spacing = Length(token, false);
            return spacing is { Value: >= 0 } ? spacing : null;
        }
        if (name == "text-decoration-thickness")
        {
            if (keyword is "auto" or "from-font") { return new CssKeyword(keyword); }
            if (keyword is "thin" or "medium" or "thick")
            { return new CssLength(keyword == "thin" ? 1 : keyword == "medium" ? 3 : 5, "px"); }
        }
        if (name == "text-decoration-style") { return Keyword(keyword, "solid", "double"); }
        if (name == "white-space") { return Keyword(keyword, "normal", "pre", "nowrap", "pre-wrap", "pre-line", "break-spaces"); }
        if (name == "font-weight")
        {
            if (keyword is "normal" or "bold") { return new CssNumber(keyword == "bold" ? 700 : 400); }
            if (keyword is "bolder" or "lighter") { return new CssKeyword(keyword); }
            return token.Kind == CssTokenKind.Number && Number(token) is >= 1 and <= 1000 and var weight ? new CssNumber(weight) : null;
        }
        if (name.EndsWith("-style", StringComparison.Ordinal)) { return BorderStyles.Contains(keyword) ? new CssKeyword(keyword) : null; }
        if (name == "font-size")
        {
            if (AbsoluteFontSize(keyword) is { } size) { return size; }
            if (keyword is "larger" or "smaller") { return new CssKeyword(keyword); }
        }
        if (name == "line-height")
        {
            if (keyword == "normal") { return new CssKeyword(keyword); }
            if (token.Kind == CssTokenKind.Number && Number(token) is >= 0 and var line) { return new CssNumber(line); }
        }
        var borderWidth = name.StartsWith("border-", StringComparison.Ordinal);
        if (borderWidth && keyword is "thin" or "medium" or "thick")
        {
            return new CssLength(keyword == "thin" ? 1 : keyword == "medium" ? 3 : 5, "px");
        }
        if (keyword == "auto" && (name.StartsWith("margin-", StringComparison.Ordinal)
            || name is "width" or "height" or "min-width" or "min-height")) { return new CssKeyword(keyword); }
        if (keyword == "none" && name is "max-width" or "max-height") { return new CssKeyword(keyword); }
        var length = Length(token, !borderWidth);
        return length is not null && (length.Value >= 0 || name.StartsWith("margin-", StringComparison.Ordinal)
            || name == "text-indent") ? length : null;
    }

    private static CssValue? ParseDecorationLines(IReadOnlyList<CssToken> tokens)
    {
        var underline = false;
        var overline = false;
        var lineThrough = false;
        foreach (var token in tokens)
        {
            if (token.Kind != CssTokenKind.Ident) { return null; }
            switch (CssText.Lower(token.Value))
            {
                case "none" when tokens.Count == 1: return new CssKeyword("none");
                case "underline" when !underline: underline = true; break;
                case "overline" when !overline: overline = true; break;
                case "line-through" when !lineThrough: lineThrough = true; break;
                default: return null;
            }
        }

        var count = (underline ? 1 : 0) + (overline ? 1 : 0) + (lineThrough ? 1 : 0);
        return count switch
        {
            1 when underline => new CssKeyword("underline"),
            1 when overline => new CssKeyword("overline"),
            1 => new CssKeyword("line-through"),
            >= 2 => new CssTextDecorationLines(underline, overline, lineThrough),
            _ => null
        };
    }

    private static bool IsListStyleType(string keyword) =>
        keyword is "disc" or "circle" or "square" or "decimal" or "decimal-leading-zero" or "none"
            or "lower-alpha" or "upper-alpha" or "lower-latin" or "upper-latin"
            or "lower-roman" or "upper-roman";

    private static CssKeyword? Keyword(string keyword, params string[] allowed) => allowed.Contains(keyword, StringComparer.Ordinal)
        ? new(keyword) : null;
    private static double? Number(CssToken token) => double.TryParse(token.Value, NumberStyles.Float, CultureInfo.InvariantCulture,
        out var number) && double.IsFinite(number) ? number : null;
    private static CssLength? Length(CssToken token, bool percentage)
    {
        var number = Number(token);
        if (number is null) { return null; }
        if (token.Kind == CssTokenKind.Number && number == 0) { return new(0, "px"); }
        if (token.Kind == CssTokenKind.Percentage && percentage) { return new(number.Value, "%"); }
        if (token.Kind != CssTokenKind.Dimension) { return null; }
        var unit = CssText.Lower(token.Unit);
        return unit switch
        {
            "px" or "em" or "rem" => new(number.Value, unit),
            "in" => new(number.Value * 96, "px"),
            "cm" => new(number.Value * (96 / 2.54), "px"),
            "mm" => new(number.Value * (96 / 25.4), "px"),
            "q" => new(number.Value * (96 / 101.6), "px"),
            "pt" => new(number.Value * (96 / 72d), "px"),
            "pc" => new(number.Value * 16, "px"),
            _ => null
        };
    }

    internal static CssFontFamilies? ParseFamilies(IReadOnlyList<CssToken> tokens)
    {
        var names = new List<string>();
        var current = new List<CssToken>();
        foreach (var token in tokens)
        {
            if (token.Kind == CssTokenKind.Comma) { if (!Consume()) { return null; } }
            else if (token.Kind != CssTokenKind.Whitespace) { current.Add(token); }
        }
        if (!Consume()) { return null; }
        return new(names.AsReadOnly());

        bool Consume()
        {
            if (current.Count == 0) { return false; }
            if (current.Count == 1 && current[0].Kind == CssTokenKind.String) { names.Add(current[0].Value); }
            else if (current.All(t => t.Kind == CssTokenKind.Ident))
            {
                var name = string.Join(" ", current.Select(t => t.Value));
                if (current.Any(t => Wide.Contains(CssText.Lower(t.Value)))) { return false; }
                names.Add(name);
            }
            else { return false; }
            current.Clear();
            return true;
        }
    }

    private static CssValue? Color(List<CssToken> tokens)
    {
        if (tokens.Count == 1)
        {
            var token = tokens[0];
            if (token.Kind == CssTokenKind.Ident)
            {
                var name = CssText.Lower(token.Value);
                if (name == "currentcolor") { return new CssKeyword(name); }
                return Colors.GetValueOrDefault(name);
            }
            if (token.Kind == CssTokenKind.Hash && token.Value.All(char.IsAsciiHexDigit))
            {
                var hex = token.Value;
                if (hex.Length is 3 or 4) { hex = string.Concat(hex.Select(c => new string(c, 2))); }
                if (hex.Length is not (6 or 8)) { return null; }
                return new CssColor(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16),
                    Convert.ToByte(hex[4..6], 16), hex.Length == 8 ? Convert.ToByte(hex[6..8], 16) : (byte)255);
            }
        }
        if (tokens[0].Kind != CssTokenKind.Function || tokens[^1].Kind != CssTokenKind.CloseParen) { return null; }
        var function = CssText.Lower(tokens[0].Value);
        if (function == "color-mix") { return ColorMixFunction(tokens.Skip(1).Take(tokens.Count - 2).ToList()); }
        if (function == "color") { return ColorFunction(tokens.Skip(1).Take(tokens.Count - 2).ToList()); }
        if (function is not ("rgb" or "rgba" or "hsl" or "hsla" or "hwb" or "lab" or "lch" or "oklab" or "oklch")) { return null; }
        var args = tokens.Skip(1).Take(tokens.Count - 2).ToList();
        var legacy = args.Any(t => t.Kind == CssTokenKind.Comma);
        var values = ColorFunctionComponents(args, legacy);
        if (values is null) { return null; }
        if (function is "hsl" or "hsla") { return HslColor(values, legacy); }
        if (function == "hwb") { return legacy ? null : HwbColor(values); }
        if (function == "lab") { return legacy ? null : LabColor(values); }
        if (function == "lch") { return legacy ? null : LchColor(values); }
        if (function == "oklab") { return legacy ? null : OklabColor(values); }
        if (function == "oklch") { return legacy ? null : OklchColor(values); }
        if (legacy)
        {
            if (values.Take(3).Any(t => t.Kind is not (CssTokenKind.Number or CssTokenKind.Percentage))
                || values.Take(3).Select(t => t.Kind).Distinct().Count() != 1
                || values.Count == 4 && values[3].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage)) { return null; }
        }
        else if (values.Any(token => token.Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(token)))
        {
            return null;
        }
        var numbers = values.Select(token => token.Kind == CssTokenKind.Ident ? (double?)0 : Number(token)).ToList();
        if (numbers.Any(n => n is null)) { return null; }
        byte Channel(int index, bool alpha = false) => (byte)Math.Round(Math.Clamp(
            values[index].Kind == CssTokenKind.Percentage ? numbers[index]!.Value / 100 * 255
                : numbers[index]!.Value * (alpha ? 255 : 1), 0, 255),
            MidpointRounding.AwayFromZero);
        return new CssColor(Channel(0), Channel(1), Channel(2), values.Count == 4 ? Channel(3, true) : (byte)255);
    }

    private static CssColor? ColorMixFunction(IReadOnlyList<CssToken> args)
    {
        var groups = new List<List<CssToken>> { new() };
        var stack = new Stack<CssTokenKind>();
        foreach (var token in args)
        {
            if (token.Kind == CssTokenKind.Comma && stack.Count == 0)
            {
                groups.Add([]);
                continue;
            }

            groups[^1].Add(token);
            if (CssText.Opens(token.Kind)) { stack.Push(CssText.Closing(token.Kind)); }
            else if (stack.TryPeek(out var close) && token.Kind == close) { stack.Pop(); }
        }

        if (groups.Count is < 2 or > 3)
        {
            return null;
        }

        var colorSpace = "oklab";
        var colorGroups = groups;
        if (groups.Count == 3)
        {
            if (groups[0].Count != 2
                || groups[0][0].Kind != CssTokenKind.Ident || CssText.Lower(groups[0][0].Value) != "in"
                || groups[0][1].Kind != CssTokenKind.Ident)
            {
                return null;
            }

            colorSpace = CssText.Lower(groups[0][1].Value);
            if (colorSpace is not ("srgb" or "srgb-linear" or "lab" or "oklab"
                or "xyz" or "xyz-d65" or "xyz-d50"))
            {
                return null;
            }
            colorGroups = groups.Skip(1).ToList();
        }

        var colors = new CssColor[2];
        var percentages = new double?[2];
        for (var index = 0; index < colors.Length; index++)
        {
            var colorTokens = colorGroups[index].ToList();
            var percentageIndex = colorTokens.Count > 0 && colorTokens[0].Kind == CssTokenKind.Percentage
                ? 0
                : colorTokens.Count > 0 && colorTokens[^1].Kind == CssTokenKind.Percentage ? colorTokens.Count - 1 : -1;
            if (percentageIndex >= 0)
            {
                if (Number(colorTokens[percentageIndex]) is not { } percentage || percentage is < 0 or > 100) { return null; }
                percentages[index] = percentage;
                colorTokens.RemoveAt(percentageIndex);
            }

            if (colorTokens.Count == 0
                || colorTokens.Any(token => IsNone(token)
                    || token.Kind == CssTokenKind.Function && CssText.Lower(token.Value) == "color-mix")
                || Color(colorTokens) is not CssColor color)
            {
                return null;
            }

            colors[index] = color;
        }

        if (percentages[0] is null && percentages[1] is null)
        {
            percentages[0] = 50;
            percentages[1] = 50;
        }
        else if (percentages[0] is null)
        {
            percentages[0] = 100 - percentages[1]!.Value;
        }
        else if (percentages[1] is null)
        {
            percentages[1] = 100 - percentages[0]!.Value;
        }

        var total = percentages[0]!.Value + percentages[1]!.Value;
        var progress = total == 0 ? 0.5 : percentages[1]!.Value / total;
        var alphaMultiplier = Math.Min(total, 100) / 100;
        var firstAlpha = colors[0].Alpha / 255d;
        var secondAlpha = colors[1].Alpha / 255d;
        var mixedAlpha = firstAlpha * (1 - progress) + secondAlpha * progress;

        double MixPremultiplied(double firstComponent, double secondComponent)
        {
            var premultiplied = firstComponent * firstAlpha * (1 - progress)
                + secondComponent * secondAlpha * progress;
            return mixedAlpha == 0 ? premultiplied : premultiplied / mixedAlpha;
        }

        if (colorSpace is "xyz" or "xyz-d65" or "xyz-d50")
        {
            var first = SrgbToXyzD65(colors[0]);
            var second = SrgbToXyzD65(colors[1]);
            if (colorSpace == "xyz-d50")
            {
                first = XyzD65ToD50(first.X, first.Y, first.Z);
                second = XyzD65ToD50(second.X, second.Y, second.Z);
            }

            var x = MixPremultiplied(first.X, second.X);
            var y = MixPremultiplied(first.Y, second.Y);
            var z = MixPremultiplied(first.Z, second.Z);
            var converted = colorSpace == "xyz-d50"
                ? XyzD50ToSrgb(x, y, z)
                : XyzD65ToSrgb(x, y, z);
            if (converted is not { } srgb) { return null; }

            return new CssColor(
                SrgbChannel(srgb.Red),
                SrgbChannel(srgb.Green),
                SrgbChannel(srgb.Blue),
                SrgbChannel(mixedAlpha * alphaMultiplier));
        }

        if (colorSpace is "lab" or "oklab")
        {
            var first = colorSpace == "lab" ? SrgbToLab(colors[0]) : SrgbToOklab(colors[0]);
            var second = colorSpace == "lab" ? SrgbToLab(colors[1]) : SrgbToOklab(colors[1]);
            var lightness = MixPremultiplied(first.Lightness, second.Lightness);
            var a = MixPremultiplied(first.A, second.A);
            var b = MixPremultiplied(first.B, second.B);
            var alpha = mixedAlpha * alphaMultiplier;
            return colorSpace == "lab"
                ? LabToSrgb(lightness, a, b, alpha)
                : OklabToSrgb(lightness, a, b, alpha);
        }

        if (colorSpace == "srgb-linear")
        {
            byte MixLinearChannel(byte first, byte second)
            {
                var firstLinear = LinearizeSrgbChannel(first / 255d);
                var secondLinear = LinearizeSrgbChannel(second / 255d);
                var premultiplied = firstLinear * firstAlpha * (1 - progress)
                    + secondLinear * secondAlpha * progress;
                var mixed = mixedAlpha == 0 ? premultiplied : premultiplied / mixedAlpha;
                return SrgbChannel(EncodeSrgbChannel(mixed));
            }

            return new CssColor(
                MixLinearChannel(colors[0].Red, colors[1].Red),
                MixLinearChannel(colors[0].Green, colors[1].Green),
                MixLinearChannel(colors[0].Blue, colors[1].Blue),
                SrgbChannel(mixedAlpha * alphaMultiplier));
        }

        byte MixChannel(byte first, byte second)
        {
            var premultiplied = first / 255d * firstAlpha * (1 - progress)
                + second / 255d * secondAlpha * progress;
            return SrgbChannel(mixedAlpha == 0 ? premultiplied : premultiplied / mixedAlpha);
        }

        return new CssColor(
            MixChannel(colors[0].Red, colors[1].Red),
            MixChannel(colors[0].Green, colors[1].Green),
            MixChannel(colors[0].Blue, colors[1].Blue),
            SrgbChannel(mixedAlpha * alphaMultiplier));
    }

    private static (double Lightness, double A, double B) SrgbToOklab(CssColor color)
    {
        var red = LinearizeSrgbChannel(color.Red / 255d);
        var green = LinearizeSrgbChannel(color.Green / 255d);
        var blue = LinearizeSrgbChannel(color.Blue / 255d);
        return LinearSrgbToOklab(red, green, blue);
    }

    private static (double Lightness, double A, double B) LinearSrgbToOklab(double red, double green, double blue)
    {
        // CSS Color 4 linear sRGB to XYZ D65 to Oklab matrices.
        var x = 506752d / 1228815 * red + 87881d / 245763 * green + 12673d / 70218 * blue;
        var y = 87098d / 409605 * red + 175762d / 245763 * green + 12673d / 175545 * blue;
        var z = 7918d / 409605 * red + 87881d / 737289 * green + 1001167d / 1053270 * blue;
        var l = Math.Cbrt(0.8190224379967030 * x + 0.3619062600528904 * y - 0.1288737815209879 * z);
        var m = Math.Cbrt(0.0329836539323885 * x + 0.9292868615863434 * y + 0.0361446663506424 * z);
        var s = Math.Cbrt(0.0481771893596242 * x + 0.2642395317527308 * y + 0.6335478284694309 * z);
        return (
            0.2104542683093140 * l + 0.7936177747023054 * m - 0.0040720430116193 * s,
            1.9779985324311684 * l - 2.4285922420485799 * m + 0.4505937096174110 * s,
            0.0259040424655478 * l + 0.7827717124575296 * m - 0.8086757549230774 * s);
    }

    private static (double Lightness, double A, double B) SrgbToLab(CssColor color)
    {
        var (x, y, z) = SrgbToXyzD65(color);
        var (d50X, d50Y, d50Z) = XyzD65ToD50(x, y, z);
        var fx = LabForward(d50X / 0.96422);
        var fy = LabForward(d50Y);
        var fz = LabForward(d50Z / 0.82521);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static (double X, double Y, double Z) XyzD65ToD50(double x, double y, double z)
    {
        // CSS Color 4 Bradford chromatic adaptation from D65 to D50.
        return (
            1.0479297925449969 * x + 0.022946870601609652 * y - 0.05019226628920524 * z,
            0.02962780877005599 * x + 0.9904344267538799 * y - 0.017073799063418826 * z,
            -0.009243040646204504 * x + 0.015055191490298152 * y + 0.7518742814281371 * z);
    }

    private static (double X, double Y, double Z) SrgbToXyzD65(CssColor color)
    {
        var red = LinearizeSrgbChannel(color.Red / 255d);
        var green = LinearizeSrgbChannel(color.Green / 255d);
        var blue = LinearizeSrgbChannel(color.Blue / 255d);

        var x = 506752d / 1228815 * red + 87881d / 245763 * green + 12673d / 70218 * blue;
        var y = 87098d / 409605 * red + 175762d / 245763 * green + 12673d / 175545 * blue;
        var z = 7918d / 409605 * red + 87881d / 737289 * green + 1001167d / 1053270 * blue;
        return (x, y, z);
    }

    private static double LabForward(double value)
    {
        const double epsilon = 216d / 24389;
        const double kappa = 24389d / 27;
        return value > epsilon ? Math.Cbrt(value) : (kappa * value + 16) / 116;
    }

    private static List<CssToken>? ColorFunctionComponents(IReadOnlyList<CssToken> args, bool legacy)
    {
        if (legacy)
        {
            var commaValues = args.Where(t => t.Kind != CssTokenKind.Comma).ToList();
            return commaValues.Count is 3 or 4 && args.Count == commaValues.Count * 2 - 1
                && args.Where((_, i) => i % 2 == 1).All(t => t.Kind == CssTokenKind.Comma) ? commaValues : null;
        }
        if (args.Count != 3 && (args.Count != 5 || !args[3].IsDelimiter("/"))) { return null; }
        var values = args.Take(3).ToList();
        if (args.Count == 5) { values.Add(args[4]); }
        return values;
    }

    private static CssColor? ColorFunction(IReadOnlyList<CssToken> args)
    {
        if (args.Count == 0 || args[0].Kind != CssTokenKind.Ident) { return null; }
        var space = CssText.Lower(args[0].Value);
        var prophotoRgb = space == "prophoto-rgb";
        var xyzD50 = space == "xyz-d50";
        var xyzD65 = space is "xyz" or "xyz-d65";
        if (!prophotoRgb && !xyzD50 && !xyzD65
            && space is not ("srgb" or "srgb-linear" or "display-p3" or "display-p3-linear" or "a98-rgb" or "rec2020"))
        {
            return null;
        }
        var values = ColorFunctionComponents(args.Skip(1).ToList(), legacy: false);
        if (values is null) { return null; }
        var channels = new double[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            if (ColorComponent(values[i], allowNone: true) is not { } component) { return null; }
            channels[i] = values[i].Kind == CssTokenKind.Percentage ? component / 100 : component;
        }
        if (!xyzD50 && !xyzD65 && channels.Take(3).Any(channel => channel is < 0 or > 1)) { return null; }
        if (xyzD50)
        {
            if (XyzD50ToSrgb(channels[0], channels[1], channels[2]) is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (xyzD65)
        {
            if (XyzD65ToSrgb(channels[0], channels[1], channels[2]) is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (prophotoRgb)
        {
            if (ProPhotoRgbToSrgb(channels[0], channels[1], channels[2]) is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (space is "display-p3" or "display-p3-linear")
        {
            if (DisplayP3ToSrgb(channels[0], channels[1], channels[2], linearInput: space == "display-p3-linear")
                is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (space == "a98-rgb")
        {
            if (A98RgbToSrgb(channels[0], channels[1], channels[2]) is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (space == "rec2020")
        {
            if (Rec2020ToSrgb(channels[0], channels[1], channels[2]) is not { } converted) { return null; }
            channels[0] = converted.Red;
            channels[1] = converted.Green;
            channels[2] = converted.Blue;
        }
        else if (space == "srgb-linear")
        {
            for (var i = 0; i < 3; i++)
            {
                channels[i] = EncodeSrgbChannel(channels[i]);
            }
        }
        return new CssColor(SrgbChannel(channels[0]), SrgbChannel(channels[1]), SrgbChannel(channels[2]),
            values.Count == 4 ? SrgbChannel(channels[3]) : (byte)255);
    }

    private static (double Red, double Green, double Blue)? DisplayP3ToSrgb(
        double red, double green, double blue, bool linearInput)
    {
        var linearRed = linearInput ? red : LinearizeSrgbChannel(red);
        var linearGreen = linearInput ? green : LinearizeSrgbChannel(green);
        var linearBlue = linearInput ? blue : LinearizeSrgbChannel(blue);

        // Combined CSS Color 4 Display-P3 to XYZ D65 to linear sRGB matrices.
        var srgbRed = 3685649d / 3008840 * linearRed - 676809d / 3008840 * linearGreen;
        var srgbGreen = -5617931d / 133579120 * linearRed + 139197051d / 133579120 * linearGreen;
        var srgbBlue = -1323971d / 67420360 * linearRed - 1514763d / 19262960 * linearGreen
            + 148092003d / 134840720 * linearBlue;
        return EncodeSrgbIfInGamut(srgbRed, srgbGreen, srgbBlue)
            ?? RayTraceSrgbGamut(srgbRed, srgbGreen, srgbBlue);
    }

    private static (double Red, double Green, double Blue)? RayTraceSrgbGamut(
        double red, double green, double blue)
    {
        if (!double.IsFinite(red) || !double.IsFinite(green) || !double.IsFinite(blue)) { return null; }

        var (lightness, a, b) = LinearSrgbToOklab(red, green, blue);
        var chroma = Math.Sqrt(a * a + b * b);
        var hue = Math.Atan2(b, a);
        if (lightness >= 1) { return (1, 1, 1); }
        if (lightness <= 0) { return (0, 0, 0); }

        var anchor = OklabToLinearSrgb(lightness, 0, 0);
        anchor = ClampLinearSrgb(anchor);
        var origin = OklabToLinearSrgb(lightness, chroma * Math.Cos(hue), chroma * Math.Sin(hue));
        var last = origin;

        for (var iteration = 0; iteration < 4; iteration++)
        {
            if (iteration > 0)
            {
                var (_, currentA, currentB) = LinearSrgbToOklab(origin.Red, origin.Green, origin.Blue);
                var currentChroma = Math.Sqrt(currentA * currentA + currentB * currentB);
                origin = OklabToLinearSrgb(
                    lightness,
                    currentChroma * Math.Cos(hue),
                    currentChroma * Math.Sin(hue));
            }

            var intersection = CastSrgbRay(anchor, origin);
            if (intersection is not { } mapped)
            {
                origin = last;
                break;
            }

            if (iteration > 0 && IsInteriorSrgbPoint(origin))
            {
                anchor = origin;
            }

            origin = mapped;
            last = mapped;
        }

        return (
            EncodeSrgbChannel(Math.Clamp(origin.Red, 0, 1)),
            EncodeSrgbChannel(Math.Clamp(origin.Green, 0, 1)),
            EncodeSrgbChannel(Math.Clamp(origin.Blue, 0, 1)));
    }

    private static (double Red, double Green, double Blue)? CastSrgbRay(
        (double Red, double Green, double Blue) start,
        (double Red, double Green, double Blue) end)
    {
        var redDirection = end.Red - start.Red;
        var greenDirection = end.Green - start.Green;
        var blueDirection = end.Blue - start.Blue;
        var length = Math.Max(Math.Abs(redDirection), Math.Max(Math.Abs(greenDirection), Math.Abs(blueDirection)));
        var magnitude = Math.Max(
            Math.Max(Math.Abs(start.Red), Math.Abs(end.Red)),
            Math.Max(Math.Max(Math.Abs(start.Green), Math.Abs(end.Green)),
                Math.Max(Math.Abs(start.Blue), Math.Abs(end.Blue))));
        var near = double.NegativeInfinity;
        var far = double.PositiveInfinity;

        if (!UpdateSrgbRayBounds(start.Red, redDirection, ref near, ref far)
            || !UpdateSrgbRayBounds(start.Green, greenDirection, ref near, ref far)
            || !UpdateSrgbRayBounds(start.Blue, blueDirection, ref near, ref far)
            || length <= magnitude * 1e-12
            || near > far
            || far < 0)
        {
            return null;
        }

        if (near < 0) { near = far; }
        if (!double.IsFinite(near)) { return null; }

        return (
            start.Red + redDirection * near,
            start.Green + greenDirection * near,
            start.Blue + blueDirection * near);
    }

    private static bool UpdateSrgbRayBounds(double start, double direction, ref double near, ref double far)
    {
        if (direction == 0) { return start is >= 0 and <= 1; }

        var first = -start / direction;
        var second = (1 - start) / direction;
        near = Math.Max(Math.Min(first, second), near);
        far = Math.Min(Math.Max(first, second), far);
        return true;
    }

    private static bool IsInteriorSrgbPoint((double Red, double Green, double Blue) color) =>
        color.Red is > 1e-12 and < (1 - 1e-12)
        && color.Green is > 1e-12 and < (1 - 1e-12)
        && color.Blue is > 1e-12 and < (1 - 1e-12);

    private static (double Red, double Green, double Blue) ClampLinearSrgb(
        (double Red, double Green, double Blue) color) =>
        (Math.Clamp(color.Red, 0, 1), Math.Clamp(color.Green, 0, 1), Math.Clamp(color.Blue, 0, 1));

    private static (double Red, double Green, double Blue)? A98RgbToSrgb(double red, double green, double blue)
    {
        var linearRed = Math.Pow(red, 563d / 256);
        var linearGreen = Math.Pow(green, 563d / 256);
        var linearBlue = Math.Pow(blue, 563d / 256);

        // Combined CSS Color 4 A98 RGB to XYZ D65 to linear sRGB matrices.
        var srgbRed = 66942405d / 47872228 * linearRed - 19070177d / 47872228 * linearGreen;
        var srgbGreen = linearGreen;
        var srgbBlue = -11512411d / 268173353 * linearGreen + 279685764d / 268173353 * linearBlue;
        return EncodeSrgbIfInGamut(srgbRed, srgbGreen, srgbBlue);
    }

    private static (double Red, double Green, double Blue)? ProPhotoRgbToSrgb(double red, double green, double blue)
    {
        var linearRed = LinearizeProPhotoChannel(red);
        var linearGreen = LinearizeProPhotoChannel(green);
        var linearBlue = LinearizeProPhotoChannel(blue);

        // CSS Color 4 ProPhoto RGB to XYZ D50 matrix.
        var xyzX = 0.79776664490064230 * linearRed + 0.13518129740053308 * linearGreen
            + 0.03134773412839220 * linearBlue;
        var xyzY = 0.28807482881940130 * linearRed + 0.71183523424187300 * linearGreen
            + 0.00008993693872564 * linearBlue;
        var xyzZ = 0.82510460251046020 * linearBlue;
        return XyzD50ToSrgb(xyzX, xyzY, xyzZ);
    }

    private static double LinearizeProPhotoChannel(double channel) =>
        channel <= 1d / 32 ? channel / 16 : Math.Pow(channel, 1.8);

    private static (double Red, double Green, double Blue)? Rec2020ToSrgb(double red, double green, double blue)
    {
        var linearRed = Math.Pow(red, 2.4);
        var linearGreen = Math.Pow(green, 2.4);
        var linearBlue = Math.Pow(blue, 2.4);

        // Combined CSS Color 4 Rec. 2020 to XYZ D65 to linear sRGB matrices.
        var srgbRed = 2785571537d / 1677558947 * linearRed
            - 985802650d / 1677558947 * linearGreen - 122209940d / 1677558947 * linearBlue;
        var srgbGreen = -4638020506d / 37238079773 * linearRed
            + 42187016744d / 37238079773 * linearGreen - 310916465d / 37238079773 * linearBlue;
        var srgbBlue = -97469024d / 5369968309 * linearRed
            - 3780738464d / 37589778163 * linearGreen + 42052799795d / 37589778163 * linearBlue;
        return EncodeSrgbIfInGamut(srgbRed, srgbGreen, srgbBlue);
    }

    private static (double Red, double Green, double Blue)? XyzD65ToSrgb(double x, double y, double z)
    {
        var linearSrgb = XyzD65ToLinearSrgb(x, y, z);
        return EncodeSrgbIfInGamut(linearSrgb.Red, linearSrgb.Green, linearSrgb.Blue);
    }

    private static (double Red, double Green, double Blue) XyzD65ToLinearSrgb(double x, double y, double z)
    {
        // CSS Color 4 XYZ D65 to linear sRGB matrix.
        var srgbRed = 12831d / 3959 * x - 329d / 214 * y - 1974d / 3959 * z;
        var srgbGreen = -851781d / 878810 * x + 1648619d / 878810 * y + 36519d / 878810 * z;
        var srgbBlue = 705d / 12673 * x - 2585d / 12673 * y + 705d / 667 * z;
        return (srgbRed, srgbGreen, srgbBlue);
    }

    private static (double Red, double Green, double Blue)? XyzD50ToSrgb(double x, double y, double z)
    {
        // CSS Color 4 Bradford chromatic adaptation from D50 to D65.
        var d65X = 0.955473421488075 * x - 0.02309845494876471 * y + 0.06325924320057072 * z;
        var d65Y = -0.0283697093338637 * x + 1.0099953980813041 * y + 0.021041441191917323 * z;
        var d65Z = 0.012314014864481998 * x - 0.020507649298898964 * y + 1.330365926242124 * z;
        return XyzD65ToSrgb(d65X, d65Y, d65Z);
    }

    private static (double Red, double Green, double Blue)? EncodeSrgbIfInGamut(
        double red, double green, double blue)
    {
        if (!IsInSrgbGamut(red) || !IsInSrgbGamut(green) || !IsInSrgbGamut(blue))
        {
            return null;
        }

        return (
            EncodeSrgbChannel(Math.Clamp(red, 0, 1)),
            EncodeSrgbChannel(Math.Clamp(green, 0, 1)),
            EncodeSrgbChannel(Math.Clamp(blue, 0, 1)));
    }

    private static double LinearizeSrgbChannel(double channel) =>
        channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    private static double EncodeSrgbChannel(double channel) =>
        channel > 0.0031308 ? 1.055 * Math.Pow(channel, 1 / 2.4) - 0.055 : 12.92 * channel;

    private static bool IsInSrgbGamut(double channel) => channel >= -1e-12 && channel <= 1 + 1e-12;

    private static CssColor? HslColor(IReadOnlyList<CssToken> values, bool legacy)
    {
        if (legacy && (values[1].Kind != CssTokenKind.Percentage || values[2].Kind != CssTokenKind.Percentage)) { return null; }
        if (Hue(values[0], !legacy) is not { } hue
            || ColorComponent(values[1], !legacy) is not { } saturation
            || ColorComponent(values[2], !legacy) is not { } lightness
            || saturation > 100 || lightness is < 0 or > 100) { return null; }
        var alpha = values.Count == 4 ? ColorComponent(values[3], !legacy) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage ? alpha.Value / 100 : alpha.Value;

        saturation = Math.Max(0, saturation) / 100;
        lightness /= 100;
        var chroma = (1 - Math.Abs(2 * lightness - 1)) * saturation;
        var (red, green, blue) = HueChannels(hue, chroma);
        var offset = lightness - chroma / 2;
        return new CssColor(SrgbChannel(red + offset), SrgbChannel(green + offset), SrgbChannel(blue + offset),
            SrgbChannel(alphaValue));
    }

    private static CssColor? HwbColor(IReadOnlyList<CssToken> values)
    {
        if (Hue(values[0], allowNone: true) is not { } hue
            || ColorComponent(values[1], allowNone: true) is not { } whiteness
            || ColorComponent(values[2], allowNone: true) is not { } blackness) { return null; }
        var alpha = values.Count == 4 ? ColorComponent(values[3], allowNone: true) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage ? alpha.Value / 100 : alpha.Value;

        var total = whiteness + blackness;
        if (total >= 100)
        {
            var scale = Math.Max(Math.Abs(whiteness), Math.Abs(blackness));
            var scaledWhite = whiteness / scale;
            var scaledBlack = blackness / scale;
            var gray = scaledWhite / (scaledWhite + scaledBlack);
            return new CssColor(SrgbChannel(gray), SrgbChannel(gray), SrgbChannel(gray), SrgbChannel(alphaValue));
        }

        var whiteRatio = whiteness / 100;
        var blackRatio = blackness / 100;
        var (red, green, blue) = HueChannels(hue, chroma: 1);
        var remainingHue = 1 - whiteRatio - blackRatio;
        return new CssColor(
            SrgbChannel(red * remainingHue + whiteRatio),
            SrgbChannel(green * remainingHue + whiteRatio),
            SrgbChannel(blue * remainingHue + whiteRatio),
            SrgbChannel(alphaValue));
    }

    private static CssColor? LabColor(IReadOnlyList<CssToken> values)
    {
        if (values.Any(token => token.Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(token))
            || ColorComponent(values[0], allowNone: true) is not { } lightness
            || ColorComponent(values[1], allowNone: true) is not { } a
            || ColorComponent(values[2], allowNone: true) is not { } b) { return null; }

        if (values[1].Kind == CssTokenKind.Percentage) { a *= 1.25; }
        if (values[2].Kind == CssTokenKind.Percentage) { b *= 1.25; }
        var alpha = values.Count == 4 ? ColorComponent(values[3], allowNone: true) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage
            ? alpha.Value / 100 : alpha.Value;

        return LabToSrgb(lightness, a, b, alphaValue);
    }

    private static CssColor? LchColor(IReadOnlyList<CssToken> values)
    {
        if (values[0].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[0])
            || values[1].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[1])
            || values[2].Kind is not (CssTokenKind.Number or CssTokenKind.Dimension) && !IsNone(values[2])
            || values.Count == 4
                && values[3].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[3])
            || ColorComponent(values[0], allowNone: true) is not { } lightness
            || ColorComponent(values[1], allowNone: true) is not { } chroma
            || Hue(values[2], allowNone: true) is not { } hue) { return null; }

        chroma = Math.Max(0, chroma);
        if (values[1].Kind == CssTokenKind.Percentage) { chroma *= 1.5; }
        var alpha = values.Count == 4 ? ColorComponent(values[3], allowNone: true) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage
            ? alpha.Value / 100 : alpha.Value;
        var radians = (chroma <= 0.0015 ? 0 : hue) * Math.PI / 180;
        return LabToSrgb(lightness, chroma * Math.Cos(radians), chroma * Math.Sin(radians), alphaValue);
    }

    private static CssColor? OklabColor(IReadOnlyList<CssToken> values)
    {
        if (values.Any(token => token.Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(token))
            || ColorComponent(values[0], allowNone: true) is not { } lightness
            || ColorComponent(values[1], allowNone: true) is not { } a
            || ColorComponent(values[2], allowNone: true) is not { } b) { return null; }

        if (values[0].Kind == CssTokenKind.Percentage) { lightness /= 100; }
        if (values[1].Kind == CssTokenKind.Percentage) { a *= 0.004; }
        if (values[2].Kind == CssTokenKind.Percentage) { b *= 0.004; }
        var alpha = values.Count == 4 ? ColorComponent(values[3], allowNone: true) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage
            ? alpha.Value / 100 : alpha.Value;

        return OklabToSrgb(lightness, a, b, alphaValue);
    }

    private static CssColor? OklchColor(IReadOnlyList<CssToken> values)
    {
        if (values[0].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[0])
            || values[1].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[1])
            || values[2].Kind is not (CssTokenKind.Number or CssTokenKind.Dimension) && !IsNone(values[2])
            || values.Count == 4
                && values[3].Kind is not (CssTokenKind.Number or CssTokenKind.Percentage) && !IsNone(values[3])
            || ColorComponent(values[0], allowNone: true) is not { } lightness
            || ColorComponent(values[1], allowNone: true) is not { } chroma
            || Hue(values[2], allowNone: true) is not { } hue) { return null; }

        if (values[0].Kind == CssTokenKind.Percentage) { lightness /= 100; }
        if (values[1].Kind == CssTokenKind.Percentage) { chroma *= 0.004; }
        chroma = Math.Max(0, chroma);
        var alpha = values.Count == 4 ? ColorComponent(values[3], allowNone: true) : 1;
        if (alpha is null) { return null; }
        var alphaValue = values.Count == 4 && values[3].Kind == CssTokenKind.Percentage
            ? alpha.Value / 100 : alpha.Value;
        var radians = (chroma <= 0.000004 ? 0 : hue) * Math.PI / 180;
        return OklabToSrgb(lightness, chroma * Math.Cos(radians), chroma * Math.Sin(radians), alphaValue);
    }

    private static CssColor? OklabToSrgb(double lightness, double a, double b, double alphaValue)
    {
        lightness = Math.Clamp(lightness, 0, 1);
        if (lightness == 0) { return new CssColor(0, 0, 0, SrgbChannel(alphaValue)); }
        if (lightness == 1) { return new CssColor(255, 255, 255, SrgbChannel(alphaValue)); }

        var linearSrgb = OklabToLinearSrgb(lightness, a, b);
        if (EncodeSrgbIfInGamut(linearSrgb.Red, linearSrgb.Green, linearSrgb.Blue) is not { } converted)
        {
            return null;
        }

        return new CssColor(
            SrgbChannel(converted.Red),
            SrgbChannel(converted.Green),
            SrgbChannel(converted.Blue),
            SrgbChannel(alphaValue));
    }

    private static (double Red, double Green, double Blue) OklabToLinearSrgb(double lightness, double a, double b)
    {
        // CSS Color 4 Oklab to XYZ D65 transform.
        var l = lightness + 0.3963377773761749 * a + 0.2158037573099136 * b;
        var m = lightness - 0.1055613458156586 * a - 0.0638541728258133 * b;
        var s = lightness - 0.0894841775298119 * a - 1.2914855480194092 * b;
        l *= l * l;
        m *= m * m;
        s *= s * s;

        var x = 1.2268798758459243 * l - 0.5578149944602171 * m + 0.2813910456659647 * s;
        var y = -0.0405757452148008 * l + 1.1122868032803170 * m - 0.0717110580655164 * s;
        var z = -0.0763729366746601 * l - 0.4214933324022432 * m + 1.5869240198367816 * s;
        return XyzD65ToLinearSrgb(x, y, z);
    }

    private static CssColor? LabToSrgb(double lightness, double a, double b, double alphaValue)
    {
        lightness = Math.Clamp(lightness, 0, 100);
        if (lightness == 0) { return new CssColor(0, 0, 0, SrgbChannel(alphaValue)); }
        if (lightness == 100) { return new CssColor(255, 255, 255, SrgbChannel(alphaValue)); }

        var fy = (lightness + 16) / 116;
        var fx = fy + a / 500;
        var fz = fy - b / 200;
        var x = 0.96422 * LabInverse(fx);
        var y = LabInverse(fy);
        var z = 0.82521 * LabInverse(fz);
        if (XyzD50ToSrgb(x, y, z) is not { } converted) { return null; }

        return new CssColor(SrgbChannel(converted.Red), SrgbChannel(converted.Green), SrgbChannel(converted.Blue),
            SrgbChannel(alphaValue));
    }

    private static double LabInverse(double value)
    {
        const double epsilon = 216d / 24389;
        const double kappa = 24389d / 27;
        var cubed = value * value * value;
        return cubed > epsilon ? cubed : (116 * value - 16) / kappa;
    }

    private static (double Red, double Green, double Blue) HueChannels(double hue, double chroma)
    {
        var sector = hue / 60;
        var second = chroma * (1 - Math.Abs(sector % 2 - 1));
        return sector switch
        {
            < 1 => (chroma, second, 0d),
            < 2 => (second, chroma, 0d),
            < 3 => (0d, chroma, second),
            < 4 => (0d, second, chroma),
            < 5 => (second, 0d, chroma),
            _ => (chroma, 0d, second)
        };
    }

    private static double? Hue(CssToken token, bool allowNone)
    {
        if (allowNone && IsNone(token)) { return 0; }
        if (token.Kind is not (CssTokenKind.Number or CssTokenKind.Dimension) || Number(token) is not { } number) { return null; }
        var unit = token.Kind == CssTokenKind.Number ? "deg" : CssText.Lower(token.Unit);
        var (period, degrees) = unit switch
        {
            "deg" => (360d, 1d),
            "grad" => (400d, 0.9d),
            "rad" => (2 * Math.PI, 180 / Math.PI),
            "turn" => (1d, 360d),
            _ => (0d, 0d)
        };
        if (period == 0) { return null; }
        var hue = number % period * degrees;
        if (hue < 0) { hue += 360; }
        return hue >= 360 ? 0 : hue;
    }

    private static double? ColorComponent(CssToken token, bool allowNone) => allowNone && IsNone(token)
        ? 0 : token.Kind is CssTokenKind.Number or CssTokenKind.Percentage ? Number(token) : null;

    private static byte SrgbChannel(double value) =>
        (byte)Math.Round(Math.Clamp(value * 255, 0, 255), MidpointRounding.AwayFromZero);

    private static bool IsNone(CssToken token) => token.Kind == CssTokenKind.Ident && CssText.Lower(token.Value) == "none";

    private static List<List<CssToken>> Components(List<CssToken> tokens)
    {
        var result = new List<List<CssToken>>();
        var current = new List<CssToken>();
        var stack = new Stack<CssTokenKind>();
        foreach (var token in tokens)
        {
            current.Add(token);
            if (CssText.Opens(token.Kind)) { stack.Push(CssText.Closing(token.Kind)); }
            else if (stack.TryPeek(out var close) && token.Kind == close) { stack.Pop(); }
            if (stack.Count == 0) { result.Add(current); current = []; }
        }
        if (current.Count > 0) { result.Add(current); }
        return result;
    }

    internal static CssColor? NamedColor(string name) => Colors.GetValueOrDefault(name);

    private static readonly Dictionary<string, CssColor> Colors = new(StringComparer.Ordinal)
    {
        ["aliceblue"] = new(240, 248, 255),
        ["antiquewhite"] = new(250, 235, 215),
        ["aquamarine"] = new(127, 255, 212),
        ["azure"] = new(240, 255, 255),
        ["beige"] = new(245, 245, 220),
        ["bisque"] = new(255, 228, 196),
        ["blanchedalmond"] = new(255, 235, 205),
        ["blueviolet"] = new(138, 43, 226),
        ["brown"] = new(165, 42, 42),
        ["burlywood"] = new(222, 184, 135),
        ["cadetblue"] = new(95, 158, 160),
        ["chartreuse"] = new(127, 255, 0),
        ["chocolate"] = new(210, 105, 30),
        ["coral"] = new(255, 127, 80),
        ["cornflowerblue"] = new(100, 149, 237),
        ["cornsilk"] = new(255, 248, 220),
        ["crimson"] = new(220, 20, 60),
        ["cyan"] = new(0, 255, 255),
        ["darkblue"] = new(0, 0, 139),
        ["darkcyan"] = new(0, 139, 139),
        ["darkgoldenrod"] = new(184, 134, 11),
        ["darkgray"] = new(169, 169, 169),
        ["darkgreen"] = new(0, 100, 0),
        ["darkgrey"] = new(169, 169, 169),
        ["darkkhaki"] = new(189, 183, 107),
        ["darkmagenta"] = new(139, 0, 139),
        ["darkolivegreen"] = new(85, 107, 47),
        ["darkorange"] = new(255, 140, 0),
        ["darkorchid"] = new(153, 50, 204),
        ["darkred"] = new(139, 0, 0),
        ["darksalmon"] = new(233, 150, 122),
        ["darkseagreen"] = new(143, 188, 143),
        ["darkslateblue"] = new(72, 61, 139),
        ["darkslategray"] = new(47, 79, 79),
        ["darkslategrey"] = new(47, 79, 79),
        ["darkturquoise"] = new(0, 206, 209),
        ["darkviolet"] = new(148, 0, 211),
        ["deeppink"] = new(255, 20, 147),
        ["deepskyblue"] = new(0, 191, 255),
        ["dimgray"] = new(105, 105, 105),
        ["dimgrey"] = new(105, 105, 105),
        ["dodgerblue"] = new(30, 144, 255),
        ["firebrick"] = new(178, 34, 34),
        ["floralwhite"] = new(255, 250, 240),
        ["forestgreen"] = new(34, 139, 34),
        ["gainsboro"] = new(220, 220, 220),
        ["ghostwhite"] = new(248, 248, 255),
        ["gold"] = new(255, 215, 0),
        ["goldenrod"] = new(218, 165, 32),
        ["greenyellow"] = new(173, 255, 47),
        ["grey"] = new(128, 128, 128),
        ["honeydew"] = new(240, 255, 240),
        ["hotpink"] = new(255, 105, 180),
        ["indianred"] = new(205, 92, 92),
        ["indigo"] = new(75, 0, 130),
        ["ivory"] = new(255, 255, 240),
        ["khaki"] = new(240, 230, 140),
        ["lavender"] = new(230, 230, 250),
        ["lavenderblush"] = new(255, 240, 245),
        ["lawngreen"] = new(124, 252, 0),
        ["lemonchiffon"] = new(255, 250, 205),
        ["lightblue"] = new(173, 216, 230),
        ["lightcoral"] = new(240, 128, 128),
        ["lightcyan"] = new(224, 255, 255),
        ["lightgoldenrodyellow"] = new(250, 250, 210),
        ["lightgray"] = new(211, 211, 211),
        ["lightgreen"] = new(144, 238, 144),
        ["lightgrey"] = new(211, 211, 211),
        ["lightpink"] = new(255, 182, 193),
        ["lightsalmon"] = new(255, 160, 122),
        ["lightseagreen"] = new(32, 178, 170),
        ["lightskyblue"] = new(135, 206, 250),
        ["lightslategray"] = new(119, 136, 153),
        ["lightslategrey"] = new(119, 136, 153),
        ["lightsteelblue"] = new(176, 196, 222),
        ["lightyellow"] = new(255, 255, 224),
        ["limegreen"] = new(50, 205, 50),
        ["linen"] = new(250, 240, 230),
        ["magenta"] = new(255, 0, 255),
        ["mediumaquamarine"] = new(102, 205, 170),
        ["mediumblue"] = new(0, 0, 205),
        ["mediumorchid"] = new(186, 85, 211),
        ["mediumpurple"] = new(147, 112, 219),
        ["mediumseagreen"] = new(60, 179, 113),
        ["mediumslateblue"] = new(123, 104, 238),
        ["mediumspringgreen"] = new(0, 250, 154),
        ["mediumturquoise"] = new(72, 209, 204),
        ["mediumvioletred"] = new(199, 21, 133),
        ["midnightblue"] = new(25, 25, 112),
        ["mintcream"] = new(245, 255, 250),
        ["mistyrose"] = new(255, 228, 225),
        ["moccasin"] = new(255, 228, 181),
        ["navajowhite"] = new(255, 222, 173),
        ["oldlace"] = new(253, 245, 230),
        ["olivedrab"] = new(107, 142, 35),
        ["orangered"] = new(255, 69, 0),
        ["orchid"] = new(218, 112, 214),
        ["palegoldenrod"] = new(238, 232, 170),
        ["palegreen"] = new(152, 251, 152),
        ["paleturquoise"] = new(175, 238, 238),
        ["palevioletred"] = new(219, 112, 147),
        ["papayawhip"] = new(255, 239, 213),
        ["peachpuff"] = new(255, 218, 185),
        ["peru"] = new(205, 133, 63),
        ["pink"] = new(255, 192, 203),
        ["plum"] = new(221, 160, 221),
        ["powderblue"] = new(176, 224, 230),
        ["rosybrown"] = new(188, 143, 143),
        ["royalblue"] = new(65, 105, 225),
        ["saddlebrown"] = new(139, 69, 19),
        ["salmon"] = new(250, 128, 114),
        ["sandybrown"] = new(244, 164, 96),
        ["seagreen"] = new(46, 139, 87),
        ["seashell"] = new(255, 245, 238),
        ["sienna"] = new(160, 82, 45),
        ["skyblue"] = new(135, 206, 235),
        ["slateblue"] = new(106, 90, 205),
        ["slategray"] = new(112, 128, 144),
        ["slategrey"] = new(112, 128, 144),
        ["snow"] = new(255, 250, 250),
        ["springgreen"] = new(0, 255, 127),
        ["steelblue"] = new(70, 130, 180),
        ["tan"] = new(210, 180, 140),
        ["thistle"] = new(216, 191, 216),
        ["tomato"] = new(255, 99, 71),
        ["turquoise"] = new(64, 224, 208),
        ["violet"] = new(238, 130, 238),
        ["wheat"] = new(245, 222, 179),
        ["whitesmoke"] = new(245, 245, 245),
        ["yellowgreen"] = new(154, 205, 50),
        ["black"] = new(0, 0, 0),
        ["silver"] = new(192, 192, 192),
        ["gray"] = new(128, 128, 128),
        ["white"] = new(255, 255, 255),
        ["maroon"] = new(128, 0, 0),
        ["red"] = new(255, 0, 0),
        ["purple"] = new(128, 0, 128),
        ["fuchsia"] = new(255, 0, 255),
        ["green"] = new(0, 128, 0),
        ["lime"] = new(0, 255, 0),
        ["olive"] = new(128, 128, 0),
        ["yellow"] = new(255, 255, 0),
        ["navy"] = new(0, 0, 128),
        ["blue"] = new(0, 0, 255),
        ["teal"] = new(0, 128, 128),
        ["aqua"] = new(0, 255, 255),
        ["orange"] = new(255, 165, 0),
        ["rebeccapurple"] = new(102, 51, 153),
        ["transparent"] = new(0, 0, 0, 0)
    };
}
