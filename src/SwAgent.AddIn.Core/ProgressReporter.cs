using System;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// Turns a long call's progress steps into operation.progress events, and answers false (stop) from the first step after
/// the request's deadline (design 1124: a long bookmark export stops cleanly at its deadline).
/// </summary>
public sealed class ProgressReporter
{
    readonly EventHub _events;
    readonly IOperationContext _context;
    readonly Func<DateTime> _utcNow;

    public ProgressReporter(EventHub events, IOperationContext context, Func<DateTime> utcNow)
    {
        _events = events;
        _context = context;
        _utcNow = utcNow;
    }

    /// <summary>How many steps were reported.</summary>
    public int Steps { get; private set; }

    /// <summary>True once a step answered stop because the deadline had passed.</summary>
    public bool Cancelled { get; private set; }

    public bool Step(int actual, int total)
    {
        Steps++;
        _events.Publish("operation.progress", new OperationProgressEvent { Method = _context.Method, Actual = actual, Total = total });
        if (_utcNow() < _context.DeadlineUtc) return true;
        if (!Cancelled) _context.Log.Warn($"{_context.Method}: the deadline passed at step {actual} of {total}; asking for the work to stop");
        Cancelled = true;
        return false;
    }
}
