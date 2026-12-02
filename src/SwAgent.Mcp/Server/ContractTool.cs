using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using SwAgent.Client;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.Mcp.Server;

/// <summary>
/// An MCP tool made from an operation contract: its input schema is the contract's request schema plus deadline_ms,
/// and a call is forwarded to the add-in as that operation, through the supervisor.
/// </summary>
public sealed class ContractTool : SwTool
{
    /// <summary>The largest image returned inline; a larger one is named in a text block instead.</summary>
    public const long MaxInlineBytes = 4 * 1024 * 1024;

    /// <summary>The request field that turns the inline image off.</summary>
    public const string InlineProperty = "inline";

    readonly OperationDescriptor _operation;
    readonly Supervisor _supervisor;
    readonly (string Field, string MimeType)? _image;

    public ContractTool(ToolDefinition definition, OperationDescriptor operation, Supervisor supervisor, ILogger? log = null)
        : base(definition, operation.RequestType, operation.Description, operation.Name, log)
    {
        _operation = operation;
        _supervisor = supervisor;
        var marked = operation.ResultType.GetProperties().FirstOrDefault(p => p.GetCustomAttribute<InlineImageAttribute>() != null);
        if (marked != null) _image = (WireNames.ForProperty(marked), marked.GetCustomAttribute<InlineImageAttribute>()!.MimeType);
    }

    /// <summary>The operation this tool runs on the pipe.</summary>
    public string Operation => _operation.Name;

    protected override Task<object?> RunAsync(JsonObject parameters, TimeSpan? deadline, CancellationToken cancellationToken) =>
        _supervisor.CallAsync(_operation.Name, parameters, deadline, cancellationToken);

    /// <summary>
    /// For a result with an <see cref="InlineImageAttribute"/> path (design 1125, Screenshots): the file it names as an
    /// image block, unless the request's inline is false. The add-in wrote it on this machine as this user, so the server
    /// reads it from disk; one larger than <see cref="MaxInlineBytes"/> or unreadable is named in a text block instead.
    /// </summary>
    protected override IEnumerable<ContentBlock> Attachments(JsonObject parameters, object? result)
    {
        if (_image is not (string field, string mimeType)) yield break;
        if (parameters.TryGetValue(InlineProperty, out var inline) && inline is false) yield break;
        if (result is not JsonObject body || !body.TryGetValue(field, out var value) || value is not string path) yield break;
        ContentBlock block;
        try
        {
            var info = new FileInfo(path);
            block = info.Length > MaxInlineBytes
                ? new TextContentBlock { Text = $"The picture is {info.Length} bytes, more than the {MaxInlineBytes} returned inline; open {path}" }
                : ImageContentBlock.FromBytes(File.ReadAllBytes(path), mimeType);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            block = new TextContentBlock { Text = $"The picture at {path} could not be read to return it inline: {e.Message}" };
        }
        yield return block;
    }
}

/// <summary>An MCP tool the server answers itself, from the supervisor: its schema is its server-tool contract plus deadline_ms.</summary>
public sealed class ServerTool : SwTool
{
    readonly ServerToolDescriptor _contract;
    readonly Func<object, TimeSpan?, CancellationToken, Task<object>> _run;

    public ServerTool(ToolDefinition definition, ServerToolDescriptor contract, Func<object, TimeSpan?, CancellationToken, Task<object>> run, ILogger? log = null)
        : base(definition, contract.RequestType, contract.Description, "", log)
    {
        _contract = contract;
        _run = run;
    }

    protected override async Task<object?> RunAsync(JsonObject parameters, TimeSpan? deadline, CancellationToken cancellationToken)
    {
        object request = JsonCodec.FromJson(parameters, _contract.RequestType)!;
        return JsonCodec.ToJson(await _run(request, deadline, cancellationToken).ConfigureAwait(false));
    }
}
