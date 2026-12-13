using VisualWeb.Engine.Dom;

namespace VisualWeb.Engine.Scripting;

/// <summary>Renderer-local form state used only by the bounded trusted-event bridge.</summary>
public sealed record ScriptFormControlState(
    int ControlId,
    DomElement Element,
    string Kind,
    string? Value,
    bool? Checked,
    bool[]? SelectedOptions,
    string[]? OptionValues,
    bool Multiple,
    string? RadioGroup,
    DomElement[]? OptionElements = null);

/// <summary>Data-only state delta returned after a successful trusted control event.</summary>
public sealed record ScriptFormControlStateDelta(
    int ControlId,
    string Kind,
    string? Value,
    bool? Checked,
    bool[]? SelectedOptions,
    string[]? OptionValues,
    bool Multiple,
    string? RadioGroup,
    bool OptionOrderChanged = false);

/// <summary>Trusted event outcome and its renderer-local validated state deltas.</summary>
public sealed record ScriptFormControlEventResult(
    bool DefaultAllowed,
    IReadOnlyList<ScriptFormControlStateDelta> Deltas)
{
    /// <summary>Control identities to reset, or null when no reset default is to run.</summary>
    public IReadOnlyList<int>? ResetControlIds { get; init; }
}
