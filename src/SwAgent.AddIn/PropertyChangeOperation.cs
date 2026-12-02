using System;
using System.Collections.Generic;
using System.Linq;
using SwAgent.AddIn.Core;
using SwAgent.AddIn.Operations;
using SwAgent.Contracts;
using SwAgent.Contracts.Serialization;

namespace SwAgent.AddIn;

/// <summary>
/// An operation that changes a document's custom properties (design 1123, Custom properties; plan 9.A): a part's, an
/// assembly's or a drawing's. It checks the request and waits, changing nothing, while the user is in the middle of
/// something (the guard of the document's type). It records every write in a <see cref="ModelTransaction"/>, checks the
/// change by reading the scope again, and on a failure puts every old value back. Verify refuses a change that marked
/// another open document as changed: a property belongs to one document. Properties are not geometry: nothing is rebuilt.
/// One request runs at a time on the UI thread, so the transaction waiting for Verify is held in a field.
/// </summary>
public abstract class PropertyChangeOperation<TRequest> : Operation<TRequest, PropertyChangeResult>
    where TRequest : class
{
    const string LeftFor = "the document is left with unsaved changes for you to inspect (property.list)";

    Pending? _pending;

    protected PropertyChangeOperation(AddInServices services)
    {
        Services = services;
    }

    protected AddInServices Services { get; }

    /// <summary>The request's document field: a title, path or file name, or null for the active document.</summary>
    protected abstract string? DocumentOf(TRequest request);

    /// <summary>The request's configuration field: null for the file's own properties.</summary>
    protected abstract string? ConfigurationOf(TRequest request);

    /// <summary>The request's cut_list_item field: null for the file's or a configuration's properties.</summary>
    protected abstract string? CutListItemOf(TRequest request);

    /// <summary>Refuses a request that is wrong on its face (invalid_argument), before the document is guarded or anything written.</summary>
    protected abstract void Validate(TRequest request);

    /// <summary>Makes the change in the scope <paramref name="target"/>, recording each write in <paramref name="tx"/> as it is made.</summary>
    protected abstract void Change(ISwDocument doc, PropertyTarget target, TRequest request, ModelTransaction tx, IOperationContext context);

    /// <summary>The operation's own exact checks against the scope <paramref name="target"/> read again (<paramref name="now"/>); throws when one fails.</summary>
    protected abstract void Check(ISwDocument doc, PropertyTarget target, TRequest request, IReadOnlyList<CustomPropertyFacts> now);

    protected sealed override PropertyChangeResult Run(TRequest request, IOperationContext context)
    {
        _pending = null;
        var doc = DocumentLocator.Find(Services.SolidWorks, DocumentOf(request));
        var target = PropertyTarget.Of(doc, Services.References, ConfigurationOf(request), CutListItemOf(request));
        Validate(request);
        Guard(doc);
        var others = ModelStates.Take(Services.SolidWorks, doc);
        var tx = new ModelTransaction();
        try
        {
            Change(doc, target, request, tx, context);
            ArmedDialogs.Show(Services, Name, context);
        }
        catch (Exception e)
        {
            throw tx.Abort(e, verifying: false, LeftFor);
        }
        PropertyChangeResult result;
        try
        {
            var now = target.Read(doc);
            Check(doc, target, request, now);
            result = new PropertyChangeResult
            {
                Change = new PropertyChange { Document = doc.Info(), Changed = tx.Changed.ToList() },
                Scope = target.Scope(now),
            };
        }
        catch (Exception e)
        {
            throw tx.Abort(e, verifying: true, LeftFor);
        }
        _pending = new Pending(doc, tx, others);
        return result;
    }

    /// <summary>No other open document was marked as changed or gained a rebuild error.</summary>
    protected sealed override void Verify(TRequest request, PropertyChangeResult result, IOperationContext context)
    {
        var pending = _pending ?? throw new InvalidOperationException($"{Name} was verified without being run");
        _pending = null;
        try
        {
            var changed = pending.Others.Changed(Services.SolidWorks, pending.Doc);
            if (changed.Count > 0)
            {
                throw new SwAgentException(ErrorCode.VerificationFailed,
                    $"the change touched another document, which a property change never does: {string.Join("; ", changed)}",
                    new JsonObject { ["check"] = "other_documents", ["documents"] = changed.Select(c => (object?)c).ToList() });
            }
        }
        catch (Exception e)
        {
            throw pending.Tx.Abort(e, verifying: true, LeftFor);
        }
    }

    /// <summary>busy with user_editing, before anything is written, as a change to that type of document waits.</summary>
    void Guard(ISwDocument doc)
    {
        if (doc.Drawing() is ISwDrawing drawing) DrawingChangeGuard.Require(Services.SolidWorks, doc, drawing, Name);
        else if (doc.Assembly() is ISwAssembly asm) AssemblyChangeGuard.Require(Services.SolidWorks, doc, asm, Name);
        else ModelChangeGuard.Require(Services.SolidWorks, doc, Name);
    }

    sealed class Pending
    {
        public Pending(ISwDocument doc, ModelTransaction tx, ModelStates others)
        {
            Doc = doc;
            Tx = tx;
            Others = others;
        }

        public ISwDocument Doc { get; }
        public ModelTransaction Tx { get; }
        public ModelStates Others { get; }
    }
}
