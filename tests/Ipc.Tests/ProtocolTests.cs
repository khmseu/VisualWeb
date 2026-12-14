using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using VisualWeb.Ipc.Contracts;
using VisualWeb.Ipc.Transport;
using Xunit;

namespace VisualWeb.Ipc.Tests;

public sealed class ProtocolTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(1e9 + 1)]
    public void InvalidScrollRequestOffsetsFail(double offset) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { ScrollY = offset }, 0));

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(1e9 + 1)]
    public void InvalidHorizontalScrollRequestOffsetsFail(double offset) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { ScrollX = offset }, 0));

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(10_000_001)]
    public void InvalidFrameScrollExtentsFail(double height) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        {
            Kind = "frame",
            Id = 1,
            Width = 1,
            Height = 1,
            Scale = 1,
            LinkTargets = [],
            Forms = [],
            FormControls = [],
            TextTargets = [],
            FragmentTargets = [],
            PixelWidth = 1,
            PixelHeight = 1,
            Stride = 4,
            Title = "",
            Status = "",
            ScrollHeight = height,
            ScrollWidth = 1,
            DocumentBaseUrl = "https://example.com/"
        }, 4));

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(10_000_001)]
    public void InvalidFrameScrollWidthsFail(double width) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        {
            Kind = "frame",
            Id = 1,
            Width = 1,
            Height = 1,
            Scale = 1,
            LinkTargets = [],
            Forms = [],
            FormControls = [],
            TextTargets = [],
            FragmentTargets = [],
            PixelWidth = 1,
            PixelHeight = 1,
            Stride = 4,
            Title = "",
            Status = "",
            ScrollHeight = 1,
            ScrollWidth = width,
            DocumentBaseUrl = "https://example.com/"
        }, 4));

    [Fact]
    public void ScrollFieldsRoundTripAndRemainScopedToTheirMessageKinds()
    {
        Assert.Equal(57, RendererProtocol.Version);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 52 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 50 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 47 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 47 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 43 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 43 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 41 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 41 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 40 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 40 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 38 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 38 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 35 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 35 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 34 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 34 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 33 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 33 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 32 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 32 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 31 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 31 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 30 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 30 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 29 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 29 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 28 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 28 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 23 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 23 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 24 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 24 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 25 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 25 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 26 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 26 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 27 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 27 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 22 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 22 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 21 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 21 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 20 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 20 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 19 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Version = 19 }, 0));
        RendererProtocol.Validate(Request with { ScrollY = 1e9 }, 0);
        RendererProtocol.Validate(Request with { ScrollX = 1e9 }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { ScrollHeight = 1 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { ScrollWidth = 1 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        {
            Kind = "frame",
            Id = 1,
            Width = 2,
            Height = 1,
            Scale = 1,
            LinkTargets = [],
            Forms = [],
            FormControls = [],
            TextTargets = [],
            FragmentTargets = [],
            PixelWidth = 2,
            PixelHeight = 1,
            Stride = 8,
            Title = "",
            Status = "",
            ScrollHeight = 1,
            ScrollWidth = 1,
            DocumentBaseUrl = "https://example.com/"
        }, 8));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", ScrollY = 1 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", ScrollX = 1 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", ScrollHeight = 1 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", ScrollWidth = 1 }, 0));
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static RendererMessage LinkFrame => new()
    {
        Kind = "frame",
        Id = 1,
        Width = 2,
        Height = 2,
        Scale = 1,
        PixelWidth = 2,
        PixelHeight = 2,
        Stride = 8,
        Title = "",
        Status = "",
        DocumentBaseUrl = "https://example.com/",
        ScrollHeight = 2,
        ScrollWidth = 2,
        LinkTargets = [new PageLinkTarget(0, 0, 2, 2, "https://example.com/path#part") { TabIndex = 2, FocusTargetId = 1 }],
        Forms = [],
        FormControls = [],
        TextTargets = [],
        FragmentTargets = []
    };
    private static RendererMessage FormFrame => LinkFrame with
    {
        Forms = [new("https://example.com/search?old#frag", null), new("", "Unsupported form method: post.")],
        FormControls =
        [
            new(0, "text", "q", "café", "", null, false, false, true, 2, 10, 0, new(0, 0, 2, 1), false, null, null, null, false) { FocusTargetId = 2, ControlId = 1 },
            new(0, "hidden", "h", "v", "", null, false, false, false, -1, -1, 0, null, false, null, null, null, false) { ControlId = 2 },
            new(0, "submit", "go", "", "Submit", null, false, false, false, -1, -1, 1, new(0, 1, 2, 1), false, null, null, null, false) { FocusTargetId = 3, ControlId = 3 },
            new(1, "button", "", "", "", null, true, false, false, -1, -1, 1, null, false, null, null, null, false) { ControlId = 4 },
            new(-1, "search", "", "", "", null, false, true, false, -1, -1, 1, null, false, null, null, null, false) { ControlId = 5 }
        ]
    };

    [Theory]
    [InlineData("first@example.com, second@example.org", true, true)]
    [InlineData("first@example.com,,second@example.org", true, false)]
    [InlineData("first@example.com,", true, false)]
    [InlineData("first@\nexample.com", true, false)]
    [InlineData("first@example.com,second@example.org", false, false)]
    [InlineData("", true, true)]
    public void EmailAddressListValidationMatchesMultipleMode(string value, bool multiple, bool valid)
    {
        Assert.Equal(valid, FormEmail.IsValid(value, multiple));
    }

    [Fact]
    public void AssociatedLabelMetadataIsRequiredAndValidatedOnTheWire()
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(FormFrame.FormControls![0]))!.AsObject();
        Assert.True(json.ContainsKey(nameof(PageFormControl.LabelRects)));
        json.Remove(nameof(PageFormControl.LabelRects));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(json.ToJsonString()));

        var frame = FormFrame with
        {
            FormControls = [FormFrame.FormControls[0] with { LabelRects = [new(0, 0, 1, 1)] }]
        };
        RendererProtocol.Validate(frame, 16);
        var roundTrip = JsonSerializer.Deserialize<RendererMessage>(JsonSerializer.Serialize(frame))!;
        RendererProtocol.Validate(roundTrip, 16);
        Assert.Equal(new PageLinkRect(0, 0, 1, 1), Assert.Single(roundTrip.FormControls![0].LabelRects));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        {
            FormControls = [frame.FormControls![0] with { LabelRects = [new(1, 1, 2, 2)] }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        {
            FormControls = [frame.FormControls![0] with
            {
                LabelRects = Enumerable.Repeat(new PageLinkRect(0, 0, 1, 1), RendererProtocol.MaxFormLabelRectsPerControl + 1).ToArray()
            }]
        }, 16));
    }

    [Fact]
    public void PlaceholderMetadataIsRequiredOnTheWire()
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(FormFrame.FormControls![0]))!.AsObject();
        Assert.True(json.ContainsKey(nameof(PageFormControl.Placeholder)));
        json.Remove(nameof(PageFormControl.Placeholder));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(json.ToJsonString()));
    }

    [Fact]
    public void DirnameMetadataIsRequiredOnTheWire()
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(FormFrame.FormControls![0]))!.AsObject();
        Assert.True(json.ContainsKey("Dirname"));
        json.Remove("Dirname");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(json.ToJsonString()));
    }

    [Theory]
    [InlineData("text")]
    [InlineData("search")]
    [InlineData("email")]
    [InlineData("tel")]
    [InlineData("url")]
    [InlineData("password")]
    [InlineData("textarea")]
    public void DirnameMetadataRoundTripsAndHonorsExactLimits(string kind)
    {
        var name = new string('d', RendererProtocol.MaxTextCharacters);
        var frame = FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = kind, Dirname = name }]
        };
        RendererProtocol.Validate(frame, 16);
        var roundTrip = JsonSerializer.Deserialize<RendererMessage>(JsonSerializer.Serialize(frame))!;
        RendererProtocol.Validate(roundTrip, 16);
        Assert.Equal(name, Assert.Single(roundTrip.FormControls!).Dirname);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        {
            FormControls = [frame.FormControls![0] with { Dirname = name + "d" }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        {
            FormControls = [frame.FormControls![0] with { Dirname = "" }]
        }, 16));
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("checkbox")]
    [InlineData("radio")]
    [InlineData("submit")]
    [InlineData("reset")]
    [InlineData("button")]
    [InlineData("inert")]
    [InlineData("color")]
    [InlineData("number")]
    [InlineData("range")]
    [InlineData("date")]
    [InlineData("time")]
    [InlineData("datetime-local")]
    [InlineData("month")]
    [InlineData("week")]
    [InlineData("select")]
    public void DirnameMetadataRejectsUnsupportedControlKinds(string kind)
    {
        var numeric = kind is "number" or "range" or "date" or "time" or "datetime-local" or "month" or "week";
        var control = FormFrame.FormControls![1] with
        {
            Kind = kind,
            Dirname = "d",
            Value = kind == "color" ? "#000000" : kind == "range" ? "0" : "",
            Step = numeric ? 1 : null,
            Minimum = kind == "range" ? 0 : null,
            Maximum = kind == "range" ? 100 : null
        };
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateForms(FormFrame.Forms, [control], 1, 2, 2));
        RendererProtocol.ValidateForms(FormFrame.Forms, [control with { Dirname = null }], 1, 2, 2);
    }

    [Fact]
    public void DirnameMetadataCountsTowardAggregateBudget()
    {
        var control = FormFrame.FormControls![0] with
        {
            Rect = null,
            Dirname = new string('d', RendererProtocol.MaxTextCharacters)
        };
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateForms(FormFrame.Forms,
            Enumerable.Range(1, 128).Select(id => control with { ControlId = id }).ToArray(), 1, 2, 2));
        RendererProtocol.ValidateForms(FormFrame.Forms,
            Enumerable.Range(1, 128).Select(id => control with { Dirname = null, ControlId = id }).ToArray(), 1, 2, 2);
    }

    [Fact]
    public void MultipleEmailMetadataIsRequiredOnTheWire()
    {
        var json = JsonNode.Parse(JsonSerializer.Serialize(FormFrame.FormControls![0]))!.AsObject();
        Assert.True(json.ContainsKey(nameof(PageFormControl.Multiple)));
        json.Remove(nameof(PageFormControl.Multiple));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(json.ToJsonString()));
    }

    [Fact]
    public void FormMetadataIsRequiredOnFramesOnlyAndRoundTrips()
    {
        RendererProtocol.Validate(FormFrame, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "url", Pattern = "https://.*", Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "email", Pattern = ".+", Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Placeholder = "Search here", Rect = null, FocusTargetId = 0 }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "checkbox", Placeholder = "ignored", Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Placeholder = "multi\nline", Rect = null }]
        }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with
            {
                Kind = "email", Value = "first@example.com,second@example.org", Multiple = true,
                MinLength = -1, MaxLength = -1, Pattern = null, Rect = null, FocusTargetId = 0
            }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "text", Multiple = true, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "email", Multiple = true, Value = " first@example.com", Rect = null }]
        }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "checkbox", Checked = true, MinLength = -1, MaxLength = -1, Required = false, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "radio", Checked = true, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Minimum = -1, Maximum = 10, Step = 0.1, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "date", Value = "2024-02-29", Step = 1, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "time", Value = "23:59:59.999", Step = 60_000, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "month", Value = "2024-02", Step = 1, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "week", Value = "2020-W53", Step = 1, MinLength = -1, MaxLength = -1, Required = true, Rect = null, FocusTargetId = 0 }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "week", Value = "2021-W53", MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "month", Value = "2024-13", MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "time", Value = "24:00", MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "date", Value = "2023-02-29", MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "date", Value = "2024-02-29", MinLength = -1, MaxLength = 10, Rect = null }]
        }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "range", Value = "5", Minimum = 0, Maximum = 100, Step = 1, MinLength = -1, MaxLength = -1, Required = false, Rect = null, FocusTargetId = 0 }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "range", Minimum = 10, Maximum = 1, Step = 1, MinLength = -1, MaxLength = -1, Required = false, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "range", Value = "6", Minimum = 0, Maximum = 10, Step = 4, MinLength = -1, MaxLength = -1, Required = false, Rect = null }]
        }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Minimum = 10, Maximum = -1, Step = 1, MinLength = -1, MaxLength = -1, Rect = null, FocusTargetId = 0 }]
        }, 16);
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "password", Pattern = "[a-z]+", Rect = null, FocusTargetId = 0 }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "text", Minimum = 0, MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Step = 0, MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Step = null, StepAny = true, MinLength = -1, MaxLength = -1, Rect = null, FocusTargetId = 0 }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "text", StepAny = true, MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Step = null, StepAny = false, MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "number", Minimum = double.PositiveInfinity, Step = 1, MinLength = -1, MaxLength = -1, Rect = null }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![0] with { Kind = "text", Checked = true }]
        }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with { TextTargets = null }, 16));
        RendererProtocol.Validate(FormFrame with
        {
            FormControls = [FormFrame.FormControls![3] with { Label = "Search", Rect = new(0, 1, 2, 1) }]
        }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with { Forms = null }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with { FormControls = null }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Forms = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { FormControls = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { TextTargets = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Forms = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", TextTargets = [] }, 0));
        var json = JsonSerializer.Serialize(FormFrame);
        var parsed = JsonSerializer.Deserialize<RendererMessage>(json)!;
        Assert.Equal(FormFrame.FormControls!.Select(control => control with { Options = Array.Empty<PageFormOption>(), LabelRects = Array.Empty<PageLinkRect>() }),
            parsed.FormControls!.Select(control => control with { Options = Array.Empty<PageFormOption>(), LabelRects = Array.Empty<PageLinkRect>() }));
        Assert.Equal(FormFrame.FormControls!.SelectMany(control => control.Options),
            parsed.FormControls!.SelectMany(control => control.Options));
        Assert.Equal(FormFrame.Forms!, parsed.Forms!);
        Assert.Equal(FormFrame.TextTargets!, parsed.TextTargets!);
        var controlJson = JsonSerializer.Serialize(FormFrame.FormControls![0]);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace("\"MinLength\":2,", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace("\"Pattern\":null,", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace("\"Step\":null,", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace("\"StepAny\":false", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"FormNoValidate\":false", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"FormAction\":null,\"FormActionError\":null", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"TextareaWrapColumns\":0,\"TextareaWrapHard\":false", "", StringComparison.Ordinal)));
    }

    public static TheoryData<int> InvalidFormCases() => new(Enumerable.Range(0, 36));

    [Fact]
    public void FormTargetFieldsAreRequiredOnTheWire()
    {
        var formJson = JsonSerializer.Serialize(FormFrame.Forms![0]);
        Assert.Contains("\"OpenInNewTab\":false", formJson, StringComparison.Ordinal);
        Assert.Contains("\"TargetName\":null", formJson, StringComparison.Ordinal);
        Assert.Contains("\"TargetError\":null", formJson, StringComparison.Ordinal);
        Assert.Contains("\"NoValidate\":false", formJson, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageForm>(
            formJson.Replace("\"OpenInNewTab\":false,", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageForm>(
            formJson.Replace(",\"TargetName\":null", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageForm>(
            formJson.Replace(",\"TargetError\":null", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageForm>(
            formJson.Replace(",\"NoValidate\":false", "", StringComparison.Ordinal)));
        var controlJson = JsonSerializer.Serialize(FormFrame.FormControls![0]);
        Assert.Contains("\"FormTargetOpenInNewTab\":null", controlJson, StringComparison.Ordinal);
        Assert.Contains("\"FormTargetName\":null", controlJson, StringComparison.Ordinal);
        Assert.Contains("\"FormTargetError\":null", controlJson, StringComparison.Ordinal);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"FormTargetOpenInNewTab\":null", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"FormTargetName\":null", "", StringComparison.Ordinal)));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            controlJson.Replace(",\"FormTargetError\":null", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void FormTargetMetadataRoundTripsAndRejectsInvalidCombinations()
    {
        var frame = FormFrame with
        {
            Forms =
            [
                new("https://example.com/search", null) { OpenInNewTab = true, NoValidate = true },
                new("https://example.com/search", null) { TargetName = "named" }
            ],
            FormControls = [FormFrame.FormControls![2] with { Form = 0, FormTargetOpenInNewTab = true }]
        };
        RendererProtocol.Validate(frame, 16);
        RendererProtocol.Validate(frame with
        { FormControls = [FormFrame.FormControls![2] with { Form = 0, FormTargetOpenInNewTab = false }] }, 16);
        RendererProtocol.Validate(frame with
        { FormControls = [FormFrame.FormControls![2] with { Form = 0, FormTargetName = "named" }] }, 16);
        var parsed = JsonSerializer.Deserialize<RendererMessage>(JsonSerializer.Serialize(frame))!;
        Assert.Equal(frame.Forms, parsed.Forms);
        Assert.Equal(frame.FormControls.Select(control => (control.FormTargetOpenInNewTab, control.FormTargetName, control.FormTargetError)),
            parsed.FormControls!.Select(control => (control.FormTargetOpenInNewTab, control.FormTargetName, control.FormTargetError)));

        foreach (var form in new[]
        {
            frame.Forms[0] with { TargetError = "" },
            frame.Forms[0] with { TargetName = "name", OpenInNewTab = true },
            frame.Forms[0] with { TargetName = "name", TargetError = "error" },
            frame.Forms[1] with { TargetError = new string('x', RendererProtocol.MaxTextCharacters + 1) },
        })
        {
            Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with { Forms = [form] }, 16));
        }
        foreach (var control in new[]
        {
            frame.FormControls[0] with { FormTargetName = "name", FormTargetOpenInNewTab = false },
            frame.FormControls[0] with { FormTargetError = "error" },
            FormFrame.FormControls![2] with { Form = 0, FormTargetError = "" },
            FormFrame.FormControls![2] with { Form = 0, FormTargetError = new string('x', RendererProtocol.MaxTextCharacters + 1) },
            FormFrame.FormControls![2] with { Form = 0, FormTargetName = "name", FormTargetError = "error" },
            FormFrame.FormControls![0] with { FormTargetOpenInNewTab = false },
            FormFrame.FormControls![0] with { FormTargetError = "error" },
        })
        {
            Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with { FormControls = [control] }, 16));
        }
        RendererProtocol.Validate(frame with
        {
            Forms = [frame.Forms[1] with { TargetError = new string('x', RendererProtocol.MaxTextCharacters) }],
            FormControls = [FormFrame.FormControls![2] with { Form = 0, FormTargetError = new string('x', RendererProtocol.MaxTextCharacters) }]
        }, 16);
    }

    [Theory]
    [InlineData("0001-01-01", true)]
    [InlineData("2000-02-29", true)]
    [InlineData("1900-02-28", true)]
    [InlineData("1900-02-29", false)]
    [InlineData("2024-13-01", false)]
    [InlineData("2024-04-31", false)]
    [InlineData("0000-01-01", false)]
    [InlineData("2024-2-01", false)]
    [InlineData("10000-01-01", false)]
    public void DateValueValidationUsesStrictBoundedIsoGregorianSyntax(string value, bool expected) =>
        Assert.Equal(expected, FormDate.IsValid(value));

    [Theory]
    [InlineData("00:00", true)]
    [InlineData("23:59", true)]
    [InlineData("09:30:00", true)]
    [InlineData("23:59:59.999", true)]
    [InlineData("12:00:00.0", true)]
    [InlineData("24:00", false)]
    [InlineData("12:60", false)]
    [InlineData("12:30:60", false)]
    [InlineData("12:30:00.0000", false)]
    [InlineData("9:30", false)]
    [InlineData("12:3", false)]
    [InlineData("12:30Z", false)]
    [InlineData("", false)]
    public void TimeValueValidationUsesStrictBoundedHtmlSyntax(string value, bool expected) =>
        Assert.Equal(expected, FormTime.IsValid(value));

    [Theory]
    [InlineData("0001-01", true)]
    [InlineData("2024-02", true)]
    [InlineData("10000-12", true)]
    [InlineData("00001-01", true)]
    [InlineData("0000-01", false)]
    [InlineData("2024-00", false)]
    [InlineData("2024-13", false)]
    [InlineData("2024-2", false)]
    [InlineData("2024-02-01", false)]
    [InlineData("24-02", false)]
    public void MonthValueValidationUsesStrictHtmlSyntax(string value, bool expected) =>
        Assert.Equal(expected, FormMonth.IsValid(value));

    [Theory]
    [InlineData("0001-W01", true)]
    [InlineData("2020-W53", true)]
    [InlineData("2015-W53", true)]
    [InlineData("2004-W53", true)]
    [InlineData("2021-W52", true)]
    [InlineData("99999999999999999999-W01", true)]
    [InlineData("2021-W53", false)]
    [InlineData("2014-W53", false)]
    [InlineData("2200-W53", false)]
    [InlineData("2020-W00", false)]
    [InlineData("2020-W54", false)]
    [InlineData("2020-w01", false)]
    [InlineData("2020-W1", false)]
    [InlineData("2020-W01x", false)]
    [InlineData("0000-W01", false)]
    public void WeekValueValidationUsesStrictIsoWeekSyntax(string value, bool expected) =>
        Assert.Equal(expected, FormWeek.IsValid(value));

    [Theory]
    [MemberData(nameof(InvalidFormCases))]
    public void InvalidFormMetadataFails(int index)
    {
        var form = FormFrame.Forms![0];
        var control = FormFrame.FormControls![0];
        var frame = index switch
        {
            0 => FormFrame with { Forms = [form with { Action = "../relative" }] },
            1 => FormFrame with { Forms = [form with { Action = "javascript:alert(1)" }] },
            2 => FormFrame with { Forms = [form with { Action = "ftp://example.com/" }] },
            3 => FormFrame with { Forms = [form with { Action = "" }] },
            4 => FormFrame with { Forms = [form with { Action = "https://example.com/", Error = "" }] },
            5 => FormFrame with { Forms = [form with { Error = new string('e', 8193), Action = "" }] },
            6 => FormFrame with { Forms = Enumerable.Repeat(form, 257).ToArray() },
            7 => FormFrame with { FormControls = Enumerable.Repeat(control with { Rect = null }, 1025).ToArray() },
            8 => FormFrame with { FormControls = [control with { Form = 2 }] },
            9 => FormFrame with { FormControls = [control with { Form = -2 }] },
            10 => FormFrame with { FormControls = [control with { Kind = "select" }] },
            11 => FormFrame with { FormControls = [control with { Name = new string('n', 8193) }] },
            12 => FormFrame with { FormControls = [control with { Value = new string('v', 8193) }] },
            13 => FormFrame with { FormControls = [control with { Label = "x" }] },
            14 => FormFrame with { FormControls = [control with { MaxLength = -2 }] },
            15 => FormFrame with { FormControls = [control with { BeforeLink = 2 }] },
            16 => FormFrame with { FormControls = [control with { Rect = new(0, 0, 3, 1) }] },
            17 => FormFrame with { FormControls = [FormFrame.FormControls[1] with { Rect = new(0, 0, 1, 1) }] },
            18 => FormFrame with { FormControls = [control with { BeforeLink = 1 }, control with { BeforeLink = 0 }] },
            19 => FormFrame with { FormControls = [control with { Name = null! }] },
            20 => FormFrame with { FormControls = [null!] },
            21 => FormFrame with { FormControls = [control with { MinLength = -2 }] },
            22 => FormFrame with { FormControls = [control with { MinLength = RendererProtocol.MaxTextCharacters + 1 }] },
            23 => FormFrame with { FormControls = [FormFrame.FormControls[1] with { MinLength = 1 }] },
            24 => FormFrame with { FormControls = [control with { Pattern = "[" }] },
            25 => FormFrame with { FormControls = [control with { Pattern = new string('a', FormPattern.MaxCharacters + 1) }] },
            26 => FormFrame with { FormControls = [FormFrame.FormControls[1] with { Pattern = "a" }] },
            27 => FormFrame with { FormControls = Enumerable.Repeat(control with { Pattern = "a", Rect = null }, RendererProtocol.MaxFormPatterns + 1).ToArray() },
            28 => FormFrame with { FormControls = [control with { Kind = "select", Value = "", ReadOnly = true, MinLength = -1, MaxLength = -1 }] },
            _ => FormFrame with { FormControls = [FormFrame.FormControls[1] with { Required = true }] },
        };
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame, 16));
    }

    [Fact]
    public void SelectOptionsAreRequiredBoundedAndConsistentWithSelectedValue()
    {
        var select = FormFrame.FormControls![0] with
        {
            Kind = "select",
            Value = "slow",
            MinLength = -1,
            MaxLength = -1,
            Required = true,
            Options = [new("fast", "Fast", false, false), new("slow", "Slow", false, true)],
            Rect = null,
            FocusTargetId = 0
        };
        RendererProtocol.Validate(FormFrame with { FormControls = [select] }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = [select with { Value = "fast" }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = [select with { Options = [select.Options[0] with { Selected = true }, select.Options[1]] }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = [FormFrame.FormControls[0] with { Options = [new("x", "x", false, false)] }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        {
            FormControls = [select with { Options = Enumerable.Repeat(new PageFormOption("x", "x", false, false),
            RendererProtocol.MaxSelectOptions + 1).ToArray(), Value = "" }]
        }, 16));

        var json = JsonSerializer.Serialize(select);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(
            json.Replace(",\"Options\":" + JsonSerializer.Serialize(select.Options), "", StringComparison.Ordinal)));
    }

    [Fact]
    public void TextTargetsAreBoundedAndViewportContained()
    {
        RendererProtocol.ValidateTextTargets([new("word", new(0, 0, 2, 2))], 2, 2);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateTextTargets(null, 2, 2));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateTextTargets([new("", new(0, 0, 1, 1))], 2, 2));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateTextTargets([new("word", new(double.NaN, 0, 1, 1))], 2, 2));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateTextTargets([new("word", new(0, 0, 3, 1))], 2, 2));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateTextTargets(
            Enumerable.Repeat(new PageTextTarget("x", new(0, 0, 1, 1)), RendererProtocol.MaxTextTargets + 1).ToArray(), 2, 2));
    }
    [Fact]
    public void ExactFormCountsAndStringLimitsAreAccepted()
    {
        var form = FormFrame.Forms![0];
        var control = FormFrame.FormControls![0] with
        { Rect = null, FocusTargetId = 0, Name = new string('n', 8192), Value = "" };
        RendererProtocol.Validate(FormFrame with { Forms = Enumerable.Repeat(form, 256).ToArray() }, 16);
        RendererProtocol.Validate(FormFrame with { FormControls = Enumerable.Range(1, 100).Select(id => control with { ControlId = id }).ToArray() }, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = Enumerable.Range(1, 70).Select(id => control with { ControlId = id, Value = new string('v', 8192) }).ToArray() }, 16));
        RendererProtocol.Validate(FormFrame with
        { FormControls = Enumerable.Range(1, 1024).Select(id => FormFrame.FormControls[1] with { Name = "", ControlId = id }).ToArray() }, 16);
    }

    [Theory]
    [InlineData("\"Action\":\"https://example.com/\",\"Error\":null,\"Method\":\"post\"")]
    [InlineData("\"Error\":null")]
    public async Task FormObjectsRejectUnknownAndMissingFields(string fields)
    {
        var json = JsonSerializer.Serialize(FormFrame);
        var start = json.IndexOf("\"Forms\":", StringComparison.Ordinal);
        var end = json.IndexOf("\"FormControls\":", StringComparison.Ordinal);
        json = json[..start] + "\"Forms\":[{" + fields + "}]," + json[end..];
        using var wire = Wire(json, new byte[16]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(wire, Stream.Null).ReadAsync(Cancellation));
    }

    [Fact]
    public void LinkedStylesheetsAreRequiredOnRenderRequestsOnly()
    {
        RendererProtocol.Validate(Request, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = null }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", Stylesheets = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with { Stylesheets = [] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(
            new() { Kind = "error", Id = 1, Error = "x", Stylesheets = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Version = 5 }, 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.css")]
    [InlineData("HTTPS://EXAMPLE.COM/a.css")]
    [InlineData("https://example.com/a b.css")]
    public void LinkedStylesheetUrlsMustBeSerializedAbsoluteUrls(string url) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = [new(url, "")] }, 0));

    [Theory]
    [InlineData("")]
    [InlineData("relative.css")]
    [InlineData("HTTPS://EXAMPLE.COM/base.css")]
    public void StylesheetBaseUrlMustBeSerializedAbsoluteUrl(string baseUrl) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with
        { Stylesheets = [new("https://example.com/a.css", "") { BaseUrl = baseUrl }] }, 0));

    [Fact]
    public void LinkedStylesheetCountCharacterUrlAndUtf8WireLimitsAreExact()
    {
        Assert.Equal(32, RendererProtocol.MaxStylesheets);
        Assert.Equal(256 * 1024, RendererProtocol.MaxStylesheetCharacters);
        Assert.Equal(1024 * 1024, RendererProtocol.MaxStylesheetBytes);
        static PageStylesheet Sheet(int index, string css = "") => new($"https://example.com/{index}.css", css);
        RendererProtocol.Validate(Request with { Stylesheets = Enumerable.Range(0, 32).Select(i => Sheet(i)).ToArray() }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(
            Request with { Stylesheets = Enumerable.Range(0, 33).Select(i => Sheet(i)).ToArray() }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = [Sheet(0), Sheet(0)] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = [Sheet(0, null!)] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = [null!] }, 0));
        RendererProtocol.Validate(Request with { Stylesheets = [Sheet(0, new string('a', 256 * 1024))] }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(
            Request with { Stylesheets = [Sheet(0, new string('a', 256 * 1024 + 1))] }, 0));
        RendererProtocol.Validate(Request with { Stylesheets = [new("data:," + new string('a', 8186), "")] }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(
            Request with { Stylesheets = [new("data:," + new string('a', 8187), "")] }, 0));

        var sheets = Enumerable.Range(0, 3).Select(i => Sheet(i, new string('a', 256 * 1024))).ToList();
        sheets.Add(Sheet(3));
        var remaining = RendererProtocol.MaxStylesheetBytes - JsonSerializer.SerializeToUtf8Bytes(sheets).Length;
        Assert.InRange(remaining, 1, 256 * 1024);
        sheets[^1] = Sheet(3, new string('a', remaining));
        Assert.Equal(RendererProtocol.MaxStylesheetBytes, JsonSerializer.SerializeToUtf8Bytes(sheets).Length);
        RendererProtocol.Validate(Request with { Stylesheets = sheets.ToArray() }, 0);
        sheets[^1] = Sheet(3, new string('a', remaining + 1));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = sheets.ToArray() }, 0));
    }

    [Fact]
    public void EscapedCssCharactersCountTowardTheStylesheetWireBudget()
    {
        var sheets = Enumerable.Range(0, 4).Select(i => new PageStylesheet($"https://example.com/{i}.css",
            new string('<', 50_000))).ToArray();
        Assert.True(sheets.Sum(sheet => Encoding.UTF8.GetByteCount(sheet.Css)) < RendererProtocol.MaxStylesheetBytes);
        Assert.True(JsonSerializer.SerializeToUtf8Bytes(sheets).Length > RendererProtocol.MaxStylesheetBytes);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Stylesheets = sheets }, 0));
    }

    [Fact]
    public void LinkMetadataIsBoundedAndBelongsOnlyToFrames()
    {
        RendererProtocol.Validate(LinkFrame, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { LinkTargets = LinkFrame.LinkTargets }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", LinkTargets = [] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with { LinkTargets = null }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = Enumerable.Repeat(LinkFrame.LinkTargets![0], 4097).ToArray() }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [new(0, 0, 1, 1, "https://example.com/" + new string('a', 8192))] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = Enumerable.Repeat(new PageLinkTarget(0, 0, 1, 1, "data:," + new string('a', 8190 - 6)), 200).ToArray() }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [new(0, 0, 1, 1, "../relative")] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with { Version = 4 }, 16));
    }

    [Fact]
    public void FragmentTargetsAreBoundedAndFrameOnly()
    {
        var frame = LinkFrame with { FragmentTargets = [new("section", 1)] };
        RendererProtocol.Validate(frame, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with
        { FragmentTargets = frame.FragmentTargets }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with { FragmentTargets = null }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { FragmentTargets = [new("section", double.NaN)] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { FragmentTargets = [new("section", frame.ScrollHeight + 1)] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { FragmentTargets = [new(new string('x', RendererProtocol.MaxTextCharacters + 1), 0)] }, 16));
    }

    [Fact]
    public void BaseUrlOverridesAreBoundedAbsoluteAndRenderOnly()
    {
        RendererProtocol.Validate(Request with { BaseUrl = "https://example.com/base/" }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { BaseUrl = "" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { BaseUrl = "/relative/" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with
        { BaseUrl = "https://example.com/" + new string('a', RendererProtocol.MaxTextCharacters) }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        { Kind = "frame", Id = 1, BaseUrl = "https://example.com/" }, 0));
    }

    [Fact]
    public async Task AboutBaseUrlAndDocumentBaseUrlRoundTripWithStrictMessageScoping()
    {
        var request = Request with
        {
            Url = "about:blank?source=page",
            AboutBaseUrl = "https://example.com/inherited/"
        };
        RendererProtocol.Validate(request, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with
        { AboutBaseUrl = "https://example.com/inherited/" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with
        { AboutBaseUrl = "/relative/" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with
        { AboutBaseUrl = "https://example.com/" + new string('a', RendererProtocol.MaxTextCharacters) }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        { Kind = "frame", Id = 1, AboutBaseUrl = "https://example.com/" }, 0));
        var frame = LinkFrame with { DocumentBaseUrl = "https://example.com/effective/" };
        RendererProtocol.Validate(frame, 16);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { DocumentBaseUrl = "/relative/" }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { DocumentBaseUrl = null }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame with
        { DocumentBaseUrl = "https://example.com/" + new string('a', RendererProtocol.MaxTextCharacters) }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with
        { DocumentBaseUrl = "https://example.com/" }, 0));

        using var wire = new MemoryStream();
        await new RendererChannel(Stream.Null, wire).WriteAsync(request, cancellationToken: Cancellation);
        byte[] pixels = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255];
        await new RendererChannel(Stream.Null, wire).WriteAsync(frame, pixels, Cancellation);
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        Assert.Equal(request.AboutBaseUrl, (await reader.ReadAsync(Cancellation))!.Message.AboutBaseUrl);
        Assert.Equal(frame.DocumentBaseUrl, (await reader.ReadAsync(Cancellation))!.Message.DocumentBaseUrl);
    }

    [Fact]
    public void EffectiveBaseFieldIsRequiredOnlyForFrameReplies()
    {
        var hello = JsonSerializer.Deserialize<RendererMessage>(
            """{"Version":57,"Kind":"hello","Id":0}""")!;
        RendererProtocol.Validate(hello, 0);

        var json = JsonNode.Parse(JsonSerializer.Serialize(LinkFrame))!.AsObject();
        json.Remove(nameof(RendererMessage.DocumentBaseUrl));
        var frame = JsonSerializer.Deserialize<RendererMessage>(json.ToJsonString())!;
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(frame, 16));
    }

    [Fact]
    public void GroupedLinkRectsAreRequiredBoundedAndDataOnly()
    {
        Assert.Equal(57, RendererProtocol.Version);
        Assert.Equal(64, RendererProtocol.MaxLinkRects);
        var link = LinkFrame.LinkTargets![0];
        var rect = link.Rects[0];
        RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link with { Rects = Enumerable.Repeat(rect, 64).ToArray() }] }, 16);
        RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link with { Rects = [], DocumentY = 100 }] }, 16);
        foreach (var rects in new IReadOnlyList<PageLinkRect>[] { Enumerable.Repeat(rect, 65).ToArray(), [rect with { X = -1 }] })
        {
            Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
            { LinkTargets = [link with { Rects = rects }] }, 16));
        }
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link with { DocumentY = double.NaN }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link with { DocumentX = double.NaN }] }, 16));
        var json = JsonSerializer.Serialize(link);
        Assert.Contains("\"Rects\"", json);
        Assert.Contains("\"DocumentX\":0", json);
        Assert.Contains("\"OpenInNewTab\":false", json);
        Assert.Contains("\"TargetName\":null", json);
        Assert.DoesNotContain("\"X\":0,\"Y\":0,\"Width\":2,\"Height\":2,\"Url\"", json);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageLinkTarget>("{\"Url\":\"https://example.com/\"}"));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageLinkTarget>(
            "{\"Rects\":[{\"X\":0,\"Y\":0,\"Width\":1,\"Height\":1}],\"Url\":\"https://example.com/\"}"));
    }

    [Fact]
    public void TabIndexMetadataIsRequiredAndRoundTrips()
    {
        var link = LinkFrame.LinkTargets![0];
        Assert.Equal(2, link.TabIndex);
        Assert.Equal(0, link.DocumentX);
        Assert.Contains("\"TabIndex\":2", JsonSerializer.Serialize(link));
        var linkJson = JsonNode.Parse(JsonSerializer.Serialize(link))!.AsObject();
        linkJson.Remove("TabIndex");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageLinkTarget>(linkJson.ToJsonString()));
        linkJson = JsonNode.Parse(JsonSerializer.Serialize(link))!.AsObject();
        linkJson.Remove("DocumentX");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageLinkTarget>(linkJson.ToJsonString()));

        var control = FormFrame.FormControls![0] with { TabIndex = -1 };
        Assert.Equal(-1, JsonSerializer.Deserialize<PageFormControl>(JsonSerializer.Serialize(control))!.TabIndex);
        var controlJson = JsonNode.Parse(JsonSerializer.Serialize(control))!.AsObject();
        controlJson.Remove("TabIndex");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(controlJson.ToJsonString()));
    }

    [Theory]
    [InlineData(double.NaN, 0, 1, 1)]
    [InlineData(0, double.PositiveInfinity, 1, 1)]
    [InlineData(-1, 0, 1, 1)]
    [InlineData(0, 0, -1, 1)]
    [InlineData(0, 0, 0, 1)]
    [InlineData(1, 0, 2, 1)]
    [InlineData(0, 1, 1, 2)]
    public void InvalidLinkRectanglesFail(double x, double y, double width, double height) =>
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [new(x, y, width, height, "https://example.com/")] }, 16));

    [Fact]
    public void ExactLinkCountUrlAndUtf8WireLimitsAreAccepted()
    {
        var link = LinkFrame.LinkTargets![0];
        RendererProtocol.Validate(LinkFrame with
        { LinkTargets = Enumerable.Range(1, 4096).Select(id => link with { FocusTargetId = id }).ToArray() }, 16);
        RendererProtocol.Validate(LinkFrame with { LinkTargets = [link with { Url = "data:," + new string('a', 8186) }] }, 16);
        var links = Enumerable.Range(1, 126)
            .Select(id => link with { FocusTargetId = id, Url = "data:," + new string('a', 8186) }).ToList();
        links.Add(link with { FocusTargetId = 127, Url = "data:," });
        var remaining = RendererProtocol.MaxLinkMetadataBytes - JsonSerializer.SerializeToUtf8Bytes(links).Length;
        while (remaining < 0)
        {
            links.RemoveAt(links.Count - 2);
            remaining = RendererProtocol.MaxLinkMetadataBytes - JsonSerializer.SerializeToUtf8Bytes(links).Length;
        }
        while (remaining > 8186)
        {
            links.Add(link with
            {
                FocusTargetId = links.Max(target => target.FocusTargetId) + 1,
                Url = "data:,"
            });
            remaining = RendererProtocol.MaxLinkMetadataBytes - JsonSerializer.SerializeToUtf8Bytes(links).Length;
        }
        links[^1] = links[^1] with { Url = "data:," + new string('a', remaining) };
        Assert.Equal(RendererProtocol.MaxLinkMetadataBytes, JsonSerializer.SerializeToUtf8Bytes(links).Length);
        RendererProtocol.Validate(LinkFrame with { LinkTargets = links.ToArray() }, 16);
        links[^1] = links[^1] with { Url = links[^1].Url + "a" };
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with { LinkTargets = links.ToArray() }, 16));
    }

    [Fact]
    public void EscapedUnicodeBytesCountTowardTheLinkWireBudget()
    {
        var url = "data:," + new string('\u00e9', 2000);
        var links = Enumerable.Repeat(new PageLinkTarget(0, 0, 1, 1, url), 100).ToArray();
        Assert.True(Encoding.UTF8.GetByteCount(url) * links.Length < RendererProtocol.MaxLinkMetadataBytes);
        Assert.True(JsonSerializer.SerializeToUtf8Bytes(links).Length > RendererProtocol.MaxLinkMetadataBytes);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with { LinkTargets = links }, 16));
    }

    [Theory]
    [InlineData("\"Rects\":[{\"X\":0,\"Y\":0,\"Width\":1,\"Height\":1,\"X\":1}],\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[{\"X\":0,\"Y\":0,\"Height\":1}],\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[{\"X\":0,\"Y\":0,\"Width\":1,\"Height\":1,\"NativeHandle\":1}],\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[],\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":null,\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[null],\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[{\"X\":0,\"Y\":0,\"Width\":1,\"Height\":1}],\"Url\":\"https://example.com/\",\"Url\":\"https://example.com/\"")]
    [InlineData("\"Rects\":[{\"X\":0,\"Y\":0,\"Width\":1,\"Height\":1}],\"Url\":\"https://example.com/\",\"ElementId\":1")]
    public async Task LinkObjectsRejectDuplicateMissingAndUnknownFields(string fields)
    {
        var json = JsonSerializer.Serialize(LinkFrame);
        var start = json.IndexOf("\"LinkTargets\":", StringComparison.Ordinal);
        json = json[..start] + "\"LinkTargets\":[{" + fields + "}]}";
        using var wire = Wire(json, new byte[16]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(wire, Stream.Null).ReadAsync(Cancellation));
    }
    private static RendererMessage Click => new()
    {
        Kind = "click",
        Id = 2,
        DocumentId = Request.DocumentId,
        ExecuteInlineScripts = true,
        LinkIndex = 3,
        LinkEventType = "click",
        Url = "https://example.com/next"
    };
    [Fact]
    public void ResetClickAndResetIdentitiesAreBounded()
    {
        var request = Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "reset-click",
            FormControlStates = []
        };
        RendererProtocol.Validate(request, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with { Version = 54 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with { FocusTargetId = 0 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with { FormControlStates = null }, 0));
        var result = new RendererMessage
        {
            Kind = "click-result",
            Id = 2,
            DefaultPrevented = false,
            FormStateDeltas = [],
            ResetControlIds = [1, RendererProtocol.MaxFormControlIdsPerDocument]
        };
        RendererProtocol.Validate(result, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(result with { ResetControlIds = [1, 1] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(result with { ResetControlIds = [0] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(result with
        { ResetControlIds = [RendererProtocol.MaxFormControlIdsPerDocument + 1] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(result with
        { ResetControlIds = Enumerable.Range(1, RendererProtocol.MaxFormControls + 1).ToArray() }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with { ResetControlIds = [] }, 0));
    }

    [Fact]
    public async Task LinkClickMessagesAreDataOnlyAndStrictlyScoped()
    {
        RendererProtocol.Validate(Click, 0);
        RendererProtocol.Validate(Click with { LinkIndex = 0 }, 0);
        RendererProtocol.Validate(Click with { LinkIndex = RendererProtocol.MaxLinkTargets - 1 }, 0);
        var auxClick = Click with { LinkEventType = "auxclick" };
        RendererProtocol.Validate(auxClick, 0);
        var buttonClick = Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "button-click",
            FormControlStates = []
        };
        RendererProtocol.Validate(buttonClick, 0);
        RendererProtocol.Validate(new() { Kind = "click-result", Id = 2, DefaultPrevented = true, FormStateDeltas = [] }, 0);
        RendererProtocol.Validate(new() { Kind = "click-result", Id = 2, DefaultPrevented = false, FormStateDeltas = [] }, 0);
        foreach (var invalid in new[]
        {
            Click with { Id = 0 },
            Click with { DocumentId = Guid.Empty },
            Click with { ExecuteInlineScripts = false },
            Click with { LinkIndex = -1 },
            Click with { LinkIndex = RendererProtocol.MaxLinkTargets },
            Click with { LinkEventType = null },
            Click with { LinkEventType = "contextmenu" },
            buttonClick with { FocusTargetId = 0 },
            buttonClick with { Url = "https://example.com/" },
            buttonClick with { LinkIndex = 1 },
            buttonClick with { FocusTargetId = RendererProtocol.MaxFocusTargetIdsPerDocument + 1 },
            Request with { LinkEventType = "auxclick" },
            Click with { Url = null },
            Click with { Url = "" },
            Click with { Url = new string('x', RendererProtocol.MaxTextCharacters + 1) },
            Click with { Html = "" },
            Click with { Diagnostics = [] },
            Click with { Width = 1 },
            Click with { StatusCode = 200 },
            Click with { Title = "" },
            Click with { CommittedDocumentId = Request.DocumentId },
            Click with { ReuseDocument = true },
            Click with { DefaultPrevented = true },
            Click with { Stylesheets = [] },
            Request with { LinkIndex = 1 },
            Request with { DefaultPrevented = true },
            new() { Kind = "click-result", Id = 2, LinkIndex = 1 },
            new() { Kind = "click-result", Id = 2, DocumentId = Request.DocumentId },
            new() { Kind = "click-result", Id = 2, Url = "https://example.com" },
            new() { Kind = "click-result", Id = 0 },
            new() { Kind = "click-result", Id = 2 },
            new() { Kind = "hello", DefaultPrevented = true }
        })
        { Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(invalid, 0)); }
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Click, 4));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "click-result", Id = 2 }, 4));

        using var wire = new MemoryStream();
        var writer = new RendererChannel(Stream.Null, wire);
        await writer.WriteAsync(Click, cancellationToken: Cancellation);
        await writer.WriteAsync(auxClick, cancellationToken: Cancellation);
        await writer.WriteAsync(new() { Kind = "click-result", Id = 2, DefaultPrevented = true, FormStateDeltas = [] }, cancellationToken: Cancellation);
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        Assert.Equal(Click, (await reader.ReadAsync(Cancellation))!.Message);
        Assert.Equal(auxClick, (await reader.ReadAsync(Cancellation))!.Message);
        Assert.True((await reader.ReadAsync(Cancellation))!.Message.DefaultPrevented);
    }
    [Fact]
    public void ButtonClickFormStateIsUniqueTypedAndBounded()
    {
        var state = new PageFormControlState(7, "text", "edited", null, null, null, false, null);
        RendererProtocol.Validate(Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "button-click",
            FormControlStates = [state]
        }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "button-click",
            FormControlStates = [state, state]
        }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "button-click",
            FormControlStates = [state with { Kind = "select" }]
        }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Click with
        {
            LinkIndex = 0,
            Url = null,
            FocusTargetId = 1,
            LinkEventType = "button-click",
            FormControlStates = [state with { Value = new string('x', RendererProtocol.MaxTextCharacters + 1) }]
        }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        {
            Kind = "click-result",
            Id = 2,
            DefaultPrevented = false,
            FormStateDeltas = [new PageFormControlState(7, "select", null, null, [true], ["one", "two"], false, null)]
        }, 0));
        RendererProtocol.ValidateFormControlStates([
            new PageFormControlState(8, "radio", null, false, null, null, false,
                new string('g', RendererProtocol.MaxTextCharacters))
        ]);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateFormControlStates([
            new PageFormControlState(8, "radio", null, false, null, null, false,
                new string('g', RendererProtocol.MaxTextCharacters + 1))
        ]));
    }

    [Fact]
    public async Task ControlEventMessagesAreStrictlyScopedAndBounded()
    {
        var state = new PageFormControlState(7, "text", "edited", null, null, null, false, null);
        var request = new RendererMessage
        {
            Kind = "control-event",
            Id = 2,
            DocumentId = Request.DocumentId,
            ExecuteInlineScripts = true,
            FormControlId = 7,
            FormControlEventTypes = ["input", "change"],
            FormControlStates = [state]
        };
        RendererProtocol.Validate(request, 0);
        var result = new RendererMessage
        {
            Kind = "control-event-result",
            Id = 2,
            DefaultPrevented = false,
            FormStateDeltas = [state with { Value = "script value" }]
        };
        RendererProtocol.Validate(result, 0);
        foreach (var invalid in new[]
        {
            request with { FormControlId = 0 },
            request with { FormControlEventTypes = [] },
            request with { FormControlEventTypes = ["change", "input"] },
            request with { FormControlEventTypes = ["click"] },
            request with { FormControlStates = null },
            request with { LinkIndex = 1 },
            request with { FormControlId = RendererProtocol.MaxFormControlIdsPerDocument + 1 },
            result with { FormControlEventTypes = ["input"] },
            result with { FormStateDeltas = null }
        })
        { Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(invalid, 0)); }
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request, 4));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(result, 4));

        using var wire = new MemoryStream();
        var writer = new RendererChannel(Stream.Null, wire);
        await writer.WriteAsync(request, cancellationToken: Cancellation);
        await writer.WriteAsync(result, cancellationToken: Cancellation);
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        Assert.Equal(JsonSerializer.Serialize(request),
            JsonSerializer.Serialize((await reader.ReadAsync(Cancellation))!.Message));
        Assert.Equal(JsonSerializer.Serialize(result),
            JsonSerializer.Serialize((await reader.ReadAsync(Cancellation))!.Message));
    }

    [Fact]
    public async Task SubmitActivationMessagesAreStrictlyScopedAndBounded()
    {
        var activationId = Guid.NewGuid();
        var state = new PageFormControlState(7, "text", "value", null, null, null, false, null);
        var click = new RendererMessage
        {
            Kind = "click",
            Id = 1,
            DocumentId = Request.DocumentId,
            ExecuteInlineScripts = true,
            FocusTargetId = 8,
            LinkEventType = "submit-click",
            FormControlId = 7,
            ActivationId = activationId,
            FormControlStates = [state]
        };
        var submit = new RendererMessage
        {
            Kind = "control-event",
            Id = 2,
            DocumentId = Request.DocumentId,
            ExecuteInlineScripts = true,
            FormControlId = 7,
            FormControlEventTypes = ["submit"],
            ActivationId = activationId,
            FormControlStates = [state]
        };
        var submitResult = new RendererMessage
        {
            Kind = "control-event-result",
            Id = 2,
            DefaultPrevented = false,
            FormStateDeltas = [state]
        };
        var cancel = new RendererMessage
        {
            Kind = "submit-activation-cancel",
            Id = 3,
            DocumentId = Request.DocumentId,
            ExecuteInlineScripts = true,
            ActivationId = activationId
        };
        var cancelResult = new RendererMessage { Kind = "submit-activation-cancel-result", Id = 3 };
        foreach (var message in new[] { click, submit, submitResult, cancel, cancelResult })
        { RendererProtocol.Validate(message, 0); }

        foreach (var invalid in new[]
        {
            click with { ActivationId = Guid.Empty },
            click with { FormControlId = 0 },
            submit with { ActivationId = Guid.Empty },
            submit with { FormControlEventTypes = ["input"], ActivationId = activationId },
            cancel with { ActivationId = Guid.Empty },
            cancel with { FormControlId = 7 },
            cancelResult with { ActivationId = activationId }
        })
        { Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(invalid, 0)); }
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(cancel, 1));

        using var wire = new MemoryStream();
        var writer = new RendererChannel(Stream.Null, wire);
        foreach (var message in new[] { click, submit, submitResult, cancel, cancelResult })
        { await writer.WriteAsync(message, cancellationToken: Cancellation); }
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        foreach (var message in new[] { click, submit, submitResult, cancel, cancelResult })
        {
            Assert.Equal(JsonSerializer.Serialize(message),
                JsonSerializer.Serialize((await reader.ReadAsync(Cancellation))!.Message));
        }
    }

    [Fact]
    public async Task FocusAndStableTargetClickMessagesAreBoundedAndStrictlyScoped()
    {
        var focus = new RendererMessage
        {
            Kind = "focus",
            Id = 2,
            DocumentId = Request.DocumentId,
            ExecuteInlineScripts = true,
            FocusTargetId = 7,
            FocusEventType = "blur"
        };
        RendererProtocol.Validate(focus, 0);
        RendererProtocol.Validate(focus with { FocusTargetId = RendererProtocol.MaxFocusTargetIdsPerDocument }, 0);
        RendererProtocol.Validate(new() { Kind = "focus-result", Id = 2 }, 0);
        RendererProtocol.Validate(Click with
        {
            FocusTargetId = 7,
            LinkIndex = 0,
            Url = null
        }, 0);
        foreach (var invalid in new[]
        {
            focus with { FocusTargetId = 0 },
            focus with { FocusTargetId = RendererProtocol.MaxFocusTargetIdsPerDocument + 1 },
            focus with { FocusEventType = "focusin" },
            focus with { ExecuteInlineScripts = false },
            focus with { Url = "https://example.com/" },
            focus with { LinkIndex = 1 },
            Click with { FocusTargetId = 7 },
            Click with { FocusTargetId = 7, LinkIndex = 1, Url = null },
            Click with { FocusTargetId = -1, LinkIndex = 0, Url = null },
            new RendererMessage { Kind = "focus-result", Id = 2, FocusTargetId = 1 },
            new RendererMessage { Kind = "focus-result", Id = 0 }
        })
        { Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(invalid, 0)); }

        using var wire = new MemoryStream();
        var writer = new RendererChannel(Stream.Null, wire);
        var reply = new RendererMessage { Kind = "focus-result", Id = 2 };
        await writer.WriteAsync(focus, cancellationToken: Cancellation);
        await writer.WriteAsync(reply, cancellationToken: Cancellation);
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        Assert.Equal(focus, (await reader.ReadAsync(Cancellation))!.Message);
        Assert.Equal(reply, (await reader.ReadAsync(Cancellation))!.Message);
    }

    [Fact]
    public void FocusTargetIdentitiesAreUniqueAndMatchVisibleEligibility()
    {
        var link = LinkFrame.LinkTargets![0];
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link, link with { Rects = [new(0, 0, 1, 1)] }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = [FormFrame.FormControls![0] with { FocusTargetId = 1 }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(FormFrame with
        { FormControls = [FormFrame.FormControls![0] with { Rect = null }] }, 16));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(LinkFrame with
        { LinkTargets = [link with { FocusTargetId = 0 }] }, 16));
    }

    [Fact]
    public void FormControlIdentitiesAreRequiredBoundedAndUnique()
    {
        var control = FormFrame.FormControls![0];
        var json = JsonNode.Parse(JsonSerializer.Serialize(control))!.AsObject();
        Assert.True(json.ContainsKey(nameof(PageFormControl.ControlId)));
        json.Remove(nameof(PageFormControl.ControlId));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PageFormControl>(json.ToJsonString()));
        foreach (var id in new[] { -1, 0, RendererProtocol.MaxFormControlIdsPerDocument + 1 })
        {
            Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateForms(
                FormFrame.Forms, [control with { ControlId = id }], 1, 2, 2));
        }
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.ValidateForms(
            FormFrame.Forms, [control, control with { Rect = null, FocusTargetId = 0 }], 1, 2, 2));
    }
    private static RendererMessage Request => new()
    {
        Kind = "render",
        DocumentId = Guid.Parse("70e33750-276f-48cb-9a3c-b5e4b51ecc49"),
        Id = 1,
        Url = "https://example.com",
        Html = "<!doctype html><p>café</p>",
        StatusCode = 200,
        Diagnostics = ["UTF-8"],
        Stylesheets = [],
        Width = 2,
        Height = 2,
        Scale = 1
    };

    [Fact]
    public void FragmentRevealRequestsRequireCommittedDocumentAndDecodedFragment()
    {
        RendererProtocol.Validate(RevealRequest, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(RevealRequest with
        { FragmentId = null }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(RevealRequest with
        { DocumentId = Guid.Empty }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(RevealRequest with
        { Url = Request.Url }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(RevealRequest with
        { FragmentId = new string('x', RendererProtocol.MaxTextCharacters + 1) }, 0));
    }

    private static RendererMessage RevealRequest => new()
    {
        Kind = "reveal",
        Id = 1,
        DocumentId = Request.DocumentId,
        FragmentId = "target",
        Width = 2,
        Height = 2,
        Scale = 1
    };

    [Fact]
    public async Task ParserPauseScriptMessagesAreBoundedAndRoundTripWithDocumentAndRequestIdentity()
    {
        var documentId = Request.DocumentId;
        var request = new RendererMessage
        {
            Kind = "script-request",
            Id = 1,
            DocumentId = documentId,
            ScriptRequestId = 1,
            ScriptUrl = "https://cdn.example.test/app.js"
        };
        RendererProtocol.Validate(request, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with
        { ScriptUrl = "file:///tmp/app.js" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(request with
        { ScriptSource = "not-a-request-field" }, 0));

        var response = new RendererMessage
        {
            Kind = "script-response",
            Id = 1,
            DocumentId = documentId,
            ScriptRequestId = 1,
            ScriptUrl = request.ScriptUrl,
            ScriptSource = "document.title='loaded';"
        };
        RendererProtocol.Validate(response, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(response with
        { ScriptError = "also set" }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(response with
        { ScriptSource = new string('x', RendererProtocol.MaxScriptSourceCharacters + 1) }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(response with
        { ScriptRequestId = RendererProtocol.MaxScriptRequests + 1 }, 0));

        using var wire = new MemoryStream();
        await new RendererChannel(Stream.Null, wire).WriteAsync(response, cancellationToken: Cancellation);
        wire.Position = 0;
        var packet = await new RendererChannel(wire, Stream.Null).ReadAsync(Cancellation);
        Assert.Equal(response, packet!.Message);
    }

    [Fact]
    public async Task MessagesAndRawPixelsRoundTripWithoutUnicodeOrBgraLoss()
    {
        using var wire = new MemoryStream();
        var writer = new RendererChannel(Stream.Null, wire);
        await writer.WriteAsync(new() { Kind = "hello", SandboxProfile = "linux-bwrap-seccomp-cgroup-v2" }, cancellationToken: Cancellation);
        var input = Request with
        {
            ExecuteInlineScripts = true,
            ReuseDocument = true,
            CommittedDocumentId = Request.DocumentId,
            ScrollY = 48,
            ScrollX = 12,
            Url = "about:blank?source=page",
            BaseUrl = "https://example.com/base/",
            AboutBaseUrl = "https://example.com/inherited/",
            Stylesheets = [new("https://example.com/a.css", "p{content:\"café <&>\"}")
                { BaseUrl = "https://example.com/assets/a.css" }]
        };
        await writer.WriteAsync(input, cancellationToken: Cancellation);
        var pixels = new byte[] { 1, 2, 3, 255, 4, 5, 6, 255 };
        var reply = new RendererMessage
        {
            Kind = "frame",
            Id = 1,
            Width = 2,
            Height = 1,
            Scale = 1,
            LinkTargets = [],
            Forms = [],
            FormControls = [],
            TextTargets = [],
            FragmentTargets = [],
            PixelWidth = 2,
            PixelHeight = 1,
            Stride = 8,
            Title = "café",
            Status = "Ready",
            ScrollHeight = 100,
            ScrollWidth = 20,
            DocumentBaseUrl = "https://example.com/effective/"
        };
        await writer.WriteAsync(reply, pixels, Cancellation);
        await writer.WriteAsync(new() { Kind = "error", Id = 2, Error = "Unsupported page" }, cancellationToken: Cancellation);
        wire.Position = 0;
        var reader = new RendererChannel(wire, Stream.Null);
        var handshake = (await reader.ReadAsync(Cancellation))!.Message;
        Assert.Equal("hello", handshake.Kind);
        Assert.Equal("linux-bwrap-seccomp-cgroup-v2", handshake.SandboxProfile);
        var request = (await reader.ReadAsync(Cancellation))!.Message;
        Assert.Equal(input.Html, request.Html); Assert.Equal(input.Url, request.Url);
        Assert.Equal(Request.Diagnostics, request.Diagnostics);
        Assert.Equal(Request.DocumentId, request.DocumentId);
        Assert.Equal(input.CommittedDocumentId, request.CommittedDocumentId);
        Assert.True(request.ExecuteInlineScripts); Assert.True(request.ReuseDocument);
        Assert.Equal(input.ScrollY, request.ScrollY);
        Assert.Equal(input.ScrollX, request.ScrollX);
        Assert.Equal(input.BaseUrl, request.BaseUrl);
        Assert.Equal(input.AboutBaseUrl, request.AboutBaseUrl);
        Assert.Equal(input.Stylesheets, request.Stylesheets);
        Assert.Equal("https://example.com/assets/a.css", Assert.Single(request.Stylesheets!).BaseUrl);
        var frame = (await reader.ReadAsync(Cancellation))!;
        Assert.Equal(pixels, frame.Pixels); Assert.Equal(reply.Title, frame.Message.Title);
        Assert.Equal(reply.ScrollHeight, frame.Message.ScrollHeight);
        Assert.Equal(reply.ScrollWidth, frame.Message.ScrollWidth);
        Assert.Equal(reply.DocumentBaseUrl, frame.Message.DocumentBaseUrl);
        Assert.Equal("error", (await reader.ReadAsync(Cancellation))!.Message.Kind);
        Assert.Null(await reader.ReadAsync(Cancellation));
    }
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(33 * 1024 * 1024, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 17 * 1024 * 1024)]
    public async Task InvalidLengthsAreRejectedBeforeReadingOrAllocatingBodies(int header, int pixels)
    {
        using var wire = new MemoryStream(Prefix(header, pixels));
        var channel = new RendererChannel(wire, Stream.Null);
        await Assert.ThrowsAsync<IpcProtocolException>(() => channel.ReadAsync(Cancellation));
        Assert.Equal(12, wire.Position);
    }
    [Theory]
    [InlineData("{\"Version\":1,\"Kind\":\"hello\"}")]
    [InlineData("{\"Version\":2,\"Kind\":\"hello\"}")]
    [InlineData("{\"Version\":3,\"Kind\":\"hello\"}")]
    [InlineData("{\"Version\":4,\"Kind\":\"unknown\",\"Id\":1}")]
    [InlineData("{\"Version\":4,\"Kind\":\"hello\",\"Unknown\":true}")]
    [InlineData("null")]
    [InlineData("{invalid")]
    [InlineData("{\"Kind\":\"hello\"}")]
    [InlineData("{\"Version\":4,\"Kind\":\"hello\",\"Kind\":\"hello\"}")]
    public async Task VersionKindsUnknownMembersAndMalformedJsonFail(string json)
    {
        using var wire = Wire(json, []);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(wire, Stream.Null).ReadAsync(Cancellation));
    }
    [Fact]
    public async Task FragmentedReadsAreReassembledAndTruncatedReadsFail()
    {
        using var wire = Wire(JsonSerializer.Serialize(Request), []);
        using var chunks = new Chunks(wire.ToArray());
        Assert.Equal(Request.Html, (await new RendererChannel(chunks, Stream.Null).ReadAsync(Cancellation))!.Message.Html);
        using var truncated = new MemoryStream(wire.ToArray()[..^1]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(truncated, Stream.Null).ReadAsync(Cancellation));
        using var prefix = new MemoryStream([1, 2]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(prefix, Stream.Null).ReadAsync(Cancellation));
    }
    [Fact]
    public async Task WrongMagicAndNonOpaquePixelsFail()
    {
        var prefix = Prefix(1, 0); prefix[0] = 0;
        using var wrong = new MemoryStream(prefix);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(wrong, Stream.Null).ReadAsync(Cancellation));
        var frame = new RendererMessage
        {
            Kind = "frame",
            Id = 1,
            Width = 1,
            Height = 1,
            Scale = 1,
            LinkTargets = [],
            Forms = [],
            FormControls = [],
            TextTargets = [],
            FragmentTargets = [],
            PixelWidth = 1,
            PixelHeight = 1,
            Stride = 4,
            Title = "",
            Status = ""
        };
        using var transparent = Wire(JsonSerializer.Serialize(frame), [0, 0, 0, 0]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(transparent, Stream.Null).ReadAsync(Cancellation));
    }
    [Fact]
    public void ExactViewportAndMessageBudgetsAreValidated()
    {
        Assert.Equal((2048, 2048), RendererProtocol.Dimensions(2048, 2048, 1));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Dimensions(2049, 2048, 1));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Dimensions(double.NaN, 1, 1));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Dimensions(1, 1, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Html = new('x', RendererProtocol.MaxHtmlCharacters + 1) }, 0));
        RendererProtocol.Validate(Request with { Html = new('x', RendererProtocol.MaxHtmlCharacters) }, 0);
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Diagnostics = [null!] }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { Id = 0 }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(Request with { DocumentId = Guid.Empty }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", ExecuteInlineScripts = true }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "hello", DocumentId = Request.DocumentId }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new() { Kind = "error", Id = 1, Error = "fixture", ReuseDocument = true }, 0));
        Assert.Throws<IpcProtocolException>(() => RendererProtocol.Validate(new()
        {
            Kind = "frame",
            Id = 1,
            PixelWidth = int.MaxValue,
            PixelHeight = int.MaxValue,
            Stride = int.MaxValue,
            Title = "",
            Status = ""
        }, 4));
    }
    [Fact]
    public async Task FrameByteCountAndStrideAreNotAllowedToPadOrUnderflow()
    {
        var frame = new RendererMessage { Kind = "frame", Id = 1, PixelWidth = 1, PixelHeight = 1, Stride = 8, Title = "", Status = "" };
        using var wire = Wire(JsonSerializer.Serialize(frame), [0, 0, 0, 255, 0, 0, 0, 255]);
        await Assert.ThrowsAsync<IpcProtocolException>(() => new RendererChannel(wire, Stream.Null).ReadAsync(Cancellation));
        Assert.True(wire.Position < wire.Length);
    }
    [Fact]
    public async Task CancellationInterruptsChannelReadsAndWrites()
    {
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        using var wire = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RendererChannel(wire, wire).ReadAsync(canceled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new RendererChannel(wire, wire).WriteAsync(Request, cancellationToken: canceled.Token));
    }
    private static byte[] Prefix(int header, int pixels)
    {
        var prefix = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(prefix, 0x31525756);
        BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(4), header);
        BinaryPrimitives.WriteInt32LittleEndian(prefix.AsSpan(8), pixels);
        return prefix;
    }
    private static MemoryStream Wire(string json, byte[] pixels)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return new([.. Prefix(bytes.Length, pixels.Length), .. bytes, .. pixels]);
    }
    private sealed class Chunks(byte[] bytes) : MemoryStream(bytes)
    {
        [SuppressMessage("Sonar", "S1144:Unused private types or members should be removed", Justification = "RendererChannel invokes this stream override to verify fragmented protocol reads.")]
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, 1)], cancellationToken);
    }
}
