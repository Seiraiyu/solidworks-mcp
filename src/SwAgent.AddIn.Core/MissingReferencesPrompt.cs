using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace SwAgent.AddIn.Core;

/// <summary>
/// SOLIDWORKS 2027 SP0, unlike 2026 SP4, follows a silent open of an assembly whose component files are missing with a
/// task dialog, "Unable to locate N references" (Find missing references / Suppress all missing components / Cancel),
/// shown just after OpenDoc6 returns; Win32 reads its title and nothing else (7.C live run). document.open expects it for
/// a short wait after an open that listed missing files and closes it with Cancel, which leaves the components missing,
/// as 2026 SP4 did. Any other dialog is left to the dialog watch's usual handling.
/// </summary>
public static class MissingReferencesPrompt
{
    /// <summary>The name document.open adds to its warnings when it cancelled the prompt.</summary>
    public const string WarningName = "missing_references_prompt_cancelled";

    /// <summary>How long document.open waits for the prompt, pumping SOLIDWORKS' messages so it can show.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    const string DialogClass = "#32770";

    /// <summary>
    /// A dialog class window titled as SOLIDWORKS (never a sign-in or licence window), whose text, if any could be read,
    /// is about locating references, and whose buttons, if any could be read, include Cancel.
    /// </summary>
    public static bool Matches(NativeDialog dialog)
    {
        if (!string.Equals(dialog.ClassName, DialogClass, StringComparison.Ordinal)) return false;
        if (!dialog.Title.StartsWith("SOLIDWORKS", StringComparison.OrdinalIgnoreCase) || DialogGuards.NeedsPerson(dialog.Title)) return false;
        string text = string.Join("\n", dialog.Text);
        if (text.Length > 0 && !(text.IndexOf("locate", StringComparison.OrdinalIgnoreCase) >= 0 && text.IndexOf("reference", StringComparison.OrdinalIgnoreCase) >= 0))
            return false;
        return dialog.Buttons.Count == 0 || DialogButtons.Find(dialog, "Cancel") != null;
    }

    /// <summary>
    /// UI thread, right after an open that listed missing files of <paramref name="path"/>: pumps messages for at most
    /// <see cref="Wait"/> while the dialog watch closes the prompt if it shows. True when it was closed.
    /// </summary>
    public static bool WaitAndCancel(DialogWatch? watch, string path, Func<DateTime> utcNow)
    {
        if (watch == null) return false;
        using var expected = watch.Expect($"document.open listed missing files of {path}", Matches, utcNow() + Wait);
        var clock = Stopwatch.StartNew();
        while (!expected.Fulfilled && clock.Elapsed < Wait)
        {
            // The prompt is modal: when SOLIDWORKS shows it inside this pump, DoEvents returns once the watch has closed it.
            Application.DoEvents();
            Thread.Sleep(20);
        }
        return expected.Fulfilled;
    }
}
