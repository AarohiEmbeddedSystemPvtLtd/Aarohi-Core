using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Aarohi.Classes;
using Aarohi.Wpf.Controls.Lib.Controls.MessageBox;
using Aarohi.Wpf.Controls.Lib.Controls.UserManagement;

namespace AarohiWpfControls.Helper_Classes;

internal static class GeneratedInputLabelEditor
{
    private const string Title = "Rename field label";

    private static bool CanRename =>
        AppSession.Current.IsDevUser && AppSession.Current.CurrentUserRole == "Developer";

    internal static void Attach(TextBlock label, string schema, string table, DynamicClass.ColumnInfo column)
    {
        if (!CanRename)
            return;

        label.Cursor = Cursors.Hand;
        label.ToolTip = "Double-click to rename this field";
        label.MouseLeftButtonDown += (_, args) =>
        {
            if (args.ClickCount != 2 || !CanRename)
                return;

            args.Handled = true;
            Rename(label, schema, table, column);
        };
    }

    private static void Rename(TextBlock label, string schema, string table, DynamicClass.ColumnInfo column)
    {
        try
        {
            using DynamicClass database = new(schema, table);
            var editor = new TextBox { Text = database.GetColumnDisplayName(column.Name), MinWidth = 260 };
            editor.Loaded += (_, _) =>
            {
                editor.Focus();
                editor.SelectAll();
            };

            string result = ModernMessageBox.Show($"Enter the display name for {column.Name}.", Title,
                ["Cancel", "Save"], ["Cancel", "Save"], extraControl: editor);
            if (result != "Save" || !CanRename)
                return;

            string name = editor.Text.Trim();
            if (name.Length == 0)
            {
                ModernMessageBox.Show("Enter a display name.", Title,
                    ModernMessageBoxButtons.OK, ModernMessageBoxResults.OK, ModernMessageBoxIcon.Warning);
                return;
            }

            if (!database.SetColumnDisplayName(column.Name, name))
                throw new InvalidOperationException($"The display name for {column.Name} could not be saved.");

            column.DisplayName = name;
            label.Text = FormatLabel(name, column.IsRequired == true || !column.Nullable);
        }
        catch (Exception ex)
        {
            ModernMessageBox.Show(ex.Message, Title,
                ModernMessageBoxButtons.OK, ModernMessageBoxResults.OK, ModernMessageBoxIcon.Error);
        }
    }

    internal static string FormatLabel(string name, bool required) =>
        name.Replace("_", " ") + (required ? "*" : "");
}
