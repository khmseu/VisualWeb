using System.Diagnostics.CodeAnalysis;
using System.Text;
using VisualWeb.Core.Url;
using VisualWeb.Engine.Css;
using VisualWeb.Engine.Dom;
using VisualWeb.Ipc.Contracts;

namespace VisualWeb.PageRendering;

/// <summary>Collects the bounded data-only form subset from a rendered document in tree order.</summary>
/// <remarks>Spec: html; <see href="https://html.spec.whatwg.org/multipage/forms.html#the-form-element">form</see>,
/// <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#form-submission-attributes">form
/// submission attributes</see> and <see href="https://html.spec.whatwg.org/multipage/form-control-infrastructure.html#form-owner">form
/// owner</see>. Controls use the first matching ID for an explicit <c>form</c> attribute, otherwise the nearest
/// ancestor form; unsupported form-associated elements remain visible errors. Anything outside bounded GET with
/// urlencoded data becomes a visible per-form error instead of a
/// partial submission. Limits throw <see cref="PageNavigationException"/>.</remarks>
internal static class PageForms
{
    private static readonly char[] AsciiWhitespace = [' ', '\t', '\n', '\r', '\f'];
    private static readonly string[] Utf8Labels =
        ["unicode-1-1-utf-8", "unicode11utf8", "unicode20utf8", "utf-8", "utf8", "x-unicode20utf8"];
    private static readonly string[] SubmitterOverrides = ["formenctype", "formmethod"];
    private static readonly string[] TextOnlyAttributes = ["list"];

