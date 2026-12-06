using System.Reflection;
using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;
using Xunit;

namespace VisualWeb.Engine.Scripting.Tests;

public sealed class PrivateMicrotaskSchedulerTests
{
    private sealed class Harness : IDisposable
    {
        private readonly V8ScriptEngine engine = new();
        private readonly ScriptObject controller;
        private readonly ScriptObject test;

        public Harness()
        {
            var bindings = typeof(V8ScriptHost).Assembly.GetType("VisualWeb.Engine.Scripting.MicrotaskBindings")!;
            var bootstrap = (string)bindings.GetField("Bootstrap", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
            controller = (ScriptObject)engine.Evaluate(bootstrap);
            using var factory = (ScriptObject)engine.Evaluate("""
                controller => {
                    let reservation, other, order = [], count = 0;
                    return source => eval(source);
                }
                """);
            test = (ScriptObject)factory.InvokeAsFunction(controller)!;
        }

        public int Status(string operation) => (int)controller.InvokeAsFunction(operation)!;
        public object Run(string source) => test.InvokeAsFunction(source)!;

        public void Dispose()
        {
            test.Dispose();
            controller.Dispose();
            engine.Dispose();
        }
    }

    [Fact]
    public void ReservedNotificationUsesNativeFifoAndCapturedIntrinsics()
    {
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        h.Run("""
            reservation=controller.reserve();
            Promise.resolve().then(()=>order.push('promise'));
            queueMicrotask(()=>order.push('queue'));
            globalThis.queueMicrotask=()=>{throw 'tampered'};
            Promise.prototype.then=()=>{throw 'tampered'};
            Promise.prototype.constructor={get [Symbol.species](){throw 'tampered'}};
            globalThis.Promise=null; globalThis.TypeError=null;
            reservation.commit(()=>order.push('notification'));
            """);
        Assert.Equal("promise,queue,notification", h.Run("order.join(',')"));
        Assert.Equal(0, h.Status("end"));
        Assert.Equal("undefined,undefined", h.Run("[typeof globalThis.__visualwebMicrotasks,typeof globalThis.clr].join(',')"));
    }

    [Fact]
    public void CancellationReleasesOnlyUncommittedReservationAndStaleTokensCannotAffectNewTasks()
    {
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        h.Run("reservation=controller.reserve(); reservation.cancel(); reservation.cancel()");
        Assert.Equal(0, h.Status("end"));
        Assert.Equal(0, h.Status("begin"));
        h.Run("other=controller.reserve(); reservation.cancel(); other.commit(()=>count++); other.cancel()");
        Assert.Equal(1, h.Run("count"));
        Assert.Equal(0, h.Status("end"));
        Assert.Equal(0, h.Status("begin"));
        h.Run("reservation=controller.reserve()");
        Assert.Equal(3, h.Status("end"));
        h.Run("reservation.cancel()");
        Assert.Equal(0, h.Status("begin"));
        h.Run("reservation.cancel(); queueMicrotask(()=>count++)");
        Assert.Equal(2, h.Run("count"));
        Assert.Equal(0, h.Status("end"));
    }

    [Fact]
    public void PendingReservationsAndQueueMicrotasksShareExactCapacityAndLatchCaughtFailures()
    {
        using (var exact = new Harness())
        {
            Assert.Equal(0, exact.Status("begin"));
            exact.Run($$"""
                reservation=controller.reserve();
                for(let i=1;i<{{V8ScriptHost.MaxPendingMicrotasks}};i++) queueMicrotask(()=>count++);
                reservation.commit(()=>count++);
                """);
            Assert.Equal(V8ScriptHost.MaxPendingMicrotasks, exact.Run("count"));
            Assert.Equal(0, exact.Status("end"));
        }
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        h.Run($$"""
            reservation=controller.reserve();
            for(let i=1;i<{{V8ScriptHost.MaxPendingMicrotasks}};i++) queueMicrotask(()=>{});
            try { other=controller.reserve(); count=42; } catch {}
            reservation.cancel();
            """);
        Assert.Equal(0, h.Run("count"));
        Assert.Equal(2, h.Status("end"));
    }

    [Fact]
    public void TotalBudgetIsSharedAcrossCheckpointsAndCommittedTokensCannotRefundIt()
    {
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        for (var i = 0; i < V8ScriptHost.MaxMicrotasksPerExecution; i++)
        {
            h.Run(i % 2 == 0
                ? "reservation=controller.reserve(); reservation.commit(()=>{}); reservation.cancel()"
                : "queueMicrotask(()=>{})");
        }
        Assert.Equal(0, h.Status("checkpoint"));
        h.Run("try { controller.reserve(); } catch {}");
        Assert.Equal(2, h.Status("end"));
    }

    [Fact]
    public void CancelBeforeCommitReclaimsCapacityButInvalidCommitsNeverEnqueue()
    {
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        h.Run($$"""
            for(let i=0;i<{{V8ScriptHost.MaxMicrotasksPerExecution}};i++) {
                reservation=controller.reserve(); reservation.cancel();
            }
            try { reservation.commit(()=>count++); } catch {}
            reservation=controller.reserve(); reservation.commit(()=>count++);
            try { reservation.commit(()=>count++); } catch {}
            """);
        Assert.Equal(1, h.Run("count"));
        Assert.Equal(0, h.Status("end"));
        h.Run("try { controller.reserve(); count=99; } catch {}");
        Assert.Equal(1, h.Run("count"));
    }

    [Fact]
    public void QueueMicrotaskAlsoFailsWhenReservationsExhaustPendingAndTotalBudgets()
    {
        using (var pending = new Harness())
        {
            Assert.Equal(0, pending.Status("begin"));
            pending.Run($$"""
                let reservations=[];
                for(let i=0;i<{{V8ScriptHost.MaxPendingMicrotasks}};i++) reservations.push(controller.reserve());
                try { queueMicrotask(()=>count++); } catch {}
                for(const r of reservations) r.cancel();
                """);
            Assert.Equal(2, pending.Status("end"));
        }
        using var total = new Harness();
        Assert.Equal(0, total.Status("begin"));
        for (var i = 0; i < V8ScriptHost.MaxMicrotasksPerExecution; i++)
        {
            total.Run("reservation=controller.reserve(); reservation.commit(()=>{})");
        }
        total.Run("reservation.cancel(); try { queueMicrotask(()=>count++); } catch {}");
        Assert.Equal(2, total.Status("end"));
    }

    [Fact]
    public void NotificationFailuresLatchAndSuppressLaterCallbacks()
    {
        using var h = new Harness();
        Assert.Equal(0, h.Status("begin"));
        h.Run("reservation=controller.reserve(); reservation.commit(()=>{throw Error('failed')}); queueMicrotask(()=>count++)");
        Assert.Equal(0, h.Run("count"));
        Assert.Equal(1, h.Status("end"));
        Assert.Equal(0, h.Status("begin"));
        h.Run("queueMicrotask(()=>count++)");
        Assert.Equal(1, h.Run("count"));
        Assert.Equal(0, h.Status("end"));
    }
}
