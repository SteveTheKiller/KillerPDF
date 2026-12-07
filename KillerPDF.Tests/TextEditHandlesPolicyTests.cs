using KillerPDF.Controls;
using Xunit;
using static KillerPDF.Tests.ViewerSourcePin;

namespace KillerPDF.Tests;

// Issue 556: editing a line of the page's own text showed corner handles, but the commit rewrites the line where it
// was at its own size, so a resize snapped back. That edit has no handles; a text box still does.
public sealed class TextEditHandlesPolicyTests
{
    [Fact]
    public void AnEditOfThePagesOwnTextHasNoResizeHandles() =>
        Assert.False(TextEditHandlesPolicy.OffersResize(rewritesPageLine: true));

    [Fact]
    public void ATextBoxStillResizesWhileItIsTyped() =>
        Assert.True(TextEditHandlesPolicy.OffersResize(rewritesPageLine: false));

    // SOURCE PIN (window check: click page text with the Text tool on an owned UI VM). The focus step that attaches
    // the handles asks the policy whether this edit rewrites a page line.
    [Fact]
    public void TheEditorAttachesHandlesOnlyWhenThePolicyOffersThem()
    {
        string editing = Viewer("PdfViewer.TextEditing.cs").Replace("\r\n", "\n");
        string focus = Between(editing, "private void QueueTextEditorFocus(", "// Inline text editing");
        int policy = focus.IndexOf("TextEditHandlesPolicy.OffersResize(rewritesPageLine: _pendingDirectEdit is not null)",
            StringComparison.Ordinal);
        Assert.True(policy >= 0, "The editor attaches its handles without asking the policy.");
        Assert.True(focus.IndexOf("AttachTextEditResizeHandles(textBox);", StringComparison.Ordinal) > policy);
    }
}
