using System.Runtime.CompilerServices;
using VisualWeb.Core.Url;
using VisualWeb.Engine.Dom;
using VisualWeb.Ipc.Contracts;
using Xunit;

namespace VisualWeb.Browser.Tests;

public sealed class ButtonClickEventTests
{
    private static string FontPath => Path.Combine(AppContext.BaseDirectory, "Data", "NotoSans.ttf");
    private static string RendererPath => Path.Combine(AppContext.BaseDirectory, "Renderer", "VisualWeb.Renderer.dll");
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private static readonly PageViewport Viewport = new(200, 200, 1);
    private static IPageRenderer Renderer(bool process, bool scripts) => process
        ? new ProcessPageRenderer(RendererPath, FontPath, executeInlineScripts: scripts)
        : new StaticPageRenderer(FontPath, 100000, scripts);
    private static LoadedPage Document(string html) => new(BrowserUrl.Parse("https://example.com/start"), html, 200, []);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SubmitActivationHonorsValidationOverrides(bool process, bool submitterOverride)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f {{(submitterOverride ? "" : "novalidate")}}>
              <input name=value required><button {{(submitterOverride ? "formnovalidate" : "")}}>Go</button>
            </form>
            <script>
            document.getElementById('f').addEventListener('submit', e => {
                e.preventDefault(); document.title='submitted';
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "button").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "submitted" || tab.Error is not null || source.Requests.Count > 1);
        Assert.Null(tab.Error);
        Assert.Equal("submitted", tab.Title);
        Assert.Single(source.Requests);
    }

    [Theory]
    [InlineData(false, "click")]
    [InlineData(true, "click")]
    [InlineData(false, "submit")]
    [InlineData(true, "submit")]
    [InlineData(false, "none")]
    [InlineData(true, "none")]
    public void SubmitActivationDispatchesOrderedEventsAndUsesFinalState(bool process, string cancel)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f action="/result"><input id=field name=value value=initial required><button id=go>Go</button></form>
            <script>
            let log=[];
            document.getElementById('go').addEventListener('click', e => {
                log.push('click:'+e.isTrusted+':'+e.bubbles+':'+e.cancelable+':'+e.composed);
                document.getElementById('field').value='clicked';
                if ('{{cancel}}' === 'click') e.preventDefault();
                document.title=log.join(',');
            });
            document.getElementById('f').addEventListener('submit', e => {
                log.push('submit:'+e.isTrusted+':'+e.bubbles+':'+e.cancelable+':'+e.composed);
                document.getElementById('field').value='submitted';
                if ('{{cancel}}' === 'submit') e.preventDefault();
                document.title=log.join(',');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "button").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null || source.Requests.Count > 1);
        Assert.Null(tab.Error);
        var expected = "click:true:true:true:true"
            + (cancel == "click" ? "" : ",submit:true:true:true:false");
        Assert.Equal(expected, tab.Title);
        if (cancel == "none")
        {
            PumpUntil(controller, () => source.Requests.Count > 1 || tab.Error is not null);
            Assert.Null(tab.Error);
            Assert.Equal("https://example.com/result?value=submitted", source.Requests[1].Url.Href);
        }
        else
        {
            Assert.Single(source.Requests);
            Assert.Equal(cancel == "click" ? "clicked" : "submitted", controller.FormControlValue(tab.Id, 0));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void SubmitValidationRunsAfterClickAndBeforeSubmit(bool process, bool fillInClick)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=field name=value required><button id=go>Go</button></form>
            <script>
            document.getElementById('go').addEventListener('click', () => {
                {{(fillInClick ? "document.getElementById('field').value='fixed';" : "")}}
                document.title='clicked';
            });
            document.getElementById('f').addEventListener('submit', e => {
                e.preventDefault(); document.title='submitted';
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "button").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "submitted" || tab.Error is not null || source.Requests.Count > 1);
        Assert.Single(source.Requests);
        if (fillInClick)
        {
            Assert.Null(tab.Error);
            Assert.Equal("submitted", tab.Title);
            Assert.Equal("fixed", controller.FormControlValue(tab.Id, 0));
        }
        else
        {
            Assert.Contains("required", tab.Error);
            Assert.NotEqual("submitted", tab.Title);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SubmitListenerFailureKeepsPublishedFrame(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input name=value value=initial><button>Go</button></form>
            <script>
            document.getElementById('f').addEventListener('submit', () => {
                document.title='unpublished'; throw Error('failure');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var previous = controller.Page(tab.Id)!;
        var button = previous.FormControls.Single(c => c.Kind == "button").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null || source.Requests.Count > 1);
        Assert.NotNull(tab.Error);
        Assert.Single(source.Requests);
        Assert.Same(previous, controller.Page(tab.Id));
        Assert.Equal("Start", tab.Title);
    }

    [Theory]
    [InlineData(false, "none", "click:true:true:true,reset:true:true:true", "initial")]
    [InlineData(true, "none", "click:true:true:true,reset:true:true:true", "initial")]
    [InlineData(false, "click", "click:true:true:true", "edited")]
    [InlineData(true, "click", "click:true:true:true", "edited")]
    [InlineData(false, "reset", "click:true:true:true,reset:true:true:true", "handler")]
    [InlineData(true, "reset", "click:true:true:true,reset:true:true:true", "handler")]
    public void ResetActivationDispatchesEventsAndHonorsCancellation(bool process, string cancel,
        string expectedEvents, string expectedValue)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=field value=initial><button type=reset id=go>Reset</button></form>
            <script>
            let events=[];
            document.getElementById('go').addEventListener('click', e => {
                events.push('click:'+e.isTrusted+':'+e.bubbles+':'+e.cancelable);
                if ('{{cancel}}' === 'click') e.preventDefault();
                document.title=events.join(',');
            });
            document.addEventListener('reset', e => {
                events.push('reset:'+e.isTrusted+':'+e.bubbles+':'+e.cancelable);
                if ('{{cancel}}' === 'reset') {
                    document.getElementById('field').value='handler';
                    e.preventDefault();
                }
                document.title=events.join(',');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal(expectedEvents, tab.Title);
        Assert.Equal(expectedValue, controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextEditsDispatchInputAndCommittedChangeWithStateDeltas(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=field value=start><input id=mirror value=original><button id=next type=button>Next</button>
            <script>
            const field=document.getElementById('field'), mirror=document.getElementById('mirror');
            const log=[];
            field.addEventListener('input',e=>{
                log.push(`input:${e.isTrusted}:${e.bubbles}:${e.cancelable}:${field.value}`);
                mirror.value='from-input'; document.title=log.join('|');
            });
            field.addEventListener('change',e=>{
                log.push(`change:${e.isTrusted}:${e.bubbles}:${e.cancelable}:${field.value}`);
                document.title=log.join('|');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var original = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(original, controller.Page(tab.Id)) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        PumpUntil(controller, () => tab.Title.StartsWith("input:", StringComparison.Ordinal) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal("from-input", controller.FormControlValue(tab.Id, 1));
        Assert.Equal("input:true:true:false:edited", tab.Title);

        var focusedPage = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 2));
        PumpUntil(controller, () => tab.Title.Contains("|change:", StringComparison.Ordinal) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal("input:true:true:false:edited|change:true:true:false:edited", tab.Title);
        Assert.NotSame(focusedPage, controller.Page(tab.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckableAndSelectEditsDispatchInputThenChange(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,select{display:block;height:20px}</style>
            <input id=check type=checkbox>
            <select id=choice><option value=a>A</option><option value=b>B</option></select>
            <script>
            const log=[], check=document.getElementById('check'), choice=document.getElementById('choice');
            for (const [name,control,value] of [['check',check,()=>check.checked],['select',choice,()=>choice.value]]) {
                for (const type of ['input','change']) control.addEventListener(type,e=>{
                    log.push(`${name}-${type}:${e.isTrusted}:${e.bubbles}:${e.cancelable}:${value()}`);
                    document.title=log.join('|');
                });
            }
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var page = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(page, controller.Page(tab.Id)) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        PumpUntil(controller, () => tab.Title.Contains("check-change:", StringComparison.Ordinal) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal("check-input:true:true:false:true|check-change:true:true:false:true", tab.Title);
        Assert.True(controller.FocusControl(tab.Id, 1));
        controller.Pump(_ => Viewport);
        Assert.True(controller.SelectOptionFromPointer(tab.Id, 1, 1));
        PumpUntil(controller, () => tab.Title.Contains("select-change:", StringComparison.Ordinal) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal("check-input:true:true:false:true|check-change:true:true:false:true|select-input:true:true:false:b|select-change:true:true:false:b",
            tab.Title);
        Assert.Equal(1, controller.SelectedOptionIndex(tab.Id, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QueuedInputEventsRetainEditOrderAndPriorScriptDeltas(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input{display:block;height:20px}</style>
            <input id=field><input id=mirror>
            <script>
            const field=document.getElementById('field'), mirror=document.getElementById('mirror'), values=[];
            field.addEventListener('input',()=>{
                mirror.value=field.value; values.push(field.value+':'+mirror.value);
                document.title=values.join('|');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var original = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(original, controller.Page(tab.Id)) || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        controller.InsertFormText(tab.Id, "a");
        controller.InsertFormText(tab.Id, "b");
        PumpUntil(controller, () => tab.Title == "a:a|ab:ab" || tab.Error is not null);
        Assert.True(tab.Error is null, tab.Error);
        Assert.Equal("a:a|ab:ab", tab.Title);
        Assert.Equal("ab", controller.FormControlValue(tab.Id, 0));
        Assert.Equal("ab", controller.FormControlValue(tab.Id, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FormInputListenerFailureKeepsPublishedFrameAndEditedValue(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input{display:block;height:20px}</style>
            <input id=field value=initial>
            <script>document.getElementById('field').addEventListener('input',()=>{document.title='unpublished';throw Error('failure')});</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var previous = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(previous, controller.Page(tab.Id)) || tab.Error is not null);
        Assert.Null(tab.Error);
        previous = controller.Page(tab.Id)!;
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        PumpUntil(controller, () => tab.Error is not null);
        Assert.NotNull(tab.Error);
        Assert.Same(previous, controller.Page(tab.Id));
        Assert.Equal("Start", tab.Title);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetUsesOwnerAfterClickAndIgnoresControlsMovedDuringReset(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=a><input id=x value=one><button id=go type=reset>Reset</button></form>
            <form id=b><input id=y value=two><input id=z value=three></form>
            <script>
            document.getElementById('go').addEventListener('click', () =>
                document.getElementById('go').setAttribute('form','b'));
            document.getElementById('b').addEventListener('reset', () => {
                document.getElementById('z').setAttribute('form','a');
                document.title='reset-b';
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        foreach (var index in new[] { 0, 2, 3 })
        {
            Assert.True(controller.FocusControl(tab.Id, index));
            controller.SelectAllFormControl(tab.Id);
            controller.InsertFormText(tab.Id, "edited");
        }
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "reset-b" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
        Assert.Equal("two", controller.FormControlValue(tab.Id, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetListenerFailureKeepsPublishedFrameAndEdits(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=field value=initial><button type=reset>Reset</button></form>
            <script>document.getElementById('f').addEventListener('reset', () => {
                document.title='unpublished'; document.getElementById('field').value='changed';
                throw new Error('failure');
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var previous = controller.Page(tab.Id);
        var button = previous!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);
        Assert.NotNull(tab.Error);
        Assert.Equal(previous.FormControls.Select(control => control.ControlId),
            controller.Page(tab.Id)!.FormControls.Select(control => control.ControlId));
        Assert.Equal("Start", tab.Title);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusedResetRestoresAllShellOwnedStateAndOverridesListenerState(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,select,button{display:block;height:20px} textarea{width:150px;height:40px}</style>
            <form id=f><input id=x value=original><input type=checkbox checked>
            <input type=range min=1 max=9 step=2 value=5>
            <select><option>One</option><option>Two</option></select>
            <textarea>initial</textarea><button type=reset>Reset</button></form>
            <script>document.getElementById('f').addEventListener('reset', () => {
                document.getElementById('x').value='listener'; document.title='reset';
            });</script>
            """));
        var viewport = new PageViewport(250, 300, 1);
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null, viewport);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        Assert.True(controller.FocusControl(tab.Id, 1));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        Assert.True(controller.FocusControl(tab.Id, 2));
        Assert.True(controller.AdjustFocusedRange(tab.Id, 1));
        Assert.True(controller.FocusControl(tab.Id, 3));
        Assert.True(controller.SelectOptionFromPointer(tab.Id, 3, 1));
        Assert.True(controller.FocusControl(tab.Id, 4),
            string.Join("; ", controller.Page(tab.Id)!.FormControls.Select(c => $"{c.Kind}:{c.Rect}")));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        Assert.True(controller.FocusControl(tab.Id, 5));
        Assert.True(controller.ActivateFocusedButton(tab.Id));
        PumpUntil(controller, () => tab.Title == "reset" || tab.Error is not null, viewport);
        Assert.Null(tab.Error);
        Assert.Equal("original", controller.FormControlValue(tab.Id, 0));
        Assert.True(controller.FormControlChecked(tab.Id, 1));
        Assert.Equal("5", controller.FormControlValue(tab.Id, 2));
        Assert.Equal(0, controller.SelectedOptionIndex(tab.Id, 3));
        Assert.Equal("initial", controller.FormControlValue(tab.Id, 4));
        Assert.Equal("https://example.com/start", tab.History.Current!.Href);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovedResetTargetDoesNotResetOrActivateReplacement(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input value=initial><button id=go type=reset>Reset</button></form>
            <script>
            const form=document.getElementById('f'), go=document.getElementById('go');
            form.addEventListener('reset',()=>document.title='wrong');
            go.addEventListener('click',()=>{
                form.removeChild(go);
                const replacement=document.createElement('button');
                replacement.setAttribute('type','reset'); replacement.textContent='Replacement';
                form.appendChild(replacement); document.title='clicked';
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("clicked", tab.Title);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacedControlDoesNotInheritResetStateFromOldIdentity(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=x value=original><button id=go type=reset>Reset</button></form>
            <script>const f=document.getElementById('f'), x=document.getElementById('x');
            f.addEventListener('reset',()=>{
                const replacement=document.createElement('input');
                replacement.setAttribute('value','replacement');
                f.insertBefore(replacement,x); f.removeChild(x); document.title='reset';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var oldId = controller.Page(tab.Id)!.FormControls[0].ControlId;
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "reset" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.NotEqual(oldId, controller.Page(tab.Id)!.FormControls[0].ControlId);
        Assert.Equal("replacement", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InputResetDispatchesEventsAndAppliesDefault(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input{display:block;height:20px}</style>
            <form id=f><input value=initial><input id=go type=reset></form>
            <script>let order='';
            document.getElementById('go').addEventListener('click',e=>order+='click:'+e.isTrusted+',');
            document.getElementById('f').addEventListener('reset',e=>document.title=order+'reset:'+e.isTrusted);
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("click:true,reset:true", tab.Title);
        Assert.Equal("initial", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetTargetLosingFormOwnerDispatchesNoReset(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input value=initial><button id=go type=reset>Reset</button></form>
            <script>const f=document.getElementById('f'), go=document.getElementById('go');
            f.addEventListener('reset',()=>document.title='wrong');
            go.addEventListener('click',()=>{go.setAttribute('form','missing'); document.title='clicked';});
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("clicked", tab.Title);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResetEventsShareOneInvocationBudget(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input value=initial><button id=go type=reset>Reset</button></form>
            <script>
            const go=document.getElementById('go'), form=document.getElementById('f');
            go.addEventListener('work',()=>{});
            function work(){for(let i=0;i<2100;i++)go.dispatchEvent(new Event('work'));}
            go.addEventListener('click',work);
            form.addEventListener('reset',()=>{document.title='unpublished';work();});
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);
        Assert.Equal("Start", tab.Title);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    [Fact]
    public void MalformedResetIdentitiesDoNotApplyAnyBrowserState()
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => new MalformedResetRenderer());
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form><input value=initial><button type=reset>Reset</button></form>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        var previous = controller.Page(tab.Id)!;
        var button = previous.FormControls.Single(c => c.Kind == "reset").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);
        Assert.Same(previous, controller.Page(tab.Id));
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
    }

    private sealed class MalformedResetRenderer : IPageRenderer
    {
        private readonly StaticPageRenderer inner = new(FontPath, 100000);
        public bool DispatchesLinkClicks => true;
        public Task<BrowserPage> RenderAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
            inner.RenderAsync(page, viewport, cancellationToken);
        public Task<BrowserPage> RenderRetainedAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
            inner.RenderRetainedAsync(page, viewport, cancellationToken);
        public Task<PageFormControlEventResult> DispatchResetClickAsync(Guid documentId, int focusTargetId,
            IReadOnlyList<PageFormControlState> states, CancellationToken cancellationToken) =>
            Task.FromResult(new PageFormControlEventResult(true, []) { ResetControlIds = [states[0].ControlId, states[0].ControlId] });
        public void CommitDocument(Guid documentId) => inner.CommitDocument(documentId);
        public void Dispose() => inner.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ButtonClickHydratesEditedStateAndPublishesScriptDeltas(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=field name=field value=initial><input id=check type=checkbox>
            <button id=go type=button>Go</button>
            <script>const field=document.getElementById('field'); let records=0;
            new MutationObserver(list=>records+=list.length).observe(field,{attributes:true});
            document.getElementById('go').addEventListener('click',()=>{
                const check=document.getElementById('check');
                document.title=field.value + ':' + check.checked + ':' + records;
                field.value='script'; check.checked=false;
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        Assert.True(controller.FocusControl(tab.Id, 1));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title != "Start" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("edited:true:0", tab.Title);
        Assert.Equal("script", controller.FormControlValue(tab.Id, 0));
        Assert.False(controller.FormControlChecked(tab.Id, 1));
        Assert.Equal("initial", controller.Page(tab.Id)!.FormControls[0].Value);
        Assert.False(controller.Page(tab.Id)!.FormControls[1].Checked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ButtonClickPreservesUntouchedBrowserOwnedFormState(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,select,button{display:block;height:20px}</style>
            <input id=field value=initial><input id=check type=checkbox>
            <select id=choice><option value=first>First</option><option value=second>Second</option></select>
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const added=document.createElement('input'); added.setAttribute('value','added');
                document.body.appendChild(added); document.title='clicked';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        Assert.True(controller.FocusControl(tab.Id, 1));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        Assert.True(controller.FocusControl(tab.Id, 2));
        Assert.True(controller.SelectOptionFromPointer(tab.Id, 2, 1));
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;

        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "clicked" || tab.Error is not null);

        Assert.Null(tab.Error);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 0));
        Assert.True(controller.FormControlChecked(tab.Id, 1));
        Assert.Equal(1, controller.SelectedOptionIndex(tab.Id, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ButtonClickAppliesDuplicateValueSelectDeltasAsOrderedSelection(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} select,button{display:block;height:20px}</style>
            <select id=choice multiple>
              <option id=first value=duplicate>First</option>
              <option id=second value=duplicate>Second</option>
              <option id=third value=other>Third</option>
            </select>
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('first').selected=true;
                document.getElementById('second').selected=true;
                document.getElementById('third').selected=true;
                const added=document.createElement('input'); added.setAttribute('value','added');
                document.body.appendChild(added);
                document.title='clicked';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;

        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "clicked" || tab.Error is not null);

        Assert.Null(tab.Error);
        Assert.Equal([0, 1, 2], controller.SelectedOptionIndices(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MalformedRadioDeltaDoesNotPublishOrMutateBrowserState(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=field value=initial>
            <form><input id=a type=radio name=group checked><input id=b type=radio name=group>
            <button id=go type=button>Go</button></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const b=document.getElementById('b');
                b.setAttribute('name','temporary'); b.checked=true; b.setAttribute('name','group');
                const added=document.createElement('input'); document.body.insertBefore(added,document.getElementById('field'));
                document.title='must-not-publish';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "browser-edit");
        var previous = controller.Page(tab.Id)!;
        var button = previous.FormControls.Single(control => control.Kind == "inert").Rect!;

        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);

        Assert.NotNull(tab.Error);
        Assert.Equal(previous.FormControls.Select(control => control.ControlId),
            controller.Page(tab.Id)!.FormControls.Select(control => control.ControlId));
        Assert.Equal("Start", tab.Title);
        Assert.Equal("browser-edit", controller.FormControlValue(tab.Id, 0));
        Assert.True(controller.FormControlChecked(tab.Id, 1));
        Assert.False(controller.FormControlChecked(tab.Id, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompatibleRadioDeltasAllowZeroOrOneCheckedMembers(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <form><input id=a type=radio name=group checked><input id=b type=radio name=group>
            <button id=go type=button>Go</button></form>
            <script>let clicks=0; document.getElementById('go').addEventListener('click',()=>{
                const a=document.getElementById('a'),b=document.getElementById('b');
                if(++clicks===1){a.checked=false;b.checked=false;document.title='zero';}
                else {b.checked=true;document.title='one';}
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        for (var click = 0; click < 2; click++)
        {
            var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
            Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
            var expectedTitle = click == 0 ? "zero" : "one";
            PumpUntil(controller, () => tab.Title == expectedTitle || tab.Error is not null);
            Assert.Null(tab.Error);
            Assert.False(controller.FormControlChecked(tab.Id, 0));
            Assert.Equal(click == 1, controller.FormControlChecked(tab.Id, 1));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectValueBridgePreservesOrderedDuplicateOptionSelection(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} select,button{display:block;height:20px}</style>
            <select id=s><option id=first value=same>First</option><option id=second value=same selected>Second</option></select>
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const select=document.getElementById('s'), first=document.getElementById('first'),
                      second=document.getElementById('second');
                const before=select.value+':'+first.selected+':'+second.selected;
                select.value='same'; const after=first.selected+':'+second.selected;
                second.selected=true; document.title=before+'|'+after;
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.Equal(1, controller.ActiveSelectOptionIndex(tab.Id, 0));
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "same:false:true|true:false" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal(1, controller.ActiveSelectOptionIndex(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReorderedSelectOptionsDiscardScriptSelectionDeltaByOptionIdentity(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} select,button{display:block;height:20px}</style>
            <select id=s><option id=first value=one selected>One</option><option id=second value=two>Two</option></select>
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const select=document.getElementById('s'), first=document.getElementById('first');
                select.value='two'; select.appendChild(first); document.title=select.value;
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "two" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal(1, controller.ActiveSelectOptionIndex(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextAndTextareaValueSettersSanitizeWithoutChangingDefaults(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,textarea,button{display:block;height:20px}</style>
            <input id=i value=base><textarea id=t>old</textarea><button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('i').value='a\r\nb';
                document.getElementById('t').value='a\r\nb\rc'; document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("ab", controller.FormControlValue(tab.Id, 0));
        Assert.Equal("a\nb\nc", controller.FormControlValue(tab.Id, 1));
        Assert.Equal("base", controller.Page(tab.Id)!.FormControls[0].Value);
        Assert.Equal("old", controller.Page(tab.Id)!.FormControls[1].Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RemovedControlDeltasAreDiscardedWithoutTransferringToReplacement(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=field name=field value=old><button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const field=document.getElementById('field'); field.value='stale'; field.remove();
                const replacement=document.createElement('input'); replacement.setAttribute('name','field');
                replacement.setAttribute('value','replacement'); document.body.appendChild(replacement);
                document.title=field.value+' detached';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var before = controller.Page(tab.Id);
        var button = before!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "stale detached" || tab.Error is not null);
        Assert.Null(tab.Error);
        var replacementIndex = controller.Page(tab.Id)!.FormControls.ToList().FindIndex(control => control.Name == "field");
        Assert.Equal("replacement", controller.FormControlValue(tab.Id, replacementIndex));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedRadioMembershipDiscardsTheWholeGroupDelta(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=a type=radio name=g checked><input id=b type=radio name=g>
            <button id=go type=button>Go</button></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('b').checked=true;
                const added=document.createElement('input'); added.setAttribute('type','radio'); added.setAttribute('name','g');
                document.getElementById('f').appendChild(added); document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        var controls = controller.Page(tab.Id)!.FormControls;
        Assert.True(controller.FormControlChecked(tab.Id, controls.ToList().FindIndex(control => control.Kind == "radio" && control.Name == "g")));
        Assert.False(controller.FormControlChecked(tab.Id, controls.ToList().FindIndex(control => control.Kind == "radio" && control.Name == "g" && !control.Checked)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RadioCheckedSetterUsesMembershipAtTheTimeOfAssignment(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form><input id=a type=radio name=g checked><input id=b type=radio name=g>
            <button id=go type=button>Go</button></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const a=document.getElementById('a'),b=document.getElementById('b');
                b.checked=true; b.setAttribute('name','other'); a.checked=true;
                document.title=a.checked+':'+b.checked;
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "true:true" || tab.Error is not null);
        Assert.Null(tab.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaximumLengthRadioNameHasBoundedStableGroupMetadata(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        var radioName = new string('g', RendererProtocol.MaxTextCharacters);
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title>
            <style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=a type=radio name="{{radioName}}" checked><input id=b type=radio name="{{radioName}}">
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('b').checked=true; document.title='clicked';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var button = controller.Page(tab.Id)!.FormControls.Single(control => control.Kind == "inert").Rect!;

        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "clicked" || tab.Error is not null);

        Assert.Null(tab.Error);
        Assert.False(controller.FormControlChecked(tab.Id, 0));
        Assert.True(controller.FormControlChecked(tab.Id, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedClickAfterStateMutationKeepsPublishedFrameAndShellEdit(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <input id=field value=initial><button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('field').value='partial'; throw Error('failed after state write');
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "browser-edit");
        var oldPage = controller.Page(tab.Id);
        var button = oldPage!.FormControls.Single(control => control.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);
        Assert.Equal("Start", controller.Page(tab.Id)!.Title);
        Assert.Equal("browser-edit", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReorderedCheckablesKeepCheckedAndUncheckedOverrides(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=a name=a type=checkbox><input id=b name=b type=checkbox checked>
            <input id=r1 name=group type=radio checked><input id=r2 name=group type=radio>
            <button id=go type=button>Go</button></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const f=document.getElementById('f');
                for(const id of ['r2','b','r1','a']) f.appendChild(document.getElementById(id));
                document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var initial = controller.Page(tab.Id)!.FormControls;
        var originalIds = new Dictionary<string, int>
        {
            ["a"] = initial[0].ControlId,
            ["b"] = initial[1].ControlId,
            ["r1"] = initial[2].ControlId,
            ["r2"] = initial[3].ControlId
        };
        foreach (var index in new[] { 0, 1, 3 })
        {
            Assert.True(controller.FocusControl(tab.Id, index));
            Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        }
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        var controls = controller.Page(tab.Id)!.FormControls;
        bool Checked(string id) => controller.FormControlChecked(tab.Id,
            controls.ToList().FindIndex(c => c.ControlId == originalIds[id]));
        Assert.True(Checked("a"));
        Assert.False(Checked("b"));
        Assert.False(Checked("r1"));
        Assert.True(Checked("r2"));
    }

    [Theory]
    [InlineData(false, "add")]
    [InlineData(true, "add")]
    [InlineData(false, "remove")]
    [InlineData(true, "remove")]
    [InlineData(false, "rename")]
    [InlineData(true, "rename")]
    [InlineData(false, "default")]
    [InlineData(true, "default")]
    [InlineData(false, "type")]
    [InlineData(true, "type")]
    [InlineData(false, "owner")]
    [InlineData(true, "owner")]
    [InlineData(false, "form")]
    [InlineData(true, "form")]
    [InlineData(false, "replace")]
    [InlineData(true, "replace")]
    public void ChangedRadioGroupsResetWithoutTransferringOverrides(bool process, string mutation)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=a name=g type=radio checked><input id=b name=g type=radio>
            <button id=go type=button>Go</button></form><form id=other></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const a=document.getElementById('a'), b=document.getElementById('b'), f=document.getElementById('f');
                const change='{{mutation}}';
                if(change==='add') { const c=document.createElement('input'); c.setAttribute('type','radio'); c.setAttribute('name','g'); f.appendChild(c); }
                if(change==='remove') b.remove();
                if(change==='rename') b.setAttribute('name','other');
                if(change==='default') b.setAttribute('checked','');
                if(change==='type') b.setAttribute('type','checkbox');
                if(change==='owner') document.getElementById('other').appendChild(b);
                if(change==='form') f.setAttribute('action','/changed');
                if(change==='replace') { b.remove(); const c=document.createElement('input'); c.setAttribute('type','radio'); c.setAttribute('name','g'); f.appendChild(c); }
                document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 1));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        var controls = controller.Page(tab.Id)!.FormControls;
        for (var index = 0; index < controls.Count; index++)
        {
            if (controls[index].Kind is "radio" or "checkbox")
            { Assert.Equal(controls[index].Checked, controller.FormControlChecked(tab.Id, index)); }
        }
    }

    [Theory]
    [InlineData(false, "default")]
    [InlineData(true, "default")]
    [InlineData(false, "type")]
    [InlineData(true, "type")]
    [InlineData(false, "value")]
    [InlineData(true, "value")]
    [InlineData(false, "owner")]
    [InlineData(true, "owner")]
    [InlineData(false, "form")]
    [InlineData(true, "form")]
    [InlineData(false, "replace")]
    [InlineData(true, "replace")]
    public void IncompatibleCheckboxResetsWithoutLeakingToReplacement(bool process, string mutation)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=a name=a type=checkbox><button id=go type=button>Go</button></form><form id=other></form>
            <script>document.getElementById('go').addEventListener('click',()=>{
                const a=document.getElementById('a'), f=document.getElementById('f'), change='{{mutation}}';
                if(change==='default') a.setAttribute('checked','');
                if(change==='type') a.setAttribute('type','radio');
                if(change==='value') a.setAttribute('value','changed');
                if(change==='owner') document.getElementById('other').appendChild(a);
                if(change==='form') f.setAttribute('action','/changed');
                if(change==='replace') { a.remove(); const c=document.createElement('input'); c.setAttribute('type','checkbox'); c.setAttribute('name','a'); f.appendChild(c); }
                document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        var controls = controller.Page(tab.Id)!.FormControls;
        var index = controls.ToList().FindIndex(c => c.Name == "a");
        Assert.True(index >= 0);
        Assert.Equal(controls[index].Checked, controller.FormControlChecked(tab.Id, index));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FocusAndFragmentRepaintsReconcileCheckables(bool process, bool fragment)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input{display:block;height:20px}</style>
            <a href="#target">Jump</a><div id=box><input id=a name=a type=checkbox><input name=b type=checkbox></div>
            <input id=trigger name=trigger><section hidden=until-found><span id=target>Target</span></section>
            <script>
            function move(){ document.getElementById('box').appendChild(document.getElementById('a')); document.title='changed'; }
            document.getElementById('trigger').addEventListener('focus',move);
            document.addEventListener('beforematch',move);
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        if (fragment)
        {
            controller.FocusLink(tab.Id, 0);
            Assert.True(controller.ActivateFocusedLink(tab.Id, Viewport));
        }
        else
        {
            controller.FocusPage(tab.Id);
            Assert.True(controller.FocusControl(tab.Id, 2));
        }
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("a", controller.Page(tab.Id)!.FormControls[1].Name);
        Assert.True(controller.FormControlChecked(tab.Id, 1));
        Assert.False(controller.FormControlChecked(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedClickAndNewDocumentDoNotPublishCheckableOverrides(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><style>*{margin:0} input,button{display:block;height:20px}</style>
            <div id=box><input id=a name=a type=checkbox><input name=b type=checkbox>
            <button id=fail type=button>Fail</button></div>
            <script>
            const a=document.getElementById('a');
            a.addEventListener('input',()=>document.title='input');
            a.addEventListener('change',()=>document.title='change');
            document.getElementById('fail').addEventListener('click',()=>{
                document.getElementById('box').appendChild(document.getElementById('a')); throw Error('failed');
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        PumpUntil(controller, () => tab.Title == "change" || tab.Error is not null);
        Assert.Null(tab.Error);
        var page = controller.Page(tab.Id)!;
        var button = page.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null);
        Assert.Same(page, controller.Page(tab.Id));
        Assert.True(controller.FormControlChecked(tab.Id, 0));
        controller.Navigate(tab.Id, "https://example.com/new");
        source.Requests[1].Completion.SetResult(Document("<!doctype html><input name=a type=checkbox>"));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) != page);
        Assert.False(controller.FormControlChecked(tab.Id, 0));
    }

    [Fact]
    public void SupersededRetainedRepaintCannotRemapCheckables()
    {
        var source = new ControllerTests.Source();
        using var renderer = new DelayedRetainedRenderer();
        using var controller = new BrowserController(() => source, () => renderer);
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document(
            "<!doctype html><style>*{margin:0} input{display:block;height:20px}</style><input name=a type=checkbox><input name=b type=checkbox>"));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        Assert.True(controller.ToggleFocusedCheckable(tab.Id));
        var initial = controller.Page(tab.Id)!;
        var reversed = initial with { FormControls = initial.FormControls.Reverse().ToArray() };
        controller.Resize(tab.Id, new(210, 200, 1));
        controller.Resize(tab.Id, new(220, 200, 1));
        Assert.True(renderer.Tokens[0].IsCancellationRequested);
        renderer.Tasks[1].SetResult(initial);
        controller.Pump(_ => new(220, 200, 1));
        renderer.Tasks[0].SetResult(reversed);
        controller.Pump(_ => new(220, 200, 1));
        Assert.Same(initial, controller.Page(tab.Id));
        Assert.True(controller.FormControlChecked(tab.Id, 0));
        Assert.False(controller.FormControlChecked(tab.Id, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReorderedEditorsFollowControlIdentityAndKeepDirtyAndSelection(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;width:100px;height:20px}</style>
            <form id=f><input id=a name=a minlength=3><input id=b name=b value=old>
            <textarea id=t name=t rows=2 cols=6>one
            two
            three
            four</textarea><input id=gone name=gone><button id=go type=button>Go</button><button>Submit</button></form>
            <script>
            const f=document.getElementById('f'), a=document.getElementById('a'), b=document.getElementById('b'),
                  t=document.getElementById('t');
            const events=[];
            for (const control of [a,b,t]) for (const type of ['input','change'])
                control.addEventListener(type,()=>{events.push(type+':'+control.id);document.title=events.join('|');});
            document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('gone').remove();
                f.appendChild(b); f.appendChild(a); f.appendChild(t);
                const added=document.createElement('input'); added.setAttribute('name','new'); f.appendChild(added);
                document.title='changed';
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.InsertFormText(tab.Id, "ab");
        PumpUntil(controller, () => tab.Title == "input:a" || tab.Error is not null);
        Assert.True(controller.FocusControl(tab.Id, 1));
        PumpUntil(controller, () => tab.Title == "input:a|change:a" || tab.Error is not null);
        controller.SelectAllFormControl(tab.Id);
        controller.InsertFormText(tab.Id, "edited");
        PumpUntil(controller, () => tab.Title == "input:a|change:a|input:b" || tab.Error is not null);
        Assert.True(controller.FocusControl(tab.Id, 2));
        PumpUntil(controller, () => tab.Title == "input:a|change:a|input:b|change:b" || tab.Error is not null);
        controller.InsertFormText(tab.Id, "\nfive\nsix");
        PumpUntil(controller, () => tab.Title == "input:a|change:a|input:b|change:b|input:t" || tab.Error is not null);
        controller.EditFormControl(tab.Id, FormEdit.Left, extendSelection: true);
        var selection = controller.FormControlSelectionRange(tab.Id);
        var firstLine = controller.TextareaFirstLine(tab.Id, 2);
        Assert.True(firstLine > 0);
        var button = controller.Page(tab.Id)!.FormControls.Single(c => c.Kind == "inert").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        var controls = controller.Page(tab.Id)!.FormControls;
        var a = controls.ToList().FindIndex(c => c.Name == "a");
        var b = controls.ToList().FindIndex(c => c.Name == "b");
        var t = controls.ToList().FindIndex(c => c.Name == "t");
        var added = controls.ToList().FindIndex(c => c.Name == "new");
        Assert.Equal("ab", controller.FormControlValue(tab.Id, a));
        Assert.Equal("edited", controller.FormControlValue(tab.Id, b));
        Assert.Equal("", controller.FormControlValue(tab.Id, added));
        Assert.True(controller.FocusControl(tab.Id, t));
        Assert.Equal(selection, controller.FormControlSelectionRange(tab.Id));
        Assert.Equal(firstLine, controller.TextareaFirstLine(tab.Id, t));
        var submit = controls.ToList().FindIndex(c => c.Kind == "button");
        Assert.True(controller.FocusControl(tab.Id, submit));
        Assert.True(controller.ActivateFocusedLink(tab.Id));
        PumpUntil(controller, () => tab.Error is not null || source.Requests.Count > 1);
        Assert.Contains("minlength", tab.Error);
        Assert.Single(source.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnerChangesResetEditorAndFailedClickAndNewDocumentNeverPublishOldState(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block;height:20px}</style>
            <form id=f><input id=a name=a value=initial><button id=move type=button>Move</button>
            <button id=fail type=button>Fail</button></form><form id=g></form>
            <script>
            document.getElementById('move').addEventListener('click',()=>{
                document.getElementById('g').appendChild(document.getElementById('a')); document.title='moved';
            });
            let inputCount=0;
            const a=document.getElementById('a');
            a.addEventListener('input',()=>document.title='input:'+ ++inputCount);
            let changeCount=0;
            a.addEventListener('change',()=>document.title='change:'+ ++changeCount);
            document.getElementById('fail').addEventListener('click',()=>{
                document.getElementById('f').appendChild(document.getElementById('a')); throw Error('failed');
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.InsertFormText(tab.Id, "-edited");
        PumpUntil(controller, () => tab.Title == "input:1" || tab.Error is not null);
        var move = controller.Page(tab.Id)!.FormControls.Single(c => c.Label == "Move").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, move.X + 1, move.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "moved" || tab.Error is not null);
        Assert.Null(tab.Error);
        var page = controller.Page(tab.Id)!;
        var index = page.FormControls.ToList().FindIndex(c => c.Name == "a");
        Assert.Equal("initial", controller.FormControlValue(tab.Id, index));
        Assert.True(controller.FocusControl(tab.Id, index));
        controller.InsertFormText(tab.Id, "-new");
        PumpUntil(controller, () => tab.Title == "input:2" || tab.Error is not null);
        Assert.Null(tab.Error);
        page = controller.Page(tab.Id)!;
        var fail = page.FormControls.Single(c => c.Label == "Fail").Rect!;
        Assert.True(controller.ActivateLink(tab.Id, fail.X + 1, fail.Y + 1, Viewport, dispatchClickEvent: true));
        BrowserPage? beforeFailure = null;
        PumpUntil(controller, () =>
        {
            if (tab.Title == "change:2") { beforeFailure = controller.Page(tab.Id); }
            return tab.Error is not null;
        });
        Assert.NotNull(beforeFailure);
        Assert.Same(beforeFailure, controller.Page(tab.Id));
        Assert.Equal("initial-new", controller.FormControlValue(tab.Id, index));
        page = controller.Page(tab.Id)!;

        controller.Navigate(tab.Id, "https://example.com/new");
        source.Requests[1].Completion.SetResult(Document("<!doctype html><input name=a value=fresh>"));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) != page);
        Assert.Equal("fresh", controller.FormControlValue(tab.Id, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FocusEventRepaintRemapsFocusedEditor(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input{display:block;height:20px}</style>
            <div id=box><input id=a name=a><input name=b></div>
            <script>const a=document.getElementById('a');
            a.addEventListener('focus',()=>{document.getElementById('box').appendChild(a); document.title='focused';});</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        controller.FocusPage(tab.Id);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.InsertFormText(tab.Id, "edited");
        PumpUntil(controller, () => tab.Title == "focused" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal(1, controller.FocusedControlIndex(tab.Id));
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 1));
        Assert.Equal(6, controller.FormControlCaret(tab.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FragmentRevealRepaintRemapsSurvivingEditor(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input{display:block;height:20px}</style>
            <a href="#target">Jump</a><div id=box><input id=a name=a><input name=b></div>
            <section hidden=until-found><span id=target>Target</span></section>
            <script>document.addEventListener('beforematch',()=>{
                document.getElementById('box').appendChild(document.getElementById('a')); document.title='revealed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.InsertFormText(tab.Id, "edited");
        controller.FocusLink(tab.Id, 0);
        Assert.True(controller.ActivateFocusedLink(tab.Id, Viewport));
        PumpUntil(controller, () => !tab.IsLoading && tab.Title == "revealed" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 1));
        Assert.Single(source.Requests);
    }

    [Fact]
    public void SupersededRetainedRepaintCannotRemapEditors()
    {
        var source = new ControllerTests.Source();
        using var renderer = new DelayedRetainedRenderer();
        using var controller = new BrowserController(() => source, () => renderer);
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document(
            "<!doctype html><style>*{margin:0} input{display:block;height:20px}</style><input name=a><input name=b>"));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.True(controller.FocusControl(tab.Id, 0));
        controller.InsertFormText(tab.Id, "first");
        Assert.True(controller.FocusControl(tab.Id, 1));
        controller.InsertFormText(tab.Id, "second");
        var initial = controller.Page(tab.Id)!;
        var reversed = initial with { FormControls = initial.FormControls.Reverse().ToArray() };
        controller.Resize(tab.Id, new(210, 200, 1));
        controller.Resize(tab.Id, new(220, 200, 1));
        Assert.True(renderer.Tokens[0].IsCancellationRequested);
        renderer.Tasks[1].SetResult(initial);
        controller.Pump(_ => new(220, 200, 1));
        renderer.Tasks[0].SetResult(reversed);
        controller.Pump(_ => new(220, 200, 1));
        Assert.Same(initial, controller.Page(tab.Id));
        Assert.Equal("first", controller.FormControlValue(tab.Id, 0));
        Assert.Equal("second", controller.FormControlValue(tab.Id, 1));
    }

    private sealed class DelayedRetainedRenderer : IPageRenderer
    {
        private readonly StaticPageRenderer inner = new(FontPath, 100000);
        internal List<TaskCompletionSource<BrowserPage>> Tasks { get; } = [];
        internal List<CancellationToken> Tokens { get; } = [];
        public Task<BrowserPage> RenderAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
            inner.RenderAsync(page, viewport, cancellationToken);
        public Task<BrowserPage> RenderRetainedAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken)
        {
            var task = new TaskCompletionSource<BrowserPage>();
            Tasks.Add(task);
            Tokens.Add(cancellationToken);
            return task.Task;
        }
        public void CommitDocument(Guid documentId) => inner.CommitDocument(documentId);
        public void Dispose() => inner.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangedDefaultsAndTypesResetOnlyIncompatibleEditors(bool process)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document("""
            <!doctype html><title>Start</title><style>*{margin:0} input,button{display:block}</style>
            <input id=a name=a value=before><input id=b name=b value=before><input id=c name=c value=before>
            <button id=go type=button>Go</button>
            <script>document.getElementById('go').addEventListener('click',()=>{
                document.getElementById('a').setAttribute('value','after');
                document.getElementById('b').setAttribute('type','search');
                document.title='changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(controller.FocusControl(tab.Id, i));
            controller.SelectAllFormControl(tab.Id);
            controller.InsertFormText(tab.Id, "edited");
        }
        var button = controller.Page(tab.Id)!.FormControls[3].Rect!;
        Assert.True(controller.ActivateLink(tab.Id, button.X + 1, button.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("after", controller.FormControlValue(tab.Id, 0));
        Assert.Equal("before", controller.FormControlValue(tab.Id, 1));
        Assert.Equal("edited", controller.FormControlValue(tab.Id, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ControlIdentitiesSurviveReorderRemovalAndFocusabilityChanges(bool process)
    {
        using var renderer = Renderer(process, true);
        var document = Document("""
            <!doctype html><style>*{margin:0} input,button{display:block}</style>
            <form id=f><input id=a name=a><input id=b name=b type=hidden>
            <input id=c name=c disabled><input id=d name=d style="display:none">
            <button id=go type=button>Go</button><div style="height:400px"></div><input name=z></form>
            <script>
            const f=document.getElementById('f'), a=document.getElementById('a'),
                  b=document.getElementById('b'), c=document.getElementById('c');
            let n=0;
            document.getElementById('go').addEventListener('click',()=>{
                if(n++===0){f.appendChild(a); b.setAttribute('type','text'); c.removeAttribute('disabled');}
                else if(n===2){a.remove(); const e=document.createElement('input'); e.setAttribute('name','e'); f.appendChild(e);}
                else {f.appendChild(a);}
            });
            </script>
            """);
        var first = await renderer.RenderAsync(document, Viewport, Cancellation);
        renderer.CommitDocument(document.DocumentId);
        await Assert.ThrowsAsync<PageNavigationException>(async () =>
            await renderer.RenderAsync(document, Viewport, Cancellation));
        var ids = first.FormControls.ToDictionary(c => c.Name, c => c.ControlId);
        Assert.All(ids.Values, id => Assert.InRange(id, 1, int.MaxValue));
        Assert.Equal(ids.Count, ids.Values.Distinct().Count());
        Assert.All(first.FormControls.Where(c => c.Name is "b" or "c" or "d" or "z"), c => Assert.Equal(0, c.FocusTargetId));
        var scrolled = await renderer.RenderRetainedAsync(document, Viewport with { ScrollY = 400 }, Cancellation);
        Assert.Equal(ids["z"], scrolled.FormControls.Single(c => c.Name == "z").ControlId);
        Assert.True(scrolled.FormControls.Single(c => c.Name == "z").FocusTargetId > 0);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await renderer.RenderRetainedAsync(document, Viewport, cancelled.Token));
        first = await renderer.RenderRetainedAsync(document, Viewport, Cancellation);
        var button = first.FormControls.Single(c => c.Kind == "inert").FocusTargetId;
        await renderer.DispatchButtonClickAsync(document.DocumentId, button, Cancellation);
        var second = await renderer.RenderRetainedAsync(document, Viewport, Cancellation);
        foreach (var control in second.FormControls) { Assert.Equal(ids[control.Name], control.ControlId); }
        await renderer.DispatchButtonClickAsync(document.DocumentId, button, Cancellation);
        var third = await renderer.RenderRetainedAsync(document, Viewport, Cancellation);
        Assert.DoesNotContain(third.FormControls, c => c.Name == "a");
        Assert.DoesNotContain(third.FormControls.Single(c => c.Name == "e").ControlId, ids.Values);
        await renderer.DispatchButtonClickAsync(document.DocumentId, button, Cancellation);
        var fourth = await renderer.RenderRetainedAsync(document, Viewport, Cancellation);
        Assert.Equal(ids["a"], fourth.FormControls.Single(c => c.Name == "a").ControlId);
        var newDocument = Document("<!doctype html><input name=new>");
        var fresh = await renderer.RenderAsync(newDocument, Viewport, Cancellation);
        Assert.Equal(1, Assert.Single(fresh.FormControls).ControlId);
    }

    [Fact]
    public void ControlIdentityLifetimeLimitFailsWithoutRecycling()
    {
        var ids = new FormControlIdentities();
        var document = new DomDocument();
        var first = document.CreateElement("input");
        Assert.Equal(1, ids.Get(first));
        for (var i = 2; i <= RendererProtocol.MaxFormControlIdsPerDocument; i++)
        {
            Assert.Equal(i, ids.Get(document.CreateElement("input")));
        }
        Assert.Equal(1, ids.Get(first));
        var exception = Assert.Throws<PageNavigationException>(() => ids.Get(document.CreateElement("input")));
        Assert.Contains("identity limit", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ControlIdentitiesDoNotRetainDetachedSubtreesOrRecycleCollectedIds()
    {
        var ids = new FormControlIdentities();
        var document = new DomDocument();
        var retained = document.CreateElement("input");
        Assert.Equal(1, ids.Get(retained));
        var (control, descendant) = AbandonControlSubtree(ids, document);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(control.TryGetTarget(out _));
        Assert.False(descendant.TryGetTarget(out _));
        Assert.Equal(1, ids.Get(retained));
        Assert.Equal(3, ids.Get(document.CreateElement("input")));
        for (var id = 4; id <= RendererProtocol.MaxFormControlIdsPerDocument; id++)
        {
            Assert.Equal(id, ids.Get(document.CreateElement("input")));
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.Equal(1, ids.Get(retained));
        Assert.Throws<PageNavigationException>(() => ids.Get(document.CreateElement("input")));
        GC.KeepAlive(retained);
        GC.KeepAlive(ids);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<DomElement> Control, WeakReference<DomElement> Descendant) AbandonControlSubtree(
        FormControlIdentities ids, DomDocument document)
    {
        var control = document.CreateElement("textarea");
        var descendant = document.CreateElement("span");
        control.AppendChild(descendant);
        Assert.Equal(2, ids.Get(control));
        return (new(control), new(descendant));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void RetainedClickObserverCyclesRepaintOrInvalidateWithoutPublishing(bool process, bool fail)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0}</style><button id=b type=button>Push</button>
            <script>
            const b=document.getElementById('b'); let order=[];
            new MutationObserver(rs=>{
                order.push('observer:'+rs[0].attributeName);
                if(rs[0].attributeName==='first') b.setAttribute('second','yes');
                else {document.title=order.join(','); {{(fail ? "throw Error('observer failed')" : "")}}}
            }).observe(b,{attributes:true});
            b.addEventListener('click',()=>{
                Promise.resolve().then(()=>order.push('before'));
                b.setAttribute('first','yes'); order.push('action');
                queueMicrotask(()=>order.push('after'));
            });
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var original = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(original, controller.Page(tab.Id)) || tab.Error is not null);
        original = controller.Page(tab.Id)!;
        Assert.True(controller.ActivateFocusedButton(tab.Id));
        PumpUntil(controller, () => tab.Error is not null || tab.Title != "Start");
        if (fail)
        {
            Assert.NotNull(tab.Error);
            Assert.Same(original, controller.Page(tab.Id));
            Assert.Equal("Start", tab.Title);
        }
        else
        {
            Assert.Null(tab.Error);
            Assert.Equal("action,before,observer:first,after,observer:second", tab.Title);
        }
        Assert.Single(tab.History.Entries);
        Assert.Single(source.Requests);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void TypeButtonDispatchesOneTrustedClickAndRepaints(bool process, bool input, bool keyboard)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        var button = input ? "<input id=b type=button name=ignored value=Push>" : "<button id=b type=button name=ignored>Push</button>";
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0}</style>
            <p id=p>{{button}}</p><form action="/save"><input name=q value=a><button name=go value=yes>Save</button></form>
            <script>
            let count=0; const b=document.getElementById('b');
            b.addEventListener('click',e=>{count++; e.preventDefault();
                document.title=count+':'+e.type+':'+e.isTrusted+':'+e.bubbles+':'+e.cancelable+':'+(e.target===b)+':'+(e.constructor===Event);
                queueMicrotask(()=>document.getElementById('p').setAttribute('data-clicked','yes'));
            });
            document.getElementById('p').addEventListener('click',()=>document.title+=':bubble');
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var original = controller.Page(tab.Id)!;
        var control = original.FormControls[0];
        if (keyboard)
        {
            controller.FocusPage(tab.Id);
            Assert.True(controller.FocusControl(tab.Id, 0));
            Assert.True(controller.ActivateFocusedLink(tab.Id)); // Enter
        }
        else
        {
            Assert.True(controller.ActivateLink(tab.Id, control.Rect!.X + 1, control.Rect.Y + 1, Viewport, dispatchClickEvent: true));
        }
        PumpUntil(controller, () => tab.Title.StartsWith("1:click", StringComparison.Ordinal) || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("1:click:true:true:true:true:true:bubble", tab.Title);
        Assert.NotSame(original, controller.Page(tab.Id));
        Assert.Single(source.Requests);
        Assert.Single(tab.History.Entries);
        Assert.True(controller.ActivateFocusedButton(tab.Id)); // Space
        PumpUntil(controller, () => tab.Title.StartsWith("2:click", StringComparison.Ordinal) || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("2:click:true:true:true:true:true:bubble", tab.Title);
        Assert.Single(source.Requests);
        Assert.True(controller.FocusControl(tab.Id, 2));
        Assert.True(controller.ActivateFocusedLink(tab.Id));
        PumpUntil(controller, () => source.Requests.Count > 1 || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("https://example.com/save?q=a&go=yes", source.Requests[^1].Url.Href);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RendererRejectsArbitraryAndStaleButtonTargets(bool process)
    {
        using var renderer = Renderer(process, true);
        var document = Document("""
            <!doctype html><button id=b type=button>Push</button><input id=x><a href="/next">link</a>
            <script>document.getElementById('b').addEventListener('focus',()=>document.getElementById('b').setAttribute('disabled',''))</script>
            """);
        var page = await renderer.RenderAsync(document, Viewport, Cancellation);
        renderer.CommitDocument(document.DocumentId);
        var button = page.FormControls[0].FocusTargetId;
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(Guid.NewGuid(), button, Cancellation));
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(document.DocumentId, page.FormControls[1].FocusTargetId, Cancellation));
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(document.DocumentId, page.LinkTargets[0].FocusTargetId, Cancellation));
        await renderer.DispatchPageFocusEventAsync(document.DocumentId, button, PageFocusEventType.Focus, Cancellation);
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(document.DocumentId, button, Cancellation));
    }

    [Theory]
    [InlineData(false, "disabled")]
    [InlineData(true, "disabled")]
    [InlineData(false, "type")]
    [InlineData(true, "type")]
    [InlineData(false, "remove")]
    [InlineData(true, "remove")]
    [InlineData(false, "fieldset")]
    [InlineData(true, "fieldset")]
    public async Task RendererRejectsButtonChangedAfterRender(bool process, string mutation)
    {
        var action = mutation switch
        {
            "disabled" => "b.setAttribute('disabled','')",
            "type" => "b.setAttribute('type','submit')",
            "remove" => "b.remove()",
            _ => "document.getElementById('f').setAttribute('disabled','')"
        };
        using var renderer = Renderer(process, true);
        var document = Document($$"""
            <!doctype html><fieldset id=f><button id=b type=button>Push</button></fieldset>
            <script>const b=document.getElementById('b'); b.addEventListener('focus',()=>{{action}});</script>
            """);
        var page = await renderer.RenderAsync(document, Viewport, Cancellation);
        renderer.CommitDocument(document.DocumentId);
        var target = Assert.Single(page.FormControls).FocusTargetId;
        await renderer.DispatchPageFocusEventAsync(document.DocumentId, target, PageFocusEventType.Focus, Cancellation);
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(document.DocumentId, target, Cancellation));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void FocusEventsPrecedeClickAndFailureKeepsCommittedFrame(bool process, bool fail)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0}</style><input id=a><button id=b type=button>Push</button>
            <script>
            let log=''; const a=document.getElementById('a'), b=document.getElementById('b');
            a.addEventListener('blur',()=>log+='blur,');
            b.addEventListener('focus',()=>log+='focus,');
            b.addEventListener('click',()=>{document.title=log+'click'; {{(fail ? "throw Error('boom')" : "")}}});
            </script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var initial = controller.Page(tab.Id)!;
        Assert.True(controller.FocusControl(tab.Id, 0));
        PumpUntil(controller, () => !ReferenceEquals(initial, controller.Page(tab.Id)) || tab.Error is not null);
        Assert.Null(tab.Error);
        var original = controller.Page(tab.Id)!;
        var rect = original.FormControls[1].Rect!;
        Assert.True(controller.ActivateLink(tab.Id, rect.X + 1, rect.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Error is not null || tab.Title == "blur,focus,click");
        if (fail)
        {
            Assert.StartsWith("Page click event failed:", tab.Error);
            Assert.Same(original, controller.Page(tab.Id));
            Assert.Equal("Start", tab.Title);
        }
        else
        {
            Assert.Null(tab.Error);
            Assert.Equal("blur,focus,click", tab.Title);
        }
        Assert.Single(source.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScriptDisabledAndDisabledControlsDoNotDispatch(bool process)
    {
        using var renderer = Renderer(process, false);
        var document = Document("<!doctype html><button type=button>Push</button><button type=button disabled>No</button>");
        var page = await renderer.RenderAsync(document, Viewport, Cancellation);
        renderer.CommitDocument(document.DocumentId);
        Assert.False(renderer.DispatchesLinkClicks);
        await Assert.ThrowsAsync<PageNavigationException>(() => renderer.DispatchButtonClickAsync(document.DocumentId,
            page.FormControls[0].FocusTargetId, Cancellation));
        Assert.True(page.FormControls[1].Disabled);
        Assert.Equal(0, page.FormControls[1].FocusTargetId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void ListenedButtonInsideFormNeverSubmitsOrSerializes(bool process, bool input)
    {
        var source = new ControllerTests.Source();
        using var controller = new BrowserController(() => source, () => Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        var button = input ? "<input id=b type=button name=ignored value=Push>" : "<button id=b type=button name=ignored>Push</button>";
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0}</style>
            <form action="/save"><input name=q value=a>{{button}}<button name=go value=yes>Save</button></form>
            <script>document.getElementById('b').addEventListener('click',()=>document.title='clicked');</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        var rect = controller.Page(tab.Id)!.FormControls[1].Rect!;
        Assert.True(controller.ActivateLink(tab.Id, rect.X + 1, rect.Y + 1, Viewport, dispatchClickEvent: true));
        PumpUntil(controller, () => tab.Title == "clicked" || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Single(source.Requests);
        Assert.True(controller.FocusControl(tab.Id, 2));
        Assert.True(controller.ActivateFocusedLink(tab.Id));
        PumpUntil(controller, () => source.Requests.Count > 1 || tab.Error is not null);
        Assert.Null(tab.Error);
        Assert.Equal("https://example.com/save?q=a&go=yes", source.Requests[^1].Url.Href);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReorderedSelectsKeepAllBrowserOwnedState(bool process)
    {
        var (controller, tab, source) = StartSelectReconciliation(process, "none");
        using (controller)
        {
            var initial = controller.Page(tab.Id)!;
            var singleId = initial.FormControls[0].ControlId;
            var multipleId = initial.FormControls[1].ControlId;
            Assert.True(controller.FocusControl(tab.Id, 0));
            Assert.True(controller.SelectOptionFromPointer(tab.Id, 0, 3));
            Assert.Equal(2, controller.ListboxFirstOption(tab.Id, 0));
            Assert.True(controller.FocusControl(tab.Id, 1));
            Assert.True(controller.SelectFocusedOptionByPrefix(tab.Id, "Echo"));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, 1));
            Assert.Equal([4, 5], controller.SelectedOptionIndices(tab.Id, 1));
            Assert.Equal(5, controller.ActiveSelectOptionIndex(tab.Id, 1));
            Assert.Equal(4, controller.ListboxFirstOption(tab.Id, 1));

            var link = initial.LinkTargets.Single();
            Assert.True(controller.ActivateLink(tab.Id, link.X + 1, link.Y + 1, Viewport, dispatchClickEvent: true));
            PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
            Assert.Null(tab.Error);

            var reordered = controller.Page(tab.Id)!;
            Assert.Equal([multipleId, singleId],
                reordered.FormControls.Select(control => control.ControlId));
            Assert.Equal(3, controller.SelectedOptionIndex(tab.Id, 1));
            Assert.Equal(2, controller.ListboxFirstOption(tab.Id, 1));
            Assert.Equal([4, 5], controller.SelectedOptionIndices(tab.Id, 0));
            Assert.Equal(5, controller.ActiveSelectOptionIndex(tab.Id, 0));
            Assert.Equal(4, controller.ListboxFirstOption(tab.Id, 0));

            Assert.Single(source.Requests);
        }
    }

    [Theory]
    [InlineData(false, "change")]
    [InlineData(true, "change")]
    [InlineData(false, "reorder-options")]
    [InlineData(true, "reorder-options")]
    [InlineData(false, "replace-option")]
    [InlineData(true, "replace-option")]
    [InlineData(false, "form-snapshot")]
    [InlineData(true, "form-snapshot")]
    [InlineData(false, "multiple-metadata")]
    [InlineData(true, "multiple-metadata")]
    [InlineData(false, "rows-metadata")]
    [InlineData(true, "rows-metadata")]
    public void ChangedOrReorderedSelectOptionsResetThatControlsState(bool process, string mutation)
    {
        var (controller, tab, _) = StartSelectReconciliation(process, mutation);
        using (controller)
        {
            var initial = controller.Page(tab.Id)!;
            var singleId = initial.FormControls[0].ControlId;
            var multipleId = initial.FormControls[1].ControlId;
            Assert.True(controller.FocusControl(tab.Id, 0));
            Assert.True(controller.SelectOptionFromPointer(tab.Id, 0, 3));
            Assert.True(controller.FocusControl(tab.Id, 1));
            Assert.True(controller.SelectFocusedOptionByPrefix(tab.Id, "Echo"));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, 1));

            var link = initial.LinkTargets.Single();
            Assert.True(controller.ActivateLink(tab.Id, link.X + 1, link.Y + 1, Viewport, dispatchClickEvent: true));
            PumpUntil(controller, () => tab.Title == "changed" || tab.Error is not null);
            Assert.Null(tab.Error);

            var page = controller.Page(tab.Id)!;
            Assert.Equal([multipleId, singleId], page.FormControls.Select(control => control.ControlId));
            var defaultSingleSelection = page.FormControls[1].Options
                .Select((option, index) => (option, index))
                .Where(pair => pair.option.Selected && !pair.option.Disabled)
                .Select(pair => pair.index)
                .DefaultIfEmpty(0)
                .First();
            Assert.Equal(mutation == "form-snapshot" ? defaultSingleSelection : 3,
                controller.SelectedOptionIndex(tab.Id, 1));
            Assert.Equal(mutation == "form-snapshot" ? 0 : 2, controller.ListboxFirstOption(tab.Id, 1));

            var defaultSelection = page.FormControls[0].Options
                .Select((option, index) => (option, index))
                .Where(pair => pair.option.Selected && !pair.option.Disabled)
                .Select(pair => pair.index)
                .ToArray();
            Assert.Equal(defaultSelection, controller.SelectedOptionIndices(tab.Id, 0));
            Assert.Equal(defaultSelection.First(), controller.ActiveSelectOptionIndex(tab.Id, 0));
            Assert.Equal(0, controller.ListboxFirstOption(tab.Id, 0));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectStateSurvivesResizeGeometryChanges(bool process)
    {
        var (controller, tab, _) = StartSelectReconciliation(process, "none",
            customRenderer: new RetainedSelectRenderer(reorderControls: false));
        using (controller)
        {
            var initial = controller.Page(tab.Id)!;
            Assert.True(controller.FocusControl(tab.Id, 0));
            Assert.True(controller.SelectOptionFromPointer(tab.Id, 0, 3));
            Assert.True(controller.FocusControl(tab.Id, 1));
            Assert.True(controller.SelectFocusedOptionByPrefix(tab.Id, "Echo"));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, 1));

            var expandedViewport = new PageViewport(220, 200, 1);
            controller.Resize(tab.Id, expandedViewport);
            PumpUntil(controller, () => tab.Error is not null
                || controller.Page(tab.Id) is { } current && !ReferenceEquals(initial, current), expandedViewport);
            Assert.Null(tab.Error);
            var resized = controller.Page(tab.Id)!;

            Assert.NotEqual(initial.FormControls[0].Rect, resized.FormControls[0].Rect);
            Assert.Equal(3, controller.SelectedOptionIndex(tab.Id, 0));
            Assert.Equal(2, controller.ListboxFirstOption(tab.Id, 0));
            Assert.Equal([4, 5], controller.SelectedOptionIndices(tab.Id, 1));
            Assert.Equal(5, controller.ActiveSelectOptionIndex(tab.Id, 1));
            Assert.Equal(4, controller.ListboxFirstOption(tab.Id, 1));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, -1));
            Assert.Equal([4], controller.SelectedOptionIndices(tab.Id, 1));
        }
    }

    [Fact]
    public void ReorderedSelectResizeKeepsShiftAnchorAtNewControlIndex()
    {
        var (controller, tab, _) = StartSelectReconciliation(false, "none",
            customRenderer: new RetainedSelectRenderer(reorderControls: true));
        using (controller)
        {
            var initial = controller.Page(tab.Id)!;
            var multipleId = initial.FormControls[1].ControlId;
            Assert.True(controller.FocusControl(tab.Id, 1));
            Assert.True(controller.SelectFocusedOptionByPrefix(tab.Id, "Echo"));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, 1));

            var expandedViewport = new PageViewport(220, 200, 1);
            controller.Resize(tab.Id, expandedViewport);
            PumpUntil(controller, () => tab.Error is not null
                || controller.Page(tab.Id) is { } current && !ReferenceEquals(initial, current), expandedViewport);
            Assert.Null(tab.Error);

            Assert.Equal(multipleId, controller.Page(tab.Id)!.FormControls[0].ControlId);
            Assert.Equal(5, controller.ActiveSelectOptionIndex(tab.Id, 0));
            Assert.Equal([4, 5], controller.SelectedOptionIndices(tab.Id, 0));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, -1));
            Assert.Equal([4], controller.SelectedOptionIndices(tab.Id, 0));
        }
    }

    [Fact]
    public void ChangedOptionsOnResizeResetTheSelectRangeAnchorAndOtherIndexedState()
    {
        var (controller, tab, _) = StartSelectReconciliation(false, "none",
            customRenderer: new RetainedSelectRenderer(reorderControls: false, changeOptions: true));
        using (controller)
        {
            var initial = controller.Page(tab.Id)!;
            Assert.True(controller.FocusControl(tab.Id, 1));
            Assert.True(controller.SelectFocusedOptionByPrefix(tab.Id, "Echo"));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, 1));

            var expandedViewport = new PageViewport(220, 200, 1);
            controller.Resize(tab.Id, expandedViewport);
            PumpUntil(controller, () => tab.Error is not null
                || controller.Page(tab.Id) is { } current && !ReferenceEquals(initial, current), expandedViewport);
            Assert.Null(tab.Error);

            Assert.Equal([1], controller.SelectedOptionIndices(tab.Id, 1));
            Assert.Equal(1, controller.ActiveSelectOptionIndex(tab.Id, 1));
            Assert.Equal(0, controller.ListboxFirstOption(tab.Id, 1));
            Assert.True(controller.ExtendFocusedMultipleSelectRange(tab.Id, -1));
            Assert.Equal([0, 1], controller.SelectedOptionIndices(tab.Id, 1));
        }
    }

    private static (BrowserController Controller, BrowserTab Tab, ControllerTests.Source Source)
        StartSelectReconciliation(bool process, string mutation, IPageRenderer? customRenderer = null)
    {
        var source = new ControllerTests.Source();
        var controller = new BrowserController(() => source, () => customRenderer ?? Renderer(process, true));
        var tab = controller.CreateTab(controller.Session.CreateWindow().Id);
        controller.Navigate(tab.Id, "https://example.com/start");
        source.Requests[0].Completion.SetResult(Document($$"""
            <!doctype html><title>Start</title><style>*{margin:0} #box{width:100%}</style>
            <form id=owner><div id=box>
              <select id=single name=s size=2>
                <option>One</option><option>Two</option><option>Three</option>
                <option>Four</option><option>Five</option><option>Six</option>
              </select>
              <select id=multi name=m multiple size=2>
                <option id=alpha>Alpha</option><option selected>Bravo</option><option>Charlie</option>
                <option>Delta</option><option id=echo>Echo</option><option>Foxtrot</option>
              </select>
            </div>
            <a id=move href="#stay">Move</a></form><form id=other></form>
            <script>document.getElementById('move').addEventListener('click', event => {
              event.preventDefault();
              const multi = document.getElementById('multi');
              const box = document.getElementById('box');
              const mutation = '{{mutation}}';
              if (mutation === 'change') document.getElementById('alpha').textContent = 'Changed';
              if (mutation === 'reorder-options') multi.appendChild(document.getElementById('alpha'));
              if (mutation === 'replace-option') {
                multi.removeChild(document.getElementById('echo'));
                const replacement = document.createElement('option');
                replacement.textContent = 'Replacement';
                multi.appendChild(replacement);
              }
              if (mutation === 'form-snapshot') document.getElementById('owner').setAttribute('action', '/changed');
              if (mutation === 'multiple-metadata') multi.removeAttribute('multiple');
              if (mutation === 'rows-metadata') multi.setAttribute('size', '3');
              box.appendChild(multi);
              box.appendChild(document.getElementById('single'));
              document.title = 'changed';
            });</script>
            """));
        PumpUntil(controller, () => !tab.IsLoading && controller.Page(tab.Id) is not null);
        Assert.Null(tab.Error);
        return (controller, tab, source);
    }

    private sealed class RetainedSelectRenderer(bool reorderControls, bool changeOptions = false) : IPageRenderer
    {
        private readonly StaticPageRenderer inner = new(FontPath, 100000);

        public Task<BrowserPage> RenderAsync(LoadedPage page, PageViewport viewport, CancellationToken cancellationToken) =>
            inner.RenderAsync(page, viewport, cancellationToken);

        public async Task<BrowserPage> RenderRetainedAsync(LoadedPage page, PageViewport viewport,
            CancellationToken cancellationToken)
        {
            var rendered = await inner.RenderRetainedAsync(page, viewport, cancellationToken);
            var controls = rendered.FormControls
                .Select((control, index) => control with
                {
                    Rect = new PageLinkRect(viewport.Width / 4 + index, index, 100, 40),
                    Options = changeOptions && control.Multiple
                        ? control.Options.Select((option, optionIndex) => optionIndex == 0
                            ? option with { Label = "Changed" }
                            : option).ToArray()
                        : control.Options
                })
                .ToArray();
            if (reorderControls) { Array.Reverse(controls); }
            return rendered with { FormControls = controls };
        }

        public void CommitDocument(Guid documentId) => inner.CommitDocument(documentId);
        public void Dispose() => inner.Dispose();
    }

    private static void PumpUntil(BrowserController controller, Func<bool> condition, PageViewport? viewport = null)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        do
        {
            controller.Pump(_ => viewport ?? Viewport);
            if (condition()) { return; }
            Thread.Sleep(5);
        } while (DateTime.UtcNow < deadline);
        Assert.True(condition());
    }
}
