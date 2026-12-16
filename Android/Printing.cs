using Android.App;
using Android.Content;
using Android.OS;
using Android.Print;

namespace KillerPDF.Phone
{
    /// <summary>Hands a PDF to Android's print service. Android shows its own screen for the printer, pages,
    /// copies and paper, and takes the pages it needs from the file.</summary>
    internal static class Printing
    {
        internal static void Print(Activity activity, string name, byte[] bytes) => activity.RunOnUiThread(() =>
        {
            if (activity.GetSystemService(Context.PrintService) is PrintManager printing)
                printing.Print(name, new Pdf(name, bytes), null);
        });

        private sealed class Pdf(string name, byte[] bytes) : PrintDocumentAdapter
        {
            public override void OnLayout(PrintAttributes? oldAttributes, PrintAttributes? newAttributes, CancellationSignal? cancellationSignal,
                LayoutResultCallback? callback, Bundle? extras)
            {
                if (cancellationSignal?.IsCanceled == true)
                {
                    callback?.OnLayoutCancelled();
                    return;
                }
                var info = new PrintDocumentInfo.Builder(name + ".pdf")
                    .SetContentType(PrintContentType.Document)
                    .SetPageCount(PrintDocumentInfo.PageCountUnknown)
                    .Build();
                // The file is the same whatever paper is chosen; the print service fits it.
                callback?.OnLayoutFinished(info, oldAttributes == null);
            }

            public override void OnWrite(PageRange[]? pages, ParcelFileDescriptor? destination, CancellationSignal? cancellationSignal,
                WriteResultCallback? callback)
            {
                try
                {
                    using (var output = new Java.IO.FileOutputStream(destination!.FileDescriptor))
                        output.Write(bytes);
                    if (cancellationSignal?.IsCanceled == true) callback?.OnWriteCancelled();
                    else callback?.OnWriteFinished([PageRange.AllPages!]);
                }
                catch (Exception ex) when (ex is Java.IO.IOException or IOException)
                {
                    callback?.OnWriteFailed(ex.Message);
                }
            }
        }
    }
}
