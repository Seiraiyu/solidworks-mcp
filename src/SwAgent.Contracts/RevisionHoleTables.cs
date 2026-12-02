using System.Collections.Generic;
using System.ComponentModel;

namespace SwAgent.Contracts;

[Description("Which table call diag.tables asks (plan 12.F's diagnostic pass).")]
public enum TableCallKind
{
    [Description("A revision table on a sheet (ISheet.InsertRevisionTable2).")]
    RevisionTable,

    [Description("A row added to a revision table (IRevisionTableAnnotation.AddRevision).")]
    Revision,

    [Description("A hole table of a view (IView.InsertHoleTable2).")]
    HoleTable,
}
