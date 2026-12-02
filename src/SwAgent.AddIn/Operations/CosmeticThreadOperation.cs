using System;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn.Operations;

/// <summary>
/// feature.cosmetic_thread (design 1135, Cosmetic threads): a thread drawn on a hole or shaft, its size checked against
/// the cylinder before it is made, and what SOLIDWORKS made read back afterwards.
/// </summary>
public sealed class FeatureCosmeticThreadOperation : ModelChangeOperation<FeatureCosmeticThreadRequest, FeatureResult>
{
    const string What = "cosmetic thread";

    /// <summary>How close a depth or diameter must read back, mm.</summary>
    public const double ReadBackToleranceMm = 1e-6;

    CosmeticThreadSpec? _spec;
    object? _feature;

    public FeatureCosmeticThreadOperation(AddInServices services)
        : base(services)
    {
    }

    protected override string? DocumentOf(FeatureCosmeticThreadRequest request) => request.Document;

    protected override FeatureResult Change(ISwDocument doc, FeatureCosmeticThreadRequest request, ModelTransaction tx, IOperationContext context)
    {
        var (edge, _) = Services.References.Resolve(doc, request.Edge, "edge", ReferenceKind.Edge);
        var site = doc.ThreadSiteOf(edge)
            ?? throw FeatureFacts.Invalid("edge", $"edge: a cosmetic thread starts at a circular edge of a hole's or shaft's cylinder, and this is {EntityFilter.Describe(doc.Describe(edge))}");
        var spec = _spec = Spec(request, site);
        spec.Edge = edge;
        var feature = _feature = doc.CosmeticThread(spec)
            ?? throw FeatureFacts.NotMade(doc, spec.Size != null ? $"{spec.Size} {What}" : What, $"on {Where(site)}", "check that the edge is at an end of the cylinder and, for blind, that depth_mm fits on it");
        return FeatureFacts.Made(Services.References, doc, feature, tx);
    }

    static string Where(ThreadSite site) => FormattableString.Invariant($"a {site.DiameterMm:0.###} mm {(site.Hole ? "hole" : "shaft")}");

    /// <summary>The request as SOLIDWORKS takes it, every field checked against the cylinder: invalid_argument names the first that is wrong.</summary>
    internal static CosmeticThreadSpec Spec(FeatureCosmeticThreadRequest r, ThreadSite site)
    {
        var spec = new CosmeticThreadSpec { Hole = site.Hole, End = r.End ?? ThreadEnd.Blind };
        if (spec.End == ThreadEnd.Blind) spec.DepthMm = FeatureFacts.Length(r.DepthMm, "depth_mm", "a blind thread");
        else if (r.DepthMm != null) throw FeatureFacts.Invalid("depth_mm", $"depth_mm is for a blind thread, and this one is {WireNames.ForEnum(spec.End)}");
        string where = Where(site);
        if (r.Size == null)
        {
            if (r.Standard != null) throw FeatureFacts.Invalid("standard", "standard goes with size: give the thread's size in it, for example M8x1.25");
            if (site.Hole)
            {
                if (r.MinorDiameterMm != null) throw FeatureFacts.Invalid("minor_diameter_mm", $"minor_diameter_mm is for a shaft's thread, and this edge is on {where}: give major_diameter_mm");
                double major = FeatureFacts.Length(r.MajorDiameterMm, "major_diameter_mm", "a hole's thread without a size");
                if (major <= site.DiameterMm) throw FeatureFacts.Invalid("major_diameter_mm", FormattableString.Invariant($"major_diameter_mm {major:0.###} must be more than the hole's {site.DiameterMm:0.###} mm"));
                spec.DiameterMm = major;
            }
            else
            {
                if (r.MajorDiameterMm != null) throw FeatureFacts.Invalid("major_diameter_mm", $"major_diameter_mm is for a hole's thread, and this edge is on {where}: give minor_diameter_mm");
                double minor = FeatureFacts.Length(r.MinorDiameterMm, "minor_diameter_mm", "a shaft's thread without a size");
                if (minor >= site.DiameterMm) throw FeatureFacts.Invalid("minor_diameter_mm", FormattableString.Invariant($"minor_diameter_mm {minor:0.###} must be less than the shaft's {site.DiameterMm:0.###} mm"));
                spec.DiameterMm = minor;
            }
            return spec;
        }
        if (r.MinorDiameterMm != null) throw FeatureFacts.Invalid("minor_diameter_mm", $"minor_diameter_mm is for a thread without a size; {r.Size}'s diameters come from its standard");
        if (r.MajorDiameterMm != null) throw FeatureFacts.Invalid("major_diameter_mm", $"major_diameter_mm is for a thread without a size; {r.Size}'s diameters come from its standard");
        var thread = MetricThreads.Find(r.Size)
            ?? throw FeatureFacts.Invalid("size", $"size: {r.Size} is not an ISO metric thread size the add-in knows; the nearest are {string.Join(", ", MetricThreads.NearestNames(r.Size))}");
        double cylinder = thread.CylinderMm(site.Hole);
        if (Math.Abs(cylinder - site.DiameterMm) > MetricThreads.FitToleranceMm)
        {
            var fits = MetricThreads.Fitting(site.DiameterMm, site.Hole);
            var nearest = MetricThreads.Nearest(site.DiameterMm, site.Hole);
            string fit = fits.Count > 0
                ? $"it fits {string.Join(", ", fits.Select(t => t.Size))}"
                : FormattableString.Invariant($"no metric size fits it; the nearest is {nearest.Size} ({(site.Hole ? "tap drill" : "major diameter")} {nearest.CylinderMm(site.Hole):0.###} mm)");
            throw FeatureFacts.Invalid("size", FormattableString.Invariant($"size: {thread.Size} goes on a {cylinder:0.###} mm {(site.Hole ? "hole (its tap drill)" : "shaft (its major diameter)")}, and this edge is on {where}; {fit}"));
        }
        spec.Standard = r.Standard ?? HoleStandard.Iso;
        spec.Size = thread.Size;
        spec.DiameterMm = site.Hole ? thread.MajorMm : thread.MinorMm;
        return spec;
    }

