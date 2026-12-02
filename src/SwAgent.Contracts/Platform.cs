using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("Where a document lives on the 3DEXPERIENCE platform.")]
public sealed class DocumentPlatform
{
    [Required]
    [Description("Its PLM id (physical id) on the platform.")]
    public string PlmId { get; set; } = "";

    [Description("What SOLIDWORKS says it is: standard, part_supply, three_d_experience, xcad, or unknown.")]
    public PlatformModelType ModelType { get; set; }
}

/// <summary>SOLIDWORKS' sw3DExperienceModelType_e, and unknown for anything else.</summary>
public enum PlatformModelType
{
    Standard,
    PartSupply,
    ThreeDExperience,
    Xcad,
    Unknown,
}

/// <summary>SOLIDWORKS' sw3DExperienceState_e: whether it has a 3DEXPERIENCE session.</summary>
public enum PlatformState
{
    None,
    Online,
    Offline,
}
