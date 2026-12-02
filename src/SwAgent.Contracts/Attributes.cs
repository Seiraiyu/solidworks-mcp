using System;

namespace SwAgent.Contracts;

/// <summary>Overrides the snake_case name a property or enum member has on the wire.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class WireNameAttribute : Attribute
{
    public WireNameAttribute(string name) { Name = name; }
    public string Name { get; }
}

/// <summary>
/// Marks a property that must be present (and not null) on the wire. Non-nullable value types are required
/// without it; reference types and <c>Nullable&lt;T&gt;</c> are optional unless marked.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class RequiredAttribute : Attribute
{
}

/// <summary>
/// Marks a result's path property whose file the MCP server returns to the agent as an image content block beside the
/// JSON, unless the request's <c>inline</c> is false (document.screenshot). The pipe carries only the path.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class InlineImageAttribute : Attribute
{
    public InlineImageAttribute(string mimeType = "image/png") { MimeType = mimeType; }
    public string MimeType { get; }
}
