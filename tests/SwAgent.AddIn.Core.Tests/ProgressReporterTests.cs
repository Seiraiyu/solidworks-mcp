using System;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

public class ProgressReporterTests
{
    static readonly DateTime T0 = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    sealed class Ctx : IOperationContext
    {
        public string Method => "platform.bookmark_export";
        public DateTime DeadlineUtc => T0.AddSeconds(10);
        public MemoryLog Lines { get; } = new MemoryLog();
        public ILog Log => Lines;
    }

    [Fact]
    public void Each_step_is_an_event_until_the_deadline_then_a_cancel()
    {
        var now = T0;
        var events = new EventHub(new MemoryLog(), () => now);
        var ctx = new Ctx();
        var progress = new ProgressReporter(events, ctx, () => now);
        Assert.True(progress.Step(1, 4));
        Assert.Equal(1L, events.LastSeq);
        Assert.False(progress.Cancelled);
        now = T0.AddSeconds(11);
        Assert.False(progress.Step(2, 4));
        Assert.False(progress.Step(3, 4));
        Assert.True(progress.Cancelled);
        Assert.Equal(3, progress.Steps);
        Assert.Equal(3L, events.LastSeq);
        Assert.True(ctx.Lines.Contains("the deadline passed at step 2 of 4"));
    }
}
