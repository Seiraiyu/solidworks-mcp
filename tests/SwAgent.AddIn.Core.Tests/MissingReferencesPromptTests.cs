using System;
using System.Linq;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Core.Tests;

/// <summary>
/// 7.C live run: SOLIDWORKS 2027 SP0 follows a silent open of an assembly with a missing component file with its
/// "Unable to locate 1 references" task dialog, whose text and buttons Win32 cannot read. document.open expects it for a
/// short wait and closes it with Cancel; nothing else is touched.
/// </summary>
public class MissingReferencesPromptTests
{
    static readonly DateTime T0 = new DateTime(2026, 11, 27, 23, 25, 22, DateTimeKind.Utc);

    static (DialogWatch Watch, FakeWindows Windows, CapturingReply Events, RequestLedger Ledger, MemoryLog Log) Make()
    {
        var windows = new FakeWindows();
        var ledger = new RequestLedger();
        var hub = new EventHub(new MemoryLog(), () => T0);
        var events = new CapturingReply();
        hub.Attach(events);
        var log = new MemoryLog();
        return (new DialogWatch(windows, ledger, hub, log, () => T0), windows, events, ledger, log);
    }

    static LedgerEntry Running(RequestLedger ledger, long id, CapturingReply reply)
    {
        ledger.Enqueue(Requests.Echo(id, "x"), T0, reply);
        ledger.TryStart(T0, out var entry, out _);
        return entry!;
    }

    /// <summary>The 2027 prompt as Win32 reads it: a task dialog with a title and nothing else readable.</summary>
    static NativeDialog Prompt(long hwnd, params string[] buttons) =>
        new NativeDialog(new IntPtr(hwnd), "SOLIDWORKS Design", Array.Empty<string>(),
            buttons.Select((b, i) => new NativeButton(new IntPtr(hwnd * 10 + i), i + 1, b)).ToList(), "#32770");

    static DialogExpectation Expect(DialogWatch watch, DateTime? until = null) =>
        watch.Expect("document.open listed missing files of placing.SLDASM", MissingReferencesPrompt.Matches, until ?? T0.AddSeconds(5));

    [Fact]
    public void The_prompt_within_the_wait_is_closed_with_Cancel_and_not_reported_to_the_open()
    {
        var (watch, windows, events, ledger, log) = Make();
        var reply = new CapturingReply();
        var open = Running(ledger, 71, reply);
        var expected = Expect(watch);
        windows.Show(Prompt(900));
        watch.Tick();

        Assert.Equal(new[] { "close" }, windows.Actions.ToArray());
        Assert.True(expected.Fulfilled);
        Assert.Equal("SOLIDWORKS Design", expected.Closed!.Title);
        Assert.Equal(T0, expected.ClosedAt);
        Assert.False(open.IsAnswered);
        Assert.Empty(reply.Lines);
        Assert.Equal(new[] { "dialog.opened", "dialog.answered" }, Dialogs.Kinds(events));
        Assert.Contains(log.Lines, l => l.Contains("\"SOLIDWORKS Design\" closed with Cancel at 2026-11-27T23:25:22") && l.Contains("placing.SLDASM"));
    }

    [Fact]
    public void A_readable_Cancel_button_is_pressed_and_nothing_else()
    {
        var (watch, windows, _, _, _) = Make();
        var expected = Expect(watch);
        windows.Show(Prompt(901, "Find missing references", "Suppress all missing components", "Cancel"));
        watch.Tick();
        Assert.Equal(new[] { "press Cancel" }, windows.Actions.ToArray());
        Assert.True(expected.Fulfilled);
    }

    [Fact]
    public void No_prompt_within_the_wait_touches_nothing()
    {
        var (watch, windows, _, _, _) = Make();
        var expected = Expect(watch);
        watch.Tick();
        expected.Dispose();
        windows.Show(Prompt(902));
        watch.Tick();
        Assert.False(expected.Fulfilled);
        Assert.Empty(windows.Actions);
        Assert.Equal("SOLIDWORKS Design", watch.Current!.Title);
    }

    [Fact]
    public void A_prompt_after_the_wait_is_left_to_the_dialog_handling()
    {
        var (watch, windows, _, ledger, _) = Make();
        var reply = new CapturingReply();
        var open = Running(ledger, 72, reply);
        var expected = Expect(watch, T0.AddSeconds(-1));
        windows.Show(Prompt(903));
        watch.Tick();
        Assert.False(expected.Fulfilled);
        Assert.Empty(windows.Actions);
        Assert.Equal(ErrorCode.DialogOpen, reply.Next().Error!.Code);
        Assert.Equal("dialog_open", open.AnsweredAs);
    }

    [Theory]
    [InlineData("SOLIDWORKS", "Save changes to placing?", "#32770")]
    [InlineData("SOLIDWORKS Design", "", "SWDialog")]
    [InlineData("Rebuild Errors", "", "#32770")]
    [InlineData("Login - 3DEXPERIENCE ID", "", "#32770")]
    public void An_unrelated_dialog_during_the_wait_is_left_alone_and_reported(string title, string text, string className)
    {
        var (watch, windows, _, ledger, _) = Make();
        var reply = new CapturingReply();
        Running(ledger, 73, reply);
        var expected = Expect(watch);
        windows.Show(new NativeDialog(new IntPtr(904), title, text.Length == 0 ? Array.Empty<string>() : new[] { text },
            new[] { new NativeButton(new IntPtr(9040), 1, "OK"), new NativeButton(new IntPtr(9041), 2, "Cancel") }, className));
        watch.Tick();
        Assert.Empty(windows.Actions);
        Assert.False(expected.Fulfilled);
        Assert.Equal(ErrorCode.DialogOpen, reply.Next().Error!.Code);
    }

    [Fact]
    public void A_readable_dialog_without_Cancel_is_not_the_prompt()
    {
        Assert.False(MissingReferencesPrompt.Matches(Prompt(905, "OK")));
        Assert.True(MissingReferencesPrompt.Matches(Prompt(906)));
        Assert.True(MissingReferencesPrompt.Matches(new NativeDialog(new IntPtr(907), "SOLIDWORKS Design", new[] { "Unable to locate 1 references" },
            new[] { new NativeButton(new IntPtr(9070), 2, "Cancel") }, "#32770")));
    }
}
