using System;
using System.Collections.Generic;
using SwAgent.Contracts.Serialization;
using Xunit;

namespace SwAgent.Contracts.Tests;

public class EquationContractTests
{
    [Fact]
    public void Protocol_21_and_later_speak_equations()
    {
        Assert.True(Protocol.Version >= 21, $"protocol {Protocol.Version} speaks equations from 21 on");
    }

    [Fact]
    public void The_equation_family_has_a_default_deadline()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), OperationFamilies.DefaultDeadline("equation"));
    }

    [Fact]
    public void An_equation_round_trips_with_its_kind_in_snake_case()
    {
        var e = new Equation
        {
            Index = 1, Text = "\"D1@Boss-Extrude1\" = \"Width\"", Kind = EquationKind.Dimension, Target = "D1@Boss-Extrude1",
            Expression = "\"Width\"", Value = 40, Unit = "mm", AllConfigurations = true,
        };
        string json = JsonCodec.Serialize(e);
        Assert.Contains("\"kind\":\"dimension\"", json);
        Assert.Contains("\"all_configurations\":true", json);
        Assert.DoesNotContain("\"error\"", json);
        Assert.Equal(json, JsonCodec.Serialize(JsonCodec.Deserialize<Equation>(json)));
        Assert.Contains("\"kind\":\"global_variable\"", JsonCodec.Serialize(new Equation { Kind = EquationKind.GlobalVariable }));
    }

    [Fact]
    public void A_set_request_without_configurations_leaves_them_out()
    {
        string json = JsonCodec.Serialize(new EquationSetRequest { Equations = new List<EquationValue> { new EquationValue { Target = "Width", Expression = "40mm" } } });
        Assert.DoesNotContain("\"configurations\"", json);
        Assert.Contains("\"target\":\"Width\"", json);
        Assert.Contains("\"expression\":\"40mm\"", json);
    }

    [Fact]
    public void Equation_set_and_delete_answer_a_model_change()
    {
        Assert.IsAssignableFrom<IModelChangeResult>(new EquationChangeResult());
        Assert.False(OperationCatalog.Find("equation.set")!.ReadOnly);
        Assert.False(OperationCatalog.Find("equation.delete")!.ReadOnly);
        Assert.True(OperationCatalog.Find("equation.list")!.ReadOnly);
    }
}
