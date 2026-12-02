using System;
using System.Collections.Generic;
using System.Linq;
using EnoSwApiItf;
using EnoSwApiItf.Fakes;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using Xunit;

namespace SwAgent.AddIn.Tests;

public class PlatformRoutesTests
{
    readonly FakeSolidWorks _sw = new FakeSolidWorks { Platform = PlatformState.Online };
    readonly FakePlatform _fake = new FakePlatform();

    AddInServices Services(IReadOnlyList<PlatformEntryRoute> routes, bool diagnostics = true) =>
        new AddInServices(_sw, "0.1.0-test", new AgentRuntime("0.1.0-test", 0, NullLog.Instance, diagnosticsEnabled: diagnostics))
        {
            PlatformAddInPath = () => null,
            PlatformApiAssembly = () => typeof(IEnoSwApi).Assembly,
            PlatformRoutes = construct => routes.Where(r => construct || r.Name != PlatformEntryRoutes.TaskPaneInfra).ToList(),
        };

    static DiagPlatformRoutesResult Run(AddInServices services, bool construct = false)
    {
        IOperation op = new DiagPlatformRoutesOperation(services);
        var request = new DiagPlatformRoutesRequest { Construct = construct };
        var result = (DiagPlatformRoutesResult)op.Run(request, new TestContext());
        op.Verify(request, result, new TestContext());
        return result;
    }

    static PlatformProbeStep Step(DiagPlatformRoutesResult r, string name) => r.Steps.Single(s => s.Name == name);

    [Fact]
    public void Each_route_is_tried_and_the_first_that_binds_every_capability_is_named()
    {
        var routes = new[]
        {
            new PlatformEntryRoute(PlatformEntryRoutes.AddInClsid, () => null),
            new PlatformEntryRoute("addin_progid:EnoviaSW2.EnoviaSWAddIn", () => new object()),
            new PlatformEntryRoute(PlatformEntryRoutes.TaskPaneInfra, () => _fake.Entry),
        };
        var result = Run(Services(routes), construct: true);
        Assert.True(Step(result, "route addin_clsid").Ok);
        Assert.Null(Step(result, "route addin_clsid").Value);
        Assert.Equal("managed System.Object", Step(result, "route addin_progid:EnoviaSW2.EnoviaSWAddIn").Value);
        Assert.False(Step(result, "bind addin_progid:EnoviaSW2.EnoviaSWAddIn").Ok);
        Assert.Equal($"{PlatformMembers.Interfaces.Count}/{PlatformMembers.Interfaces.Count}", Step(result, "capabilities task_pane_infra").Value);
        Assert.Equal("connected", Step(result, "connection task_pane_infra").Value);
        Assert.Equal(PlatformEntryRoutes.TaskPaneInfra, result.Bound);
    }

    [Fact]
    public void Construction_runs_only_when_asked_and_a_route_that_throws_is_recorded()
    {
        var routes = new[]
        {
            new PlatformEntryRoute(PlatformEntryRoutes.AddInClsid, () => throw new System.Runtime.InteropServices.COMException("no")),
            new PlatformEntryRoute(PlatformEntryRoutes.TaskPaneInfra, () => _fake.Entry),
        };
        var result = Run(Services(routes));
        Assert.False(Step(result, "route addin_clsid").Ok);
        Assert.DoesNotContain(result.Steps, s => s.Name == "route task_pane_infra");
        Assert.Null(result.Bound);
    }

    [Fact]
    public void A_route_missing_a_capability_is_not_bound()
    {
        _fake.Missing.Add("IEnoSwOpen3");
        _fake.Missing.Add("IEnoSwOpen");
        var result = Run(Services(new[] { new PlatformEntryRoute(PlatformEntryRoutes.AddInClsid, () => _fake.Entry) }));
        Assert.Contains("missing: IEnoSwOpen3", Step(result, "capabilities addin_clsid").Value);
        Assert.Null(result.Bound);
    }

    [Fact]
    public void It_needs_diagnostics_on()
    {
        Assert.Equal(ErrorCode.InvalidArgument, Assert.Throws<SwAgentException>(() =>
            Run(Services(new PlatformEntryRoute[0], diagnostics: false))).Code);
    }

    [Fact]
    public void SOLIDWORKS_add_in_objects_are_asked_by_id()
    {
        _sw.PlatformObject = _fake.Entry;
        _sw.AddInObjects["EnoviaSW2.EnoviaSWAddIn"] = _fake;
        Assert.Same(_fake.Entry, _sw.AddInObject(PlatformMembers.AddInClsid));
        Assert.Same(_fake, _sw.AddInObject("EnoviaSW2.EnoviaSWAddIn"));
        Assert.Null(_sw.AddInObject("Other.Thing"));
    }
}
