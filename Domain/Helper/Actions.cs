using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;

namespace Domain.Helper
{
    public static class Actions
    {
        public const string Create = "Create";
        public const string View = "View";
        public const string Edit = "Edit";
        public const string Delete = "Delete";

        public const string Approve = "Approve";
        public const string Reject = "Reject";

        public const string Submit = "Submit";
        public const string Cancel = "Cancel";

        public const string Export = "Export";
        public const string Import = "Import";
        public const string Print = "Print";
        public const string Download = "Download";
        public const string Process = "Process";
        public const string Manage = "Manage";

        // eSSL Sync page (Attendance -> eSSL Sync -> View / Sync / Configure)
        public const string Sync = "Sync";
        public const string Configure = "Configure";

        // Salary Structure (multiple structures): Duplicate / Assign / Deactivate.
        // Activate and Delete reuse Approve and Delete.
        public const string Duplicate = "Duplicate";
        public const string Assign = "Assign";
        public const string Deactivate = "Deactivate";

        // Central action catalog (reused by Permission Management's Action
        // dropdown and its server-side validation - no separate Action table).
        public static IReadOnlyList<string> All { get; } = typeof(Actions)
            .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .ToList();
    }
}
