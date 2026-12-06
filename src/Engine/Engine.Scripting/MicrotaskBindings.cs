namespace VisualWeb.Engine.Scripting;

/// <summary>Private shared microtask reservation and queueMicrotask adapter on V8's native Promise job queue.</summary>
/// <remarks>Specs: html, webidl;
/// <see href="https://html.spec.whatwg.org/multipage/webappapis.html#microtask-queuing">microtask queuing</see>.
/// ClearScript's native entry-point return drains Promise jobs; no managed callbacks are exposed.
/// Trusted bootstrap code can reserve before a native write, then commit a callback immediately after
/// the write or cancel on failure. A reservation is task-scoped and only an uncommitted reservation
/// releases its budget. The controller is never installed on the page global.</remarks>
internal static class MicrotaskBindings
{
    internal const string Bootstrap = """
        (() => {
            const apply = Function.prototype.call.bind(Function.prototype.call);
            const then = Promise.prototype.then, TypeErrorCtor = TypeError;
            const resolved = Promise.resolve();
            Object.defineProperty(resolved, 'constructor', {value: undefined});
            let active = false, pending = 0, queued = 0, executed = 0, failure = 0, epoch = 0;
            const reserve = () => {
                if (!active || failure) throw new TypeErrorCtor('Microtask task is unavailable');
                if (pending >= 1024 || queued >= 4096) {
                    failure = 2;
                    throw new TypeErrorCtor('Microtask resource limit exceeded');
                }
                ++pending; ++queued;
                const owner = epoch;
                let state = 0;
                return {
                    commit(callback) {
                        if (state !== 0 || owner !== epoch || !active || failure || typeof callback !== 'function')
                            throw new TypeErrorCtor('Microtask reservation is unavailable');
                        state = 1;
                        apply(then, resolved, () => {
                            --pending;
                            if (!active || failure) return;
                            if (++executed > 4096) { failure = 2; return; }
                            try { callback(); }
                            catch { if (!failure) failure = 1; }
                        });
                    },
                    cancel() {
                        if (state !== 0) return;
                        state = 2;
                        if (owner === epoch) { --pending; --queued; }
                    }
                };
            };
            const tryReserve = () => {
                if (!active || failure || pending >= 1024 || queued >= 4096) return null;
                return reserve();
            };
            Object.defineProperty(globalThis, 'queueMicrotask', {
                enumerable: true, configurable: true, writable: true,
                value: function(callback) {
                    if (arguments.length === 0 || typeof callback !== 'function')
                        throw new TypeErrorCtor('queueMicrotask requires a callable argument');
                    reserve().commit(callback);
                }
            });
            const controller = operation => {
                if (operation === 'begin') {
                    if (active || pending !== 0) return 3;
                    queued = executed = failure = 0; active = true; ++epoch;
                    return 0;
                }
                if (operation === 'end') active = false;
                return failure || (pending !== 0 ? 3 : 0);
            };
            Object.defineProperty(controller, 'reserve', {value: reserve});
            Object.defineProperty(controller, 'tryReserve', {value: tryReserve});
            return controller;
        })()
        """;
}
