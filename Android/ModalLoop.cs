using Android.OS;

namespace KillerPDF.Phone
{
    /// <summary>A modal dialog's wait on Android. The app's code waits for a dialog as the Windows app does, but Avalonia's
    /// Android dispatcher cannot run a nested loop, so the main Looper runs again inside the call. Everything the app does
    /// arrives as a message on that Looper, input and drawing included, so it all goes on while the call waits. A message
    /// that throws ends the inner loop once the wait is over; nothing else throws that exception.</summary>
    internal static class ModalLoop
    {
        private const string Marker = "killerpdf-modal-loop-end";

        private sealed class End() : Java.Lang.RuntimeException(Marker);

        internal static void Wait(Func<bool> waiting)
        {
            if (!waiting()) return;
            var handler = new Handler(Looper.MainLooper!);
            void Check()
            {
                if (waiting()) handler.PostDelayed(Check, 16);
                else throw new End();
            }
            handler.Post(Check);
            try { Looper.Loop(); }
            catch (Exception e) when (IsEnd(e)) { }
        }

        private static bool IsEnd(Exception? e)
        {
            for (; e != null; e = e.InnerException)
                if (e is End || e.Message?.Contains(Marker) == true) return true;
            return false;
        }
    }
}
