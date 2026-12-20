using System.Windows;
using KillerFamily.Accessibility;

namespace KillerPDF.Controls;

public partial class PdfViewer
{
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == HighContrastResources.IsActiveProperty) RetroContrastFace.Follow(this);
    }
}
