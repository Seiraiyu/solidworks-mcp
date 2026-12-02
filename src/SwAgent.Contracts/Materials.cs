using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("A material of one of SOLIDWORKS' material databases.")]
public sealed class MaterialEntry
{
    [Required]
    [Description("The database it is in, as SOLIDWORKS names it in the API: the file's name without .sldmat, for example solidworks materials.")]
    public string Database { get; set; } = "";

    [Required]
    [Description("Its classification, the folder SOLIDWORKS' Material dialog shows it in, for example Steel.")]
    public string Classification { get; set; } = "";

    [Required]
    [Description("Its name, for example AISI 1020.")]
    public string Name { get; set; } = "";

    [Description("Its density in kg/m³ as the database gives it, 7900 for AISI 1020; absent when the database gives none.")]
    public double? DensityKgM3 { get; set; }
}

[Description("A material database SOLIDWORKS names that could not be read.")]
public sealed class UnreadableDatabase
{
    [Required]
    [Description("Its full path.")]
    public string Path { get; set; } = "";

    [Required]
    [Description("Why it could not be read.")]
    public string Reason { get; set; } = "";
}

[Description("A solid body's material in one configuration.")]
public sealed class BodyMaterial
{
    [Required]
    [Description("The body's name, as the Solid Bodies folder shows it; material.set takes it in bodies.")]
    public string Body { get; set; } = "";

    [Description("The material it is made of in this configuration: its own when it has one, else its configuration's; absent with none.")]
    public string? Material { get; set; }

    [Description("That material's database.")]
    public string? Database { get; set; }

    [Description("True when the body has a material of its own, which differs from its configuration's.")]
    public bool Own { get; set; }

    [Description("Its volume in mm³, in the active configuration's geometry.")]
    public double VolumeMm3 { get; set; }
}

[Description("A part configuration's material, and its solid bodies'.")]
public sealed class ConfigurationMaterial
{
    [Required]
    [Description("The configuration's name.")]
    public string Configuration { get; set; } = "";

    [Description("Its material's name; absent with none set.")]
    public string? Material { get; set; }

    [Description("Its material's database, as SOLIDWORKS names it.")]
    public string? Database { get; set; }

    [Description("True for the active configuration.")]
    public bool Active { get; set; }

    [Required]
    [Description("Each solid body of the active configuration's geometry, with its material in this configuration.")]
    public List<BodyMaterial> Bodies { get; set; } = new List<BodyMaterial>();
}

[Operation("material.list", typeof(MaterialListResult), ReadOnly = true)]
[Description("Lists the materials SOLIDWORKS offers, read from the material databases (.sldmat) it uses, the install's first: each with its database (as material.set takes it), classification, name and density in kg/m³. Filter by database, classification or part of the name (match); case does not matter. A database that cannot be read is listed in unreadable with the reason, and the others are still listed. Reads the files only: no document is touched.")]
public sealed class MaterialListRequest
{
    [Description("Only this database: its name as material.list gives it (solidworks materials), case not mattering. One SOLIDWORKS does not use is refused, with those it uses.")]
    public string? Database { get; set; }

    [Description("Only this classification (Steel, Aluminium Alloys), whole, case not mattering.")]
    public string? Classification { get; set; }

    [Description("Only materials whose name contains this (1020 finds AISI 1020), case not mattering.")]
    public string? Match { get; set; }
}

[Description("The materials SOLIDWORKS offers.")]
public sealed class MaterialListResult
{
    [Required]
    [Description("The full path of each database read, in SOLIDWORKS' order.")]
    public List<string> Databases { get; set; } = new List<string>();

    [Required]
    [Description("Each material that passes the filters, database by database, in the files' order.")]
    public List<MaterialEntry> Materials { get; set; } = new List<MaterialEntry>();

    [Required]
    [Description("Each database SOLIDWORKS names that could not be read, with why.")]
    public List<UnreadableDatabase> Unreadable { get; set; } = new List<UnreadableDatabase>();
}

[Operation("material.get", typeof(MaterialGetResult), ReadOnly = true)]
[Description("Reads a part's material in each configuration (the one in the Material node), and each solid body's: a body's own material when it has one that differs from its configuration's, otherwise its configuration's. Bodies and their volumes are those of the active configuration's geometry. A material belongs to a part: an assembly is refused with its part files (open one with document.open), and so is a drawing.")]
public sealed class MaterialGetRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }
}

[Description("A part's materials, configuration by configuration.")]
public sealed class MaterialGetResult
{
    [Required]
    [Description("The part.")]
    public DocumentInfo Document { get; set; } = new DocumentInfo();

    [Required]
    [Description("Each configuration in SOLIDWORKS' order, with its material and its bodies'.")]
    public List<ConfigurationMaterial> Configurations { get; set; } = new List<ConfigurationMaterial>();
}

[Operation("material.set", typeof(MaterialSetResult))]
[Description("Sets a part's material from SOLIDWORKS' material databases (material.list lists them): in every configuration, or in those named; with bodies, the named solid bodies' own material instead of the part's. An empty material removes it. The active configuration stays active: a configuration that is not active is written without activating it. database is needed only for a name two databases share; a name in no database is refused with the nearest names, before anything is written. Checked: each configuration (and each body named) reads its material back. In the active configuration, the mass is each body's volume times its material's database density, and with one material the density is the database's, both within 1e-6 relative, as model.mass checks. A configuration that is not active is checked by its material's name and database: SOLIDWORKS gives mass properties for the active configuration only, so activate it and call model.mass to weigh it. Otherwise every old material is put back (rolled back). The part is rebuilt, not saved. A material belongs to a part: an assembly is refused with its part files. Busy with user_editing while the user is editing a sketch or has a command open.")]
public sealed class MaterialSetRequest
{
    [Description("The part: its title, its full path, or its file name with the extension (e.g. part.SLDPRT), which picks exactly that document. A name several open documents share is refused with the candidates. The active document when absent.")]
    public string? Document { get; set; }

    [Required]
    [Description("The material's name as material.list gives it (AISI 1020), case not mattering; empty to remove the material (with bodies, the bodies' own, so they take their configuration's again).")]
    public string Material { get; set; } = "";

    [Description("The database the material is in (solidworks materials). Needed only when two databases have a material of that name.")]
    public string? Database { get; set; }

    [Description("The configurations to set it in, each once. Every configuration when absent.")]
    public List<string>? Configurations { get; set; }

    [Description("Solid bodies to give the material as their own, by name as material.get lists them, each once. The part's material when absent.")]
    public List<string>? Bodies { get; set; }
}

[Description("A material change's evidence: the model change, the material, each configuration set read back, and the active configuration's mass before and after.")]
public sealed class MaterialSetResult : IModelChangeResult
{
    [Required]
    [Description("The evidence: each configuration's or body's material before and after, and the part rebuilt.")]
    public ModelChange Change { get; set; } = new ModelChange();

    [Description("The material set, from its database; absent when it was removed.")]
    public MaterialEntry? Material { get; set; }

    [Required]
    [Description("Each configuration set, read back after the change, with its bodies.")]
    public List<ConfigurationMaterial> Configurations { get; set; } = new List<ConfigurationMaterial>();

    [Description("The part's mass in the active configuration before the change, g.")]
    public double MassBeforeG { get; set; }

    [Description("The part's mass in the active configuration after the change, g.")]
    public double MassAfterG { get; set; }

    [Required]
    [Description("The configurations whose mass was checked against the database's density: the active one when it was set and every body's material has a density; empty otherwise.")]
    public List<string> MassChecked { get; set; } = new List<string>();
}
