using System.Collections.Generic;
using System.Linq;
using SwAgent.Contracts;

namespace SwAgent.AddIn.Core;

/// <summary>
/// A body's area, mm², from what SOLIDWORKS reads in metres. A solid body's is IBody2.GetMassProperties' area (index 4).
/// A surface body's is the sum of its faces' IFace2.GetArea: for a sheet body GetMassProperties' index 4 is the length of
/// its boundary, not its area (plan 11.D's diagnostic pass on SOLIDWORKS 2027: every surface read its perimeter, to the
/// digit), which made 11.A's body.list and ModelChange surface areas wrong.
/// </summary>
public static class BodyArea
{
    const double M2ToMm2 = 1e6;

    public static double Mm2(BodyKind kind, double massPropertiesAreaM2, IEnumerable<double> faceAreasM2) =>
        (kind == BodyKind.Solid ? massPropertiesAreaM2 : faceAreasM2.Sum()) * M2ToMm2;
}
