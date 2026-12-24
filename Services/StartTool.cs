namespace KillerPDF.Services;

/// <summary>The tool a PDF opens with, and the one a finished tool or Escape goes back to (#574): Hand or Select.</summary>
internal static class StartTool
{
    /// <summary>The tool for everybody who hasn't chosen one. This line is the only place that says which.</summary>
    internal const EditTool Default = EditTool.Select;

    /// <summary>Missing means nobody has chosen, so it isn't written until somebody does.</summary>
    internal const string Setting = "StartTool";

    internal const string Hand = "hand", Select = "select";

    internal static EditTool Parse(string? saved) => saved switch { Hand => EditTool.Pan, Select => EditTool.Select, _ => Default };

    internal static string Name(EditTool tool) => tool == EditTool.Pan ? Hand : Select;
}
