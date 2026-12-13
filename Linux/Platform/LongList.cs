using System.Reflection;
using Avalonia.Rendering.Composition;

namespace KillerPDF.Controls;

/// <summary>
/// Keeps a panel with thousands of pages quick to fill. Once the mouse has been over one, Avalonia keeps an index of its
/// children for finding what is under the mouse, and numbers the whole list again for every child it puts back, so adding a
/// hundred pages to five thousand takes a quarter of a second. Dropping the index when the list changes avoids that, and the
/// next mouse move builds it again in one pass. The field is private: a version of Avalonia without it is only slower.
/// </summary>
internal static class LongList
{
    private static readonly FieldInfo? Index =
        typeof(CompositionContainerVisual).GetField("_hitTestChildren", BindingFlags.Instance | BindingFlags.NonPublic);

    internal static void Watch(Panel panel) => panel.Children.CollectionChanged += (_, _) =>
    {
        if (ElementComposition.GetElementVisual(panel) is CompositionContainerVisual visual) Index?.SetValue(visual, null);
    };
}
