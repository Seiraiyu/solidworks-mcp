using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Mcp.Tests;

public class AddinLoaderTests
{
    static DateTime Soon => DateTime.UtcNow.AddSeconds(10);

    static AddinLoader Loader(FakeAttach attach, Func<bool> pipeUp, FakeRegistration? registration = null, FakeInspector? inspector = null) =>
        new AddinLoader(attach, registration ?? new FakeRegistration(), new FakePipes(n => n == "solidworks-mcp-7" && pipeUp()))
        {
            PipeWait = TimeSpan.FromMilliseconds(300),
            Inspector = inspector ?? new FakeInspector(),
        };

    [Fact]
    public async Task A_serving_pipe_needs_no_load()
    {
        var attach = new FakeAttach((_, _) => throw new InvalidOperationException("must not load"));
        var result = await Loader(attach, () => true).EnsureLoadedAsync(7, Soon);
        Assert.True(result.AlreadyLoaded);
        Assert.Equal(0, attach.Loads);
    }

    [Fact]
    public async Task Not_registered_is_addin_not_loaded_saying_register()
    {
        var attach = new FakeAttach((_, _) => 0);
        var registration = new FakeRegistration { Info = new AddinRegistrationInfo(false, null, false) };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false, registration).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.AddinNotLoaded, e.Code);
        Assert.Contains("swmcp addin register", e.Message);
        Assert.Equal(0, attach.Loads);
    }

    [Fact]
    public async Task A_SOLIDWORKS_still_starting_is_sw_starting_and_is_not_loaded()
    {
        var attach = new FakeAttach((_, _) => 0) { Readiness = new SolidWorksReadiness(false, "it shows no SOLIDWORKS main window yet") };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.SwStarting, e.Code);
        Assert.Contains("no SOLIDWORKS main window", e.Message);
        Assert.Equal(0, attach.Loads);
    }

    [Fact]
    public async Task Loads_the_registered_dll_and_waits_for_the_pipe()
    {
        bool up = false;
        (int, string)? asked = null;
        var attach = new FakeAttach((pid, path) => { asked = (pid, path); up = true; return 0; });
        var result = await Loader(attach, () => up).EnsureLoadedAsync(7, Soon);
        Assert.False(result.AlreadyLoaded);
        Assert.Equal(0, result.LoadAddInResult);
        Assert.Equal((7, @"C:\addin\SwAgent.AddIn.dll"), asked);
    }

    [Fact]
    public async Task A_pipe_that_never_appears_is_remembered_until_forgotten()
    {
        var attach = new FakeAttach((_, _) => 2);
        var loader = Loader(attach, () => false);
        var first = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.AddinNotLoaded, first.Code);
        Assert.Equal(2L, first.Error.Details!["load_addin_result"]);
        Assert.Contains("sw_reconnect", first.Message);

        var again = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
        Assert.Equal(first.Message, again.Message);
        Assert.Equal(1, attach.Loads);

        loader.Forget(7);
        await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
        Assert.Equal(2, attach.Loads);
    }

    [Fact]
    public async Task A_deadline_shorter_than_the_load_is_busy_and_the_next_call_waits_without_loading_again()
    {
        bool up = false;
        var attach = new FakeAttach((_, _) => 0);
        var loader = Loader(attach, () => up);
        loader.PipeWait = TimeSpan.FromSeconds(30);
        var e = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, DateTime.UtcNow.AddMilliseconds(200)));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Equal(false, e.Error.Details!["started"]);

        _ = Task.Delay(200).ContinueWith(_ => up = true);
        var result = await loader.EnsureLoadedAsync(7, Soon);
        Assert.False(result.AlreadyLoaded);
        Assert.Equal(1, attach.Loads);
    }

    [Fact]
    public async Task A_LoadAddIn_failure_is_api_error_with_the_log_directory()
    {
        var attach = new FakeAttach((_, _) => throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS (process 7) failed ISldWorks.LoadAddIn: E_FAIL"));
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.ApiError, e.Code);
        Assert.Equal(AddinLoader.LogDirectory, e.Error.Details!["log_directory"]);
    }

    [Fact]
    public async Task LoadAddIn_never_runs_twice_while_one_is_in_flight()
    {
        using var gate = new ManualResetEventSlim(false);
        bool up = false;
        var attach = new FakeAttach((_, _) => { gate.Wait(TimeSpan.FromSeconds(30)); up = true; return 0; });
        var loader = Loader(attach, () => up);
        var first = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, DateTime.UtcNow.AddMilliseconds(200)));
        Assert.Equal(ErrorCode.Busy, first.Code);
        Assert.Equal(true, first.Error.Details!["loading"]);
        Assert.True(loader.IsLoading(7));
        var second = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, DateTime.UtcNow.AddMilliseconds(200)));
        Assert.Equal(ErrorCode.Busy, second.Code);

        gate.Set();
        var done = await loader.EnsureLoadedAsync(7, Soon);
        Assert.Equal(1, attach.Loads);
        Assert.True(done.AlreadyLoaded || done.LoadAddInResult == 0);
    }

    [Fact]
    public async Task A_load_that_fails_before_it_is_recorded_is_not_left_behind()
    {
        // The COM call completes synchronously, so the whole load (busy, then its finally) runs before
        // EnsureLoadedAsync has recorded it. A load left recorded would answer busy forever without loading again.
        int calls = 0;
        bool up = false;
        var attach = new FakeAttach((_, _) =>
        {
            if (++calls == 1)
            {
                throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS (process 7) failed ISldWorks.LoadAddIn (0x8001010A): retry later",
                    new JsonObject { ["hresult"] = "0x8001010A" });
            }
            up = true;
            return 0;
        });
        var loader = Loader(attach, () => up);
        loader.StartComCall = (call, _) =>
        {
            try
            {
                return Task.FromResult(call());
            }
            catch (Exception e)
            {
                return Task.FromException<int>(e);
            }
        };

        Assert.Equal(ErrorCode.Busy, (await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon))).Code);
        Assert.False(loader.IsLoading(7));
        var result = await loader.EnsureLoadedAsync(7, Soon);
        Assert.Equal(0, result.LoadAddInResult);
        Assert.Equal(2, attach.Loads);
        Assert.False(loader.IsLoading(7));
    }

    [Fact]
    public async Task A_LoadAddIn_SOLIDWORKS_rejected_as_busy_is_busy_and_not_remembered()
    {
        int calls = 0;
        bool up = false;
        var attach = new FakeAttach((_, _) =>
        {
            if (++calls == 1)
            {
                throw new SwAgentException(ErrorCode.ApiError, "SOLIDWORKS (process 7) failed ISldWorks.LoadAddIn (0x80010001): call rejected",
                    new JsonObject { ["hresult"] = "0x80010001" });
            }
            up = true;
            return 0;
        });
        var loader = Loader(attach, () => up);
        var e = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.Busy, e.Code);
        Assert.Equal("0x80010001", e.Error.Details!["hresult"]);
        await loader.EnsureLoadedAsync(7, Soon); // not remembered: the next call loads
        Assert.Equal(2, attach.Loads);
    }

    [Fact]
    public async Task A_probe_SOLIDWORKS_does_not_answer_within_the_deadline_is_sw_starting()
    {
        using var gate = new ManualResetEventSlim(false);
        var attach = new SlowProbe(gate);
        var loader = new AddinLoader(attach, new FakeRegistration(), new FakePipes(_ => false));
        var e = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, DateTime.UtcNow.AddMilliseconds(300)));
        Assert.Equal(ErrorCode.SwStarting, e.Code);
        Assert.Contains("does not answer yet", e.Message);
        gate.Set();
    }

    /// <summary>A SOLIDWORKS whose readiness probe hangs until released.</summary>
    sealed class SlowProbe : ISolidWorksAttach
    {
        readonly ManualResetEventSlim _gate;

        public SlowProbe(ManualResetEventSlim gate)
        {
            _gate = gate;
        }

        public SolidWorksReadiness Probe(int processId)
        {
            _gate.Wait(TimeSpan.FromSeconds(30));
            return SolidWorksReadiness.Yes;
        }

        public bool IsHung(int processId) => false;

        public int LoadAddIn(int processId, string dllPath) => throw new InvalidOperationException("must not load");
    }

    [Theory]
    [InlineData(34, "solidworks-mcp 0.4.0")]
    [InlineData(36, "once its live suites pass")]
    public async Task An_unsupported_SOLIDWORKS_is_refused_before_LoadAddIn(int major, string says)
    {
        var attach = new FakeAttach((_, _) => throw new InvalidOperationException("must not load"));
        var inspector = new FakeInspector { Version = new Version(major, 4, 0, 78) };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false, inspector: inspector).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.SwUnsupportedVersion, e.Code);
        Assert.Contains(says, e.Message);
        Assert.Equal($"{major}.4.0.78", e.Error.Details!["found"]);
        Assert.Equal(7L, e.Error.Details["process_id"]);
        Assert.Equal(0, attach.Loads);
    }

    [Fact]
    public async Task An_unreadable_version_does_not_stop_the_load()
    {
        bool up = false;
        var attach = new FakeAttach((_, _) => { up = true; return 0; });
        var result = await Loader(attach, () => up, inspector: new FakeInspector { Version = null }).EnsureLoadedAsync(7, Soon);
        Assert.Equal(1, attach.Loads);
        Assert.False(result.AlreadyLoaded);
    }

    [Fact]
    public async Task A_LoadAddIn_that_never_returns_ends_in_addin_not_loaded()
    {
        var attach = new FakeAttach((_, _) => 0);
        var loader = Loader(attach, () => false);
        loader.LoadAddInBound = TimeSpan.FromMilliseconds(200);
        loader.StartComCall = (_, _) => new TaskCompletionSource<int>().Task;
        var far = DateTime.UtcNow.AddSeconds(30);

        var e = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, far));
        Assert.Equal(ErrorCode.AddinNotLoaded, e.Code);
        Assert.Contains("has not returned from LoadAddIn", e.Message);
        Assert.Equal(true, e.Error.Details!["load_addin_pending"]);
        Assert.False(loader.IsLoading(7));
        var again = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, far));
        Assert.Equal(e.Message, again.Message);
    }

    [Fact]
    public async Task A_pipe_that_never_appears_says_whether_SOLIDWORKS_activated_the_addin()
    {
        string dir = Path.Combine(Path.GetTempPath(), "swagent-loader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var loader = Loader(new FakeAttach((_, _) => 0), () => false);
            loader.AddinLogDirectory = dir;
            var e = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
            Assert.Equal(ErrorCode.AddinNotLoaded, e.Code);
            Assert.Contains("did not activate the add-in", e.Message);
            Assert.Equal(false, e.Error.Details!["activated"]);
            Assert.Equal(@"C:\addin\SwAgent.AddIn.dll", ((JsonObject)e.Error.Details["registration"]!)["path"]);

            loader.Forget(7);
            File.WriteAllText(Path.Combine(dir, $"addin-{DateTime.Now:yyyyMMdd}.log"),
                "x INFO  [1] loader: ConnectToSW (process 7, sldworks 35.0.0.5115, loader 0.5.0)\r\n" +
                "x ERROR [1] loader: refused (process 7): solidworks-mcp supports SOLIDWORKS 2027; this SOLIDWORKS is SOLIDWORKS 2028 (36.0.0.1)\r\n");
            var refused = await Assert.ThrowsAsync<SwAgentException>(() => loader.EnsureLoadedAsync(7, Soon));
            Assert.Equal(ErrorCode.SwUnsupportedVersion, refused.Code);
            Assert.Contains("SOLIDWORKS 2028 (36.0.0.1)", refused.Message);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Missing_from_the_ROT_at_another_elevation_is_elevation_mismatch()
    {
        var attach = new FakeAttach((_, _) => 0) { Readiness = new SolidWorksReadiness(false, ComSolidWorksAttach.NotInRunningObjectTable) };
        var inspector = new FakeInspector
        {
            SelfToken = new ProcessToken(true, ProcessToken.High),
            SolidWorksToken = new ProcessToken(false, ProcessToken.Medium),
        };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false, inspector: inspector).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.ElevationMismatch, e.Code);
        Assert.Contains("Run as administrator", e.Message);
        Assert.Equal(true, ((JsonObject)e.Error.Details!["swmcp"]!)["elevated"]);
        Assert.Equal("medium", ((JsonObject)e.Error.Details["solidworks"]!)["integrity"]);
        Assert.Equal(0, attach.Loads);
    }

    [Fact]
    public async Task Missing_from_the_ROT_at_the_same_level_is_still_starting()
    {
        var attach = new FakeAttach((_, _) => 0) { Readiness = new SolidWorksReadiness(false, ComSolidWorksAttach.NotInRunningObjectTable) };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.SwStarting, e.Code);
    }

    [Fact]
    public async Task An_unreadable_SOLIDWORKS_token_from_a_process_that_is_not_elevated_is_elevation_mismatch()
    {
        var attach = new FakeAttach((_, _) => 0) { Readiness = new SolidWorksReadiness(false, ComSolidWorksAttach.NotInRunningObjectTable) };
        var inspector = new FakeInspector { SolidWorksToken = null };
        var e = await Assert.ThrowsAsync<SwAgentException>(() => Loader(attach, () => false, inspector: inspector).EnsureLoadedAsync(7, Soon));
        Assert.Equal(ErrorCode.ElevationMismatch, e.Code);
        Assert.Null(e.Error.Details!["solidworks"]);
    }
}