    static string StandardName(HoleStandard? standard) => standard == null ? "no standard" : WireNames.ForEnum(standard.Value);

    /// <summary>The feature is a cosmetic thread that reads back as asked, and the volume is unchanged.</summary>
    protected override void Check(ISwDocument doc, FeatureCosmeticThreadRequest request, FeatureResult result)
    {
        FeatureFacts.ExpectType(doc, result, CurveFacts.CosmeticThreadType, What);
        var spec = _spec!;
        string name = result.Feature.Name ?? What;
        var facts = doc.ReadCosmeticThread(_feature!)
            ?? throw new SwAgentException(ErrorCode.VerificationFailed, $"{name} reads back as no cosmetic thread", new JsonObject { ["check"] = "thread_readback" });
        void Same(string what, string expected, string measured)
        {
            if (expected == measured) return;
            throw new SwAgentException(ErrorCode.VerificationFailed, $"{name} reads back {what} {measured}, not {expected}",
                new JsonObject { ["check"] = "thread_readback", ["field"] = what, ["expected"] = expected, ["measured"] = measured });
        }
        string end = WireNames.ForEnum(spec.End);
        string depth = spec.End == ThreadEnd.Blind ? FormattableString.Invariant($" {spec.DepthMm:0.###} mm") : "";
        Same("end", end, WireNames.ForEnum(facts.End));
        if (spec.End == ThreadEnd.Blind) FeatureChecks.Near("thread_readback", $"{name}'s depth", spec.DepthMm, facts.DepthMm, ReadBackToleranceMm, "mm");
        if (spec.Size != null)
        {
            Same("standard", StandardName(spec.Standard), StandardName(facts.Standard));
            Same("size", spec.Size, MetricThreads.Find(facts.Size)?.Size ?? facts.Size ?? "none");
            result.Checks.Add($"it reads back as {StandardName(spec.Standard)} {spec.Size}, {end}{depth}");
        }
        else
        {
            string which = spec.Hole ? "major" : "minor";
            FeatureChecks.Near("thread_readback", $"{name}'s {which} diameter", spec.DiameterMm, facts.DiameterMm, ReadBackToleranceMm, "mm");
            result.Checks.Add(FormattableString.Invariant($"it reads back with no standard, {which} diameter {spec.DiameterMm:0.###} mm, {end}{depth}"));
        }
        FeatureFacts.VolumeChanged(result, What, VolumeBefore, Volume(doc, doc.SolidBodyCount()), 0);
    }
}