    [SuppressMessage("Sonar", "S3776:Cognitive Complexity of methods should not be too high", Justification = "This is the bounded form-subset collector; its ordered checks preserve visible unsupported-semantics diagnostics and shared quotas.")]
    [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit form-control and attribute literals document the supported subset at the collection boundary.")]
    public static (IReadOnlyList<PageForm> Forms, IReadOnlyList<PageFormControl> Controls) Collect(DomDocument document,
        CssStyleResult styles, BrowserUrl url, IReadOnlyDictionary<DomElement, (PageLinkRect Rect, int BeforeLink)> geometry,
        IReadOnlyDictionary<DomElement, IReadOnlyList<PageLinkRect>> labelGeometry, int linkCount,
        double width, double height, CancellationToken cancellationToken, Func<DomElement, int> focusTargetId,
        Func<DomElement, int> controlId,
        BrowserUrl? baseUrlOverride = null)
    {
        ArgumentNullException.ThrowIfNull(focusTargetId);
        ArgumentNullException.ThrowIfNull(controlId);
        var formIndex = new Dictionary<DomElement, int>();
        var errors = new List<string?>();
        var actions = new List<string>();
        var targets = new List<(bool OpenInNewTab, string? TargetName, string? Error)>();
        var noValidate = new List<bool>();
        var controls = new List<PageFormControl>();
        var controlIndexes = new Dictionary<DomElement, int>();
        var elements = document.Descendants().OfType<DomElement>().ToList();
        var baseTarget = BaseTarget(elements, cancellationToken);
        var baseUrl = baseUrlOverride ?? BaseUrl(elements, url, cancellationToken);
        var firstElementById = new Dictionary<string, DomElement>(StringComparer.Ordinal);
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.GetAttribute("id") is { Length: > 0 } id) { firstElementById.TryAdd(id, element); }
        }
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName != "form") { continue; }
            if (formIndex.Count >= RendererProtocol.MaxForms)
            { throw new PageNavigationException($"Renderer form count limit ({RendererProtocol.MaxForms}) exceeded."); }
            var (action, error) = Form(element, url, baseUrl);
            formIndex.Add(element, formIndex.Count);
            actions.Add(action);
            targets.Add(Target(element.GetAttribute("target") ?? baseTarget, "target"));
            noValidate.Add(element.GetAttribute("novalidate") is not null);
            errors.Add(error);
        }
        var lastLink = 0;
        var patternCount = 0;
        var optionCount = 0;
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName == "form") { continue; }
            var owner = Owner(element, firstElementById);
            var index = owner is null ? -1 : formIndex[owner];
            if (element.LocalName is not ("input" or "button" or "textarea" or "select" or "object")) { continue; }
            var kind = Kind(element);
            if (kind is null)
            {
                Reject(index, element.LocalName == "input" ? $"input type={DomFormControls.InputType(element)}"
                    : element.LocalName == "button" ? "button type=reset" : $"<{element.LocalName}>");
                continue;
            }
            RejectUnsupportedAttributes(element, kind, index, Reject);
            var dirname = Dirname(element, kind, index, Reject);
            string? pattern = null;
            if ((kind is "text" or "search" or "email" or "tel" or "url" or "password") && element.GetAttribute("pattern") is { } sourcePattern)
            {
                if (sourcePattern.Length > FormPattern.MaxCharacters || ++patternCount > RendererProtocol.MaxFormPatterns
                    || !FormPattern.IsValid(sourcePattern))
                { Reject(index, "unsupported or invalid pattern expression"); }
                else { pattern = sourcePattern; }
            }
            else if (kind == "textarea" && element.GetAttribute("pattern") is not null)
            { Reject(index, "textarea pattern"); }
            var textareaWrapHard = kind == "textarea"
                && element.GetAttribute("wrap")?.Equals("hard", StringComparison.OrdinalIgnoreCase) == true;
            var textareaWrapColumns = 0;
            if (kind == "textarea")
            {
                if (element.GetAttribute("list") is not null) { Reject(index, "textarea list"); }
                if (element.GetAttribute("multiple") is not null) { Reject(index, "textarea multiple"); }
                if (element.GetAttribute("min") is not null) { Reject(index, "textarea min"); }
                if (element.GetAttribute("max") is not null) { Reject(index, "textarea max"); }
                if (element.GetAttribute("step") is not null) { Reject(index, "textarea step"); }
                if (textareaWrapHard)
                {
                    textareaWrapColumns = TextareaColumns(element.GetAttribute("cols")) ?? 0;
                    if (element.GetAttribute("cols") is null || textareaWrapColumns == 0)
                    { Reject(index, "textarea wrap=hard cols (a supported explicit cols value is required)"); }
                }
            }
            string? submitterAction = null;
            string? submitterActionError = null;
            bool? submitterTarget = null;
            string? submitterTargetName = null;
            string? submitterTargetError = null;
            if (kind is "submit" or "button")
            {
                (submitterAction, submitterActionError) = SubmitterAction(element, url, baseUrl);
                if (element.GetAttribute("formtarget") is { } target)
                {
                    var targetResult = Target(target, "formtarget");
                    submitterTargetError = targetResult.Error;
                    if (targetResult.Error is null)
                    {
                        submitterTarget = targetResult.TargetName is null ? targetResult.OpenInNewTab : null;
                        submitterTargetName = targetResult.TargetName;
                    }
                }
                foreach (var name in SubmitterOverrides)
                {
                    var overrideValue = element.GetAttribute(name);
                    if (overrideValue is not null
                        && !(name == "formmethod" && overrideValue.Equals("get", StringComparison.OrdinalIgnoreCase))
                        && !(name == "formenctype" && overrideValue.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)))
                    { Reject(index, $"submit button override {name}"); }
                }
            }
            if (Ancestors(element).Any(a => a.LocalName == "datalist"))
            { Reject(index, "controls inside datalists"); }
            if (controls.Count >= RendererProtocol.MaxFormControls)
            { throw new PageNavigationException($"Renderer form control count limit ({RendererProtocol.MaxFormControls}) exceeded."); }
            var text = kind is "text" or "search" or "email" or "tel" or "url" or "password" or "number" or "textarea";
            var minLength = text && kind != "number" ? MinLength(element.GetAttribute("minlength")) : -1;
            if (minLength > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException($"Form minlength exceeds the supported {RendererProtocol.MaxTextCharacters} code-unit limit."); }
            var (options, selectedOption, multiple, selectRows) = SelectState(element, kind, ref optionCount);
            var placeholder = kind is "text" or "search" or "email" or "tel" or "url" or "password" or "number" or "textarea"
                ? element.GetAttribute("placeholder") ?? "" : "";
            placeholder = kind == "textarea" ? NormalizeTextArea(placeholder)
                : placeholder.Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);
            if (placeholder.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Form placeholder text limit exceeded."); }
            var value = kind == "textarea" ? NormalizeTextArea(element.TextContent ?? "")
                : kind == "select" ? multiple ? options.FirstOrDefault(option => option.Selected && !option.Disabled)?.Value ?? ""
                    : selectedOption >= 0 ? options[selectedOption].Value : ""
                : kind is "checkbox" or "radio" ? element.GetAttribute("value") ?? "on" : element.GetAttribute("value");
            var (minimum, maximum, step, stepAny, constrainedValue) = NumericConstraints(element, kind, value, index, Reject);
            value = constrainedValue;
            value = kind switch
            {
                "text" or "search" or "tel" or "url" or "password" => (value ?? "").Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal),
                "email" => FormEmail.Sanitize(value ?? "", element.GetAttribute("multiple") is not null),
                "date" => FormDate.IsValid(value ?? "") ? value ?? "" : "",
                "time" => FormTime.IsValid(value ?? "") ? value ?? "" : "",
                "datetime-local" => FormDateTimeLocal.Normalize(value ?? ""),
                "month" => FormMonth.IsValid(value ?? "") ? value ?? "" : "",
                "week" => FormWeek.IsValid(value ?? "") ? value ?? "" : "",
                "color" => FormColor.Normalize(value),
                _ => value ?? "",
            };
            var label = kind switch
            {
                "submit" => element.GetAttribute("value") ?? "Submit",
                "reset" when element.LocalName == "input" => element.GetAttribute("value") ?? "Reset",
                "reset" or "button" => ButtonLabel(element, styles, cancellationToken),
                "inert" => element.LocalName == "button" ? ButtonLabel(element, styles, cancellationToken) : element.GetAttribute("value") ?? "",
                _ => "",
            };
            var controlName = element.GetAttribute("name") ?? "";
            if (controlName.Length > RendererProtocol.MaxTextCharacters || value.Length > RendererProtocol.MaxTextCharacters
                || label.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer form control text limit exceeded."); }
            PageLinkRect? rect = null;
            if (kind != "hidden" && geometry.TryGetValue(element, out var placed))
            {
                rect = placed.Rect;
                lastLink = placed.BeforeLink;
            }
            var control = CreateControl(element, index, kind, controlName, value, label, pattern, text, minLength,
                lastLink, rect, minimum, maximum, step, stepAny, options, placeholder, submitterAction,
                submitterActionError, submitterTarget, submitterTargetName, submitterTargetError,
                textareaWrapColumns, textareaWrapHard, selectRows);
            controls.Add(control with
            {
                Dirname = dirname,
                ControlId = controlId(element),
                TabIndex = PageTabIndex.Parse(element.GetAttribute("tabindex")),
                FocusTargetId = control.Rect is not null && control.Kind != "hidden" && !control.Disabled
                    ? focusTargetId(element) : 0,
            });
            controlIndexes.Add(element, controls.Count - 1);
            if (kind == "radio" && controlName.Length > 0 && controls[^1].Checked)
            {
                for (var previous = controls.Count - 2; previous >= 0; previous--)
                {
                    if (controls[previous] is { Kind: "radio", Checked: true, Name: var name, Form: var form }
                        && form == index && name == controlName)
                    { controls[previous] = controls[previous] with { Checked = false }; }
                }
            }
        }
        var labelRectCount = 0;
        foreach (var labelElement in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (labelElement.LocalName != "label" || !labelGeometry.TryGetValue(labelElement, out var labelRects)) { continue; }
            var target = AssociatedLabelControl(labelElement, firstElementById);
            if (target is null || !controlIndexes.TryGetValue(target, out var targetIndex)) { continue; }
            var control = controls[targetIndex];
            if (control.Disabled || control.Kind is "hidden" or "inert" || control.Rect is null) { continue; }
            var mergedRects = control.LabelRects.Concat(labelRects).ToArray();
            if (mergedRects.Length > RendererProtocol.MaxFormLabelRectsPerControl
                || (long)labelRectCount + labelRects.Count > RendererProtocol.MaxFormLabelRects)
            { throw new PageNavigationException("Renderer associated-label rectangle count limit exceeded."); }
            labelRectCount += labelRects.Count;
            controls[targetIndex] = control with { LabelRects = mergedRects };
        }
        var forms = actions.Select((action, i) => new PageForm(errors[i] is null ? action : "", errors[i])
        {
            OpenInNewTab = targets[i].OpenInNewTab,
            TargetName = targets[i].TargetName,
            TargetError = targets[i].Error,
            NoValidate = noValidate[i],
        }).ToArray();
        var result = controls.ToArray();
        try { RendererProtocol.ValidateForms(forms, result, linkCount, width, height); }
        catch (IpcProtocolException exception) { throw new PageNavigationException(exception.Message); }
        return (Array.AsReadOnly(forms), Array.AsReadOnly(result));

        void Reject(int index, string what)
        {
            if (index >= 0) { errors[index] ??= $"Unsupported form semantics: {what}."; }
        }
    }

    private static string ButtonLabel(DomElement button, CssStyleResult styles, CancellationToken cancellationToken)
    {
        // Geometry is viewport-clipped; use styles rather than a missing rect to decide whether
        // the button can render, so its label is already correct when it is scrolled into view.
        for (DomNode? node = button; node is DomElement ancestor; node = node.ParentNode)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (styles.Styles[ancestor]["display"] is CssKeyword { Value: "none" }) { return ""; }
        }
        var result = new StringBuilder();
        var pending = new Stack<(DomNode Parent, int Next)>();
        pending.Push((button, 0));
        while (pending.TryPop(out var entry))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Next == entry.Parent.ChildNodes.Count) { continue; }
            pending.Push((entry.Parent, entry.Next + 1));
            var child = entry.Parent.ChildNodes[entry.Next];
            if (child is DomText text)
            {
                if (text.Data.Length > RendererProtocol.MaxTextCharacters - result.Length)
                { throw new PageNavigationException("Renderer form control text limit exceeded."); }
                result.Append(text.Data);
            }
            else if (child is DomElement element
                && styles.Styles[element]["display"] is not CssKeyword { Value: "none" }
                && element.ChildNodes.Count > 0)
            {
                pending.Push((element, 0));
            }
        }
        return result.ToString();
    }

    private static DomElement? AssociatedLabelControl(DomElement label, IReadOnlyDictionary<string, DomElement> firstElementById)
    {
        if (label.GetAttribute("for") is { } id)
        {
            return firstElementById.TryGetValue(id, out var explicitTarget) && IsLabelable(explicitTarget)
                ? explicitTarget : null;
        }
        return label.Descendants().OfType<DomElement>().FirstOrDefault(IsLabelable);
    }

    private static bool IsLabelable(DomElement element) => element.LocalName switch
    {
        "button" or "meter" or "output" or "progress" or "select" or "textarea" => true,
        "input" => DomFormControls.InputType(element) != "hidden",
        _ => false,
    };

    private static (PageFormOption[] Options, int SelectedOption, bool Multiple, int SelectRows) SelectState(
        DomElement element, string kind, ref int optionCount)
    {
        var options = kind == "select" ? Options(element, ref optionCount) : Array.Empty<PageFormOption>();
        var selectedOption = Array.FindLastIndex(options, option => option.Selected && !option.Disabled);
        var multiple = kind == "select" && element.GetAttribute("multiple") is not null;
        // Multiple selects keep the compact popup unless an explicit size of 2..12 requests a bounded listbox.
        var requestedSelectRows = kind == "select" ? SelectSize(element.GetAttribute("size")) : 1;
        var selectRows = requestedSelectRows is >= 1 and <= 12 ? requestedSelectRows : 1;
        if (kind == "select" && !multiple && selectedOption < 0)
        { selectedOption = Array.FindIndex(options, option => !option.Disabled); }
        if (kind == "select" && !multiple && selectedOption >= 0)
        { options = options.Select((option, optionIndex) => option with { Selected = optionIndex == selectedOption }).ToArray(); }
        return (options, selectedOption, multiple, selectRows);
    }

    [SuppressMessage("Sonar", "S107:Methods should not have too many parameters", Justification = "This private construction boundary transfers the fully validated, context-coupled form metadata without introducing mutable intermediate state.")]
    [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit form-control literals mirror the bounded metadata contract assembled by this method.")]
    private static PageFormControl CreateControl(DomElement element, int formIndex, string kind, string name,
        string value, string label, string? pattern, bool text, int minLength, int beforeLink, PageLinkRect? rect,
        double? minimum, double? maximum, double? step, bool stepAny, PageFormOption[] options, string placeholder,
        string? submitterAction, string? submitterActionError, bool? submitterTarget, string? submitterTargetName,
        string? submitterTargetError,
        int textareaWrapColumns, bool textareaWrapHard, int selectRows) =>
        new(formIndex, kind, name, value, label, pattern,
            element.GetAttribute("disabled") is not null || IsDisabledByFieldset(element),
            (text || kind is "date" or "time" or "datetime-local" or "month" or "week") && element.GetAttribute("readonly") is not null,
            (text || kind is "checkbox" or "radio" or "select" or "date" or "time" or "datetime-local" or "month" or "week") && element.GetAttribute("required") is not null,
            minLength, text && kind != "number" ? MaxLength(element.GetAttribute("maxlength")) : -1, beforeLink,
            rect, kind is "checkbox" or "radio" && element.GetAttribute("checked") is not null, minimum, maximum,
            step, stepAny)
        {
            Options = options,
            Multiple = (kind is "email" or "select") && element.GetAttribute("multiple") is not null,
            Placeholder = placeholder,
            FormNoValidate = (kind is "submit" or "button") && element.GetAttribute("formnovalidate") is not null,
            FormAction = submitterAction,
            FormActionError = submitterActionError,
            FormTargetOpenInNewTab = submitterTarget,
            FormTargetName = submitterTargetName,
            FormTargetError = submitterTargetError,
            TextareaWrapColumns = textareaWrapColumns,
            TextareaWrapHard = textareaWrapHard && textareaWrapColumns > 0,
            SelectRows = selectRows
        };

    private static string? Dirname(DomElement element, string kind, int formIndex, Action<int, string> reject)
    {
        if (element.GetAttribute("dirname") is not { } name) { return null; }
        if (name.Length > RendererProtocol.MaxTextCharacters)
        { throw new PageNavigationException("Renderer form dirname text limit exceeded."); }
        if (name.Length == 0 || kind is not ("text" or "search" or "email" or "tel" or "url" or "password" or "textarea"))
        {
            reject(formIndex, "dirname requires a nonempty name on a supported text-like input or textarea");
            return null;
        }
        // Do not approximate inherited/automatic bidi, even on controls omitted from layout.
        foreach (var ancestor in Ancestors(element).Prepend(element))
        {
            var direction = ancestor.GetAttribute("dir");
            if (direction?.Equals("rtl", StringComparison.OrdinalIgnoreCase) == true
                || direction?.Equals("auto", StringComparison.OrdinalIgnoreCase) == true
                || ancestor.LocalName is "bdi" or "bdo")
            {
                reject(formIndex, "dirname directionality requires supported LTR scope (no rtl/auto/bdi/bdo)");
                return null;
            }
        }
        return name;
    }

    [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit control and attribute literals make unsupported form semantics visible at their local validation point.")]
    private static void RejectUnsupportedAttributes(DomElement element, string kind, int formIndex,
        Action<int, string> reject)
    {
        if (kind is "text" or "search" or "email" or "tel" or "url" or "password" or "number")
        {
            foreach (var name in TextOnlyAttributes)
            {
                if (element.GetAttribute(name) is not null) { reject(formIndex, $"text field attribute {name}"); }
            }
            if (kind != "email" && element.GetAttribute("multiple") is not null)
            { reject(formIndex, "text field attribute multiple"); }
        }
        if (kind == "select" && SelectSize(element.GetAttribute("size")) is var displaySize
            && (displaySize > 12 || element.GetAttribute("multiple") is null && displaySize < 1))
        { reject(formIndex, "select display size outside the supported 1..12 rows"); }
        if (kind is "date" or "time" or "datetime-local" or "month" or "week")
        {
            foreach (var attribute in new[] { "pattern", "minlength", "maxlength", "list", "multiple", "dirname" })
            { if (element.GetAttribute(attribute) is not null) { reject(formIndex, $"{kind} {attribute}"); } }
            if (kind == "datetime-local" && element.GetAttribute("placeholder") is not null)
            { reject(formIndex, "datetime-local placeholder"); }
        }
        if (kind is "number" or "range")
        {
            if (element.GetAttribute("multiple") is not null) { reject(formIndex, $"{kind} multiple"); }
            foreach (var attribute in new[] { "pattern", "minlength", "maxlength", "list" })
            { if (element.GetAttribute(attribute) is not null) { reject(formIndex, $"{kind} {attribute}"); } }
        }
        if (kind != "color") { return; }
        foreach (var attribute in new[] { "pattern", "minlength", "maxlength", "list", "multiple", "dirname", "min", "max", "step", "placeholder", "readonly", "required" })
        { if (element.GetAttribute(attribute) is not null) { reject(formIndex, $"color {attribute}"); } }
    }

    [SuppressMessage("Sonar", "S1192:String literals should not be duplicated", Justification = "The explicit numeric-control literals define the finite supported constraint subset at this validation boundary.")]
    private static (double? Minimum, double? Maximum, double? Step, bool StepAny, string? Value) NumericConstraints(
        DomElement element, string kind, string? value, int formIndex, Action<int, string> reject)
    {
        var range = kind == "range";
        var minimum = kind == "date" ? DateBound(element.GetAttribute("min"))
            : kind == "time" ? TimeBound(element.GetAttribute("min"))
            : kind == "datetime-local" ? DateTimeLocalBound(element.GetAttribute("min"))
            : kind == "month" ? MonthBound(element.GetAttribute("min"))
            : kind == "week" ? WeekBound(element.GetAttribute("min"))
            : kind == "number" ? NumberBound(element.GetAttribute("min"))
            : range ? NumberBound(element.GetAttribute("min")) ?? 0 : null;
        var maximum = kind == "date" ? DateBound(element.GetAttribute("max"))
            : kind == "time" ? TimeBound(element.GetAttribute("max"))
            : kind == "datetime-local" ? DateTimeLocalBound(element.GetAttribute("max"))
            : kind == "month" ? MonthBound(element.GetAttribute("max"))
            : kind == "week" ? WeekBound(element.GetAttribute("max"))
            : kind == "number" ? NumberBound(element.GetAttribute("max"))
            : range ? NumberBound(element.GetAttribute("max")) ?? 100 : null;
        var stepAny = (kind is "number" or "range" or "date" or "time" or "datetime-local" or "month" or "week")
            && element.GetAttribute("step")?.Equals("any", StringComparison.OrdinalIgnoreCase) == true;
        double? step = kind is not ("number" or "range" or "date" or "time" or "datetime-local" or "month" or "week") || stepAny ? null
            : NumberBound(element.GetAttribute("step")) is { } parsedStep && parsedStep > 0
                ? kind is "time" or "datetime-local" ? parsedStep * 1000 : parsedStep
                : kind is "time" or "datetime-local" ? 60_000 : 1;
        if (minimum is { } min && maximum is { } max && min > max)
        {
            reject(formIndex, $"{kind} minimum exceeds maximum");
            if (range) { maximum = minimum; }
        }
        if (!range) { return (minimum, maximum, step, stepAny, value); }
        var lower = minimum!.Value;
        var upper = maximum!.Value;
        var initial = FormNumber.TryParse(value ?? "", out var parsed) ? parsed : lower / 2 + upper / 2;
        initial = Math.Clamp(initial, lower, upper);
        if (!stepAny && step is { } rangeStep)
        {
            var quotient = (initial - lower) / rangeStep;
            if (double.IsFinite(quotient) && Math.Abs(quotient) <= 1_000_000_000_000d)
            {
                var snapped = lower + Math.Floor(quotient + 0.5) * rangeStep;
                if (snapped > upper) { snapped = lower + Math.Floor(quotient) * rangeStep; }
                initial = Math.Clamp(snapped, lower, upper);
            }
            else { reject(formIndex, "range step precision limit"); initial = lower; }
        }
        return (minimum, maximum, step, stepAny, initial.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
    }

    private static (string Action, string? Error) Form(DomElement form, BrowserUrl url, BrowserUrl baseUrl)
    {
        var method = form.GetAttribute("method")?.ToLowerInvariant();
        if (method is "post" or "dialog")
        { return ("", $"Unsupported form method: {method} (only GET submission is implemented)."); }
        if (form.GetAttribute("enctype") is { } enctype && !enctype.Equals("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            && (enctype.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase) || enctype.Equals("text/plain", StringComparison.OrdinalIgnoreCase)))
        { return ("", $"Unsupported form enctype: {enctype}."); }
        if (form.GetAttribute("accept-charset") is { } charset
            && !charset.Split([' ', '\t', '\n', '\f', '\r'], StringSplitOptions.RemoveEmptyEntries)
                .All(label => Utf8Labels.Contains(label.ToLowerInvariant())))
        { return ("", "Unsupported form accept-charset: only UTF-8 labels are implemented."); }
        var raw = form.GetAttribute("action");
        if (raw is { Length: > RendererProtocol.MaxTextCharacters }) { return ("", "Form action URL limit exceeded."); }
        var parsed = string.IsNullOrEmpty(raw) ? url : BrowserUrl.ParseResult(raw, baseUrl).Url;
        if (parsed is null) { return ("", "Invalid form action URL."); }
        if (parsed.Protocol is not ("http:" or "https:" or "file:" or "data:"))
        { return ("", $"Unsupported form action URL scheme: {parsed.Protocol}"); }
        if (parsed.Href.Length > RendererProtocol.MaxTextCharacters) { return ("", "Form action URL limit exceeded."); }
        return (parsed.Href, null);
    }

    private static (string? Action, string? Error) SubmitterAction(DomElement element, BrowserUrl documentUrl, BrowserUrl baseUrl)
    {
        if (element.GetAttribute("formaction") is not { } raw) { return (null, null); }
        if (raw.Length > RendererProtocol.MaxTextCharacters)
        { throw new PageNavigationException("Submitter formaction URL limit exceeded."); }
        var action = string.IsNullOrEmpty(raw) ? documentUrl : BrowserUrl.ParseResult(raw, baseUrl).Url;
        if (action is null) { return (null, "Invalid submitter formaction URL."); }
        if (action.Protocol is not ("http:" or "https:" or "file:" or "data:"))
        { return (null, $"Unsupported submitter formaction URL scheme: {action.Protocol}"); }
        if (action.Href.Length > RendererProtocol.MaxTextCharacters)
        { throw new PageNavigationException("Submitter formaction URL limit exceeded."); }
        return (action.Href, null);
    }

    private static string? BaseTarget(IReadOnlyList<DomElement> elements, CancellationToken cancellationToken)
    {
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName == "base" && element.GetAttribute("target") is { } target) { return target; }
        }
        return null;
    }

    private static BrowserUrl BaseUrl(IReadOnlyList<DomElement> elements, BrowserUrl fallback,
        CancellationToken cancellationToken)
    {
        foreach (var element in elements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (element.LocalName != "base" || element.GetAttribute("href") is not { } href) { continue; }
            if (href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer base URL limit exceeded."); }
            var parsed = BrowserUrl.ParseResult(href, fallback).Url;
            if (parsed is null || parsed.Protocol is "data:" or "javascript:") { return fallback; }
            if (parsed.Href.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Renderer base URL limit exceeded."); }
            return parsed;
        }
        return fallback;
    }

    private static bool IsCurrentTarget(string target) => target.All(character => character <= 0x7f)
        && (target.Equals("_self", StringComparison.OrdinalIgnoreCase)
            || target.Equals("_parent", StringComparison.OrdinalIgnoreCase)
            || target.Equals("_top", StringComparison.OrdinalIgnoreCase));

    private static (bool OpenInNewTab, string? TargetName, string? Error) Target(string? target, string attribute)
    {
        target = target?.Trim(AsciiWhitespace);
        if (string.IsNullOrEmpty(target) || IsCurrentTarget(target)) { return (false, null, null); }
        if (target.All(character => character <= 0x7f) && target.Equals("_blank", StringComparison.OrdinalIgnoreCase))
        { return (true, null, null); }
        if (target.All(character => character <= 0x7f) && target.IndexOfAny(AsciiWhitespace) < 0)
        { return (false, target, null); }
        return (false, null, $"Unsupported form {attribute}: only ASCII targets are implemented in this subset.");
    }

    private static string? Kind(DomElement element) => element.LocalName switch
    {
        "input" => DomFormControls.InputType(element) is var type && type is "text" or "search" or "email" or "tel" or "url" or "password" or "date" or "time" or "datetime-local" or "month" or "week" or "number" or "range" or "color" or "checkbox" or "radio" or "hidden" or "submit" or "reset" ? type : type == "button" ? "inert" : null,
        "button" => DomFormControls.ButtonType(element) switch
        {
            "submit" => "button",
            "reset" => "reset",
            "button" => "inert",
            _ => null,
        },
        "textarea" => "textarea",
        "select" => "select",
        _ => null,
    };

    private static int? TextareaColumns(string? value)
    {
        if (value is null) { return null; }
        var text = value.Trim(' ', '\t', '\n', '\f', '\r');
        if (text.Length == 0 || text.Any(character => !char.IsAsciiDigit(character))
            || !int.TryParse(text, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var columns) || columns is < 1 or > 128)
        { return null; }
        return columns;
    }

    private static double? DateBound(string? value) => value is not null && FormDate.TryGetDayNumber(value, out var dayNumber)
        ? dayNumber : null;

    private static double? TimeBound(string? value) => value is not null && FormTime.TryGetMilliseconds(value, out var milliseconds)
        ? milliseconds : null;

    private static double? MonthBound(string? value) => value is not null && FormMonth.TryGetMonthNumber(value, out var monthNumber)
        ? monthNumber : null;

    private static double? DateTimeLocalBound(string? value) => value is not null && FormDateTimeLocal.TryGetMilliseconds(value, out var milliseconds)
        ? milliseconds : null;

    private static double? WeekBound(string? value) => value is not null && FormWeek.TryGetWeekNumber(value, out var weekNumber)
        ? weekNumber : null;

    private static int SelectSize(string? value)
    {
        if (value is null) { return 1; }
        var text = value.TrimStart(' ', '\t', '\n', '\f', '\r');
        var negative = text.StartsWith('-');
        var explicitPlus = text.StartsWith('+');
        var position = explicitPlus || negative ? 1 : 0;
        var end = position;
        while (end < text.Length && char.IsAsciiDigit(text[end])) { end++; }
        if (end == position || negative) { return 1; }
        var rows = 0;
        foreach (var character in text[position..end])
        {
            rows = rows * 10 + character - '0';
            if (rows > 12) { return 13; }
        }
        if (explicitPlus && rows > 1) { return 13; }
        return rows;
    }

    private static PageFormOption[] Options(DomElement select, ref int total)
    {
        var options = new List<(DomElement Option, string GroupLabel, bool GroupDisabled)>();
        foreach (var child in select.ChildNodes.OfType<DomElement>())
        {
            if (child.LocalName == "option")
            {
                options.Add((child, "", false));
                continue;
            }
            if (child.LocalName != "optgroup")
            { throw new PageNavigationException("Only option and optgroup children are supported in select controls."); }
            var groupLabel = child.GetAttribute("label") ?? "";
            var groupDisabled = child.GetAttribute("disabled") is not null;
            foreach (var option in child.ChildNodes.OfType<DomElement>())
            {
                if (option.LocalName != "option")
                { throw new PageNavigationException("Only option children are supported in optgroup elements."); }
                options.Add((option, groupLabel, groupDisabled));
            }
        }
        if ((long)total + options.Count > RendererProtocol.MaxSelectOptions)
        { throw new PageNavigationException("Select option count limit exceeded."); }
        total += options.Count;
        var result = new PageFormOption[options.Count];
        for (var index = 0; index < options.Count; index++)
        {
            var (option, groupLabel, groupDisabled) = options[index];
            var text = OptionText(option.TextContent ?? "");
            var value = option.GetAttribute("value") ?? text;
            var optionLabel = option.GetAttribute("label") ?? text;
            var label = groupLabel.Length == 0 ? optionLabel : $"{groupLabel}: {optionLabel}";
            if (value.Length > RendererProtocol.MaxTextCharacters || label.Length > RendererProtocol.MaxTextCharacters)
            { throw new PageNavigationException("Select option text limit exceeded."); }
            result[index] = new(value, label, groupDisabled || option.GetAttribute("disabled") is not null,
                option.GetAttribute("selected") is not null);
        }
        return result;
    }

    private static string OptionText(string value) =>
        string.Join(' ', value.Split(AsciiWhitespace, StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizeTextArea(string value) =>
        value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    internal static bool IsDisabledByFieldset(DomElement element)
    {
        foreach (var fieldset in Ancestors(element))
        {
            if (fieldset.LocalName != "fieldset" || fieldset.GetAttribute("disabled") is null) { continue; }
            var firstLegend = fieldset.ChildNodes.OfType<DomElement>().FirstOrDefault(child => child.LocalName == "legend");
            if (firstLegend is null || !IsDescendantOf(element, firstLegend)) { return true; }
        }
        return false;
    }

    private static bool IsDescendantOf(DomElement element, DomElement ancestor)
    {
        for (DomNode? node = element; node is not null; node = node.ParentNode)
        {
            if (ReferenceEquals(node, ancestor)) { return true; }
        }
        return false;
    }

    private static DomElement? Owner(DomElement element, IReadOnlyDictionary<string, DomElement> firstElementById)
    {
        if (element.GetAttribute("form") is { } formId)
        {
            return formId.Length > 0 && firstElementById.TryGetValue(formId, out var target) && target.LocalName == "form"
                ? target : null;
        }
        return Ancestors(element).FirstOrDefault(ancestor => ancestor.LocalName == "form");
    }

    private static IEnumerable<DomElement> Ancestors(DomElement element)
    {
        for (var node = element.ParentNode; node is not null; node = node.ParentNode)
        {
            if (node is DomElement parent) { yield return parent; }
        }
    }

    private static double? NumberBound(string? value) =>
        value is not null && FormNumber.TryParse(value, out var number) ? number : null;

    // Spec: html; https://html.spec.whatwg.org/multipage/common-microsyntaxes.html#valid-floating-point-number
    private static int MinLength(string? value)
    {
        if (value is null) { return -1; }
        var text = value.TrimStart(' ', '\t', '\n', '\f', '\r');
        if (text.StartsWith('+')) { text = text[1..]; }
        var digits = text.TakeWhile(char.IsAsciiDigit).Count();
        if (digits == 0) { return -1; }
        if (!int.TryParse(text.AsSpan(0, digits), out var parsed)) { return RendererProtocol.MaxTextCharacters + 1; }
        return parsed;
    }

    // Spec: html; https://html.spec.whatwg.org/multipage/common-microsyntaxes.html#rules-for-parsing-non-negative-integers
    private static int MaxLength(string? value)
    {
        if (value is null) { return -1; }
        var text = value.TrimStart(' ', '\t', '\n', '\f', '\r');
        var negative = text.StartsWith('-');
        if (negative || text.StartsWith('+')) { text = text[1..]; }
        var digits = text.TakeWhile(char.IsAsciiDigit).Count();
        if (digits == 0) { return -1; }
        return !int.TryParse(text.AsSpan(0, digits), out var parsed) || negative && parsed != 0 ? -1 : parsed;
    }
}
