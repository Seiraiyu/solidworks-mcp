using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>What the equation operations share (design 1123, Equations; plan 9.C): equations as results report them, found by target, solved and checked.</summary>
public static class EquationScopes
{
    /// <summary>Each equation as equation.list reports it.</summary>
    public static List<Equation> Of(ISwDocument doc, EquationTable table) => table.Equations.Select(e => Of(doc, e)).ToList();

    /// <summary>One equation as equation.list reports it: a dimension's value read from the dimension, in mm or degrees.</summary>
    public static Equation Of(ISwDocument doc, EquationFacts e)
    {
        EquationText.TrySplit(e.Text, out string target, out string expression);
        var kind = e.GlobalVariable ? EquationKind.GlobalVariable : EquationText.IsDimension(target) ? EquationKind.Dimension : EquationKind.Suppression;
        var eq = new Equation
        {
            Index = e.Index, Text = e.Text, Kind = kind, Target = target, Expression = expression,
            AllConfigurations = e.AllConfigurations, Suppressed = e.Suppressed, Error = e.Error,
        };
        if (kind == EquationKind.GlobalVariable)
        {
            eq.Value = e.Value;
        }
        else if (kind == EquationKind.Dimension)
        {
            var d = doc.DimensionNamed(target, null);
            eq.Value = d?.Value;
            eq.Unit = d == null ? null : d.Angle ? "deg" : "mm";
        }
        else
        {
            eq.State = EquationText.State(expression);
        }
        return eq;
    }

    /// <summary>The equation for this target, in any case, or null.</summary>
    public static EquationFacts? Find(EquationTable table, string target) =>
        table.Equations.FirstOrDefault(e => EquationText.SameTarget(EquationText.TargetOf(e.Text), target));

    /// <summary>invalid_argument when the equations are linked to an external file: they are listed, not changed (design 1123, Out).</summary>
    public static void RequireNotLinked(EquationTable table, string operation)
    {
        if (table.LinkedFile == null) return;
        throw new SwAgentException(ErrorCode.InvalidArgument,
            $"{operation}: the equations are linked to the file {table.LinkedFile}; change them there, not through {operation}",
            new JsonObject { ["field"] = "document", ["linked_file"] = table.LinkedFile });
    }
}

public sealed class EquationListOperation : Operation<EquationListRequest, EquationListResult>
{
    readonly AddInServices _services;

    public EquationListOperation(AddInServices services)
    {
        _services = services;
    }

    protected override EquationListResult Run(EquationListRequest request, IOperationContext context)
    {
        var doc = DocumentLocator.FindModel(_services.SolidWorks, request.Document, Name);
        var table = doc.Equations();
        return new EquationListResult
        {
            Document = doc.Info(),
            Equations = EquationScopes.Of(doc, table),
            LengthUnit = table.LengthUnit,
            AngleUnit = table.AngleUnit,
            LinkedFile = table.LinkedFile,
        };
    }

    /// <summary>Read again, the same equations are there in the same order.</summary>
    protected override void Verify(EquationListRequest request, EquationListResult result, IOperationContext context)
    {
        var doc = DocumentLocator.Find(_services.SolidWorks, DocumentKeys.Of(result.Document));
        if (!doc.Equations().Equations.Select(e => e.Text).SequenceEqual(result.Equations.Select(e => e.Text)))
            throw new SwAgentException(ErrorCode.VerificationFailed, "the equations changed while they were read; ask again");
    }
}
