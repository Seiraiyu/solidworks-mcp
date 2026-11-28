using System.Diagnostics;
using Xunit;

namespace SwAgent.Live.Tests;

public class CanaryTests
{
    [Fact]
    public void The_exit_code_of_a_process_this_test_did_not_start_is_reported_without_throwing()
    {
        // 7.C canary run: SOLIDWORKS crashed as expected, but reading ExitCode of a process found by id threw
        // InvalidOperationException and turned the measurement into a failure.
        using var started = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 2 127.0.0.1 >nul & exit 3") { CreateNoWindow = true, UseShellExecute = false })!;
        using var found = Process.GetProcessById(started.Id);
        Assert.True(found.WaitForExit(30_000));
        string code = Canary.ExitCodeOf(found);
        Assert.True(code == "3" || code == "not readable", code);
    }
}